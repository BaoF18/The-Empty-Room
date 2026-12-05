using System;
using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using AOT;
using Debug = UnityEngine.Debug;
#endif

namespace TER.Auth
{
    /// <summary>
    /// Windows standalone deep-link and single-instance IPC bridge for the <c>theemptyroom://</c> protocol.
    /// Registers the per-user custom URL protocol without Admin rights, enforces a single running instance
    /// via a Named Mutex, forwards deep-link arguments over a Named Pipe, and restores/focuses the game window.
    /// </summary>
    public class GameDeepLinkBridge : MonoBehaviour
    {
        public static GameDeepLinkBridge Instance { get; private set; }

#pragma warning disable CS0067
        /// <summary>
        /// Raised on the Unity main thread when a <c>theemptyroom://</c> deep link is received.
        /// </summary>
        public static event Action<string> OnDeepLinkReceived;
#pragma warning restore CS0067

        /// <summary>
        /// Restores the running Unity window if minimized and brings it to the foreground on Windows standalone builds.
        /// No-op in the Unity Editor and on non-Windows platforms.
        /// </summary>
        public static void BringCurrentWindowToForeground()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            IntPtr hwnd = GetCurrentUnityWindowHandle();
            if (hwnd != IntPtr.Zero)
            {
                BringWindowToForeground(hwnd);
            }
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const string ProtocolScheme = "theemptyroom";
        private const string ProtocolPrefix = ProtocolScheme + "://";
        private const string ReturnFromStoreRoute = "return-from-store";
        private const string FocusOnlyDeepLink = ProtocolPrefix + "focus";
        private const string MutexName = @"Global\TheEmptyRoom_SingleInstance";
        private const string LocalFallbackMutexName = @"Local\TheEmptyRoom_SingleInstance";
        private const string PipeName = "TheEmptyRoom_IPC_Pipe";

        private static readonly ConcurrentQueue<string> _pendingDeepLinks = new ConcurrentQueue<string>();
        private static readonly object _enumLock = new object();
        private static readonly StringBuilder _enumClassNameBuffer = new StringBuilder(128);

        private static Mutex _instanceMutex;
        private static bool _isPrimaryInstance;
        private static bool _initialized;
        private static bool _shutDown;

        private static CancellationTokenSource _pipeCts;
        private static Thread _pipeServerThread;

        private static IntPtr _cachedMainWindowHandle;
        private static uint _enumTargetPid;
        private static IntPtr _enumExactUnityWindow;
        private static IntPtr _enumFallbackWindow;

        private static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));
        private const int KEY_WRITE = 0x20006;
        private const uint REG_SZ = 1;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;
        private const uint ASFW_ANY = 0xFFFFFFFFu;
        private const int PipeConnectTimeoutMs = 2000;
        private const int PipeSendMaxAttempts = 2;

        // ── Bootstrap ────────────────────────────────────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void InitializeSingleInstanceAndProtocol()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            string incomingDeepLink = ExtractDeepLinkFromCommandLine();
            bool acquiredPrimary = TryAcquireSingleInstanceMutex();

            if (!acquiredPrimary)
            {
                ForwardToPrimaryInstanceAndExit(incomingDeepLink);
                return;
            }

            _isPrimaryInstance = true;
            RegisterCustomUrlProtocol();
            StartPipeServer();

            if (!string.IsNullOrEmpty(incomingDeepLink))
            {
                _pendingDeepLinks.Enqueue(incomingDeepLink);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureRunnerObject()
        {
            if (!_isPrimaryInstance || Instance != null)
            {
                return;
            }

            var runnerObj = new GameObject("GameDeepLinkBridge");
            runnerObj.AddComponent<GameDeepLinkBridge>();
        }

        // ── MonoBehaviour Lifecycle ──────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            while (_pendingDeepLinks.TryDequeue(out string deepLink))
            {
                HandleDeepLinkOnMainThread(deepLink);
            }
        }

        private void OnApplicationQuit()
        {
            ShutdownBridge();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                ShutdownBridge();
            }
        }

        // ── Deep Link Processing ─────────────────────────────────────────────

        private static void HandleDeepLinkOnMainThread(string deepLink)
        {
            if (string.IsNullOrWhiteSpace(deepLink))
            {
                return;
            }

            BringCurrentWindowToForeground();

            if (string.Equals(deepLink, FocusOnlyDeepLink, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Debug.Log($"[GameDeepLinkBridge] Received deep link on main thread: {deepLink}");
            OnDeepLinkReceived?.Invoke(deepLink);

            if (deepLink.IndexOf(ReturnFromStoreRoute, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
                {
                    AuthManager.Instance.RefreshOwnedItems();
                }
                else
                {
                    Debug.Log("[GameDeepLinkBridge] Store return received before login completed; owned items will sync on profile load.");
                }
            }
        }

        // ── Single Instance Mutex & IPC ──────────────────────────────────────

        private static bool TryAcquireSingleInstanceMutex()
        {
            if (TryCreateNamedMutex(MutexName, out bool createdNew))
            {
                return createdNew;
            }

            // Fallback to Local namespace only if Global namespace is restricted by OS session permissions.
            if (TryCreateNamedMutex(LocalFallbackMutexName, out createdNew))
            {
                return createdNew;
            }

            return true;
        }

        private static bool TryCreateNamedMutex(string name, out bool createdNew)
        {
            createdNew = false;
            try
            {
                var mutex = new Mutex(true, name, out createdNew);
                if (createdNew)
                {
                    _instanceMutex = mutex;
                }
                else
                {
                    mutex.Dispose();
                }

                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Access denied creating mutex '{name}': {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Failed creating mutex '{name}': {ex.Message}");
                return false;
            }
        }

        private static void ForwardToPrimaryInstanceAndExit(string deepLink)
        {
            string payload = !string.IsNullOrWhiteSpace(deepLink) ? deepLink : FocusOnlyDeepLink;

            bool foundPrimaryWindow = TryFindPrimaryGameWindow(out uint targetPid, out IntPtr targetHwnd);
            AllowSetForegroundWindow(foundPrimaryWindow && targetPid != 0 ? targetPid : ASFW_ANY);

            SendDeepLinkToPrimaryInstance(payload);

            if (foundPrimaryWindow && targetHwnd != IntPtr.Zero)
            {
                if (targetPid != 0)
                {
                    AllowSetForegroundWindow(targetPid);
                }

                BringWindowToForeground(targetHwnd);
            }

            System.Environment.Exit(0);
            Application.Quit();
        }

        private static void SendDeepLinkToPrimaryInstance(string payload)
        {
            string sanitized = (payload ?? FocusOnlyDeepLink).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
            if (string.IsNullOrEmpty(sanitized))
            {
                sanitized = FocusOnlyDeepLink;
            }

            for (int attempt = 1; attempt <= PipeSendMaxAttempts; attempt++)
            {
                try
                {
                    using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                    {
                        client.Connect(PipeConnectTimeoutMs);
                        using (var writer = new StreamWriter(client, new UTF8Encoding(false), 1024, leaveOpen: true))
                        {
                            writer.WriteLine(sanitized);
                            writer.Flush();
                        }

                        try
                        {
                            client.WaitForPipeDrain();
                        }
                        catch (IOException)
                        {
                            // Server may already have read the line and closed the pipe instance.
                        }
                    }

                    return;
                }
                catch (Exception ex)
                {
                    if (attempt < PipeSendMaxAttempts)
                    {
                        Thread.Sleep(150);
                    }
                    else
                    {
                        Debug.LogWarning($"[GameDeepLinkBridge] Failed to forward deep link via named pipe: {ex.Message}");
                    }
                }
            }
        }

        private static void StartPipeServer()
        {
            if (_pipeServerThread != null)
            {
                return;
            }

            _pipeCts = new CancellationTokenSource();
            CancellationToken token = _pipeCts.Token;

            _pipeServerThread = new Thread(() => PipeServerLoop(token))
            {
                Name = "TER_DeepLinkPipeServer",
                IsBackground = true
            };
            _pipeServerThread.Start();
        }

        private static void PipeServerLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using (var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous))
                    {
                        server.WaitForConnectionAsync(token).GetAwaiter().GetResult();
                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        using (var reader = new StreamReader(server, Encoding.UTF8))
                        {
                            string message = reader.ReadLine();
                            if (!string.IsNullOrWhiteSpace(message))
                            {
                                _pendingDeepLinks.Enqueue(message.Trim());
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    Debug.LogWarning($"[GameDeepLinkBridge] Named pipe listener warning: {ex.Message}");
                    Thread.Sleep(250);
                }
            }
        }

        private static void ShutdownBridge()
        {
            if (_shutDown)
            {
                return;
            }

            _shutDown = true;

            if (_pipeCts != null)
            {
                try
                {
                    _pipeCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }

                _pipeCts.Dispose();
                _pipeCts = null;
            }

            _pipeServerThread = null;

            if (_instanceMutex != null)
            {
                try
                {
                    _instanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
                catch (ObjectDisposedException)
                {
                }

                _instanceMutex.Dispose();
                _instanceMutex = null;
            }
        }

        private static string ExtractDeepLinkFromCommandLine()
        {
            try
            {
                string[] args = System.Environment.GetCommandLineArgs();
                for (int i = 1; i < args.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(args[i]))
                    {
                        continue;
                    }

                    string candidate = args[i].Trim().Trim('"');
                    if (candidate.StartsWith(ProtocolPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return candidate;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Failed reading command-line args: {ex.Message}");
            }

            return null;
        }

        // ── Custom URL Protocol Registration (HKCU) ──────────────────────────

        private static void RegisterCustomUrlProtocol()
        {
            string exePath = GetCurrentExecutablePath();
            if (string.IsNullOrWhiteSpace(exePath))
            {
                Debug.LogWarning("[GameDeepLinkBridge] Could not resolve executable path; skipping protocol registration.");
                return;
            }

            string baseSubKey = @"Software\Classes\" + ProtocolScheme;
            string iconSubKey = baseSubKey + @"\DefaultIcon";
            string commandSubKey = baseSubKey + @"\shell\open\command";

            bool ok = true;
            ok &= TrySetRegistryStringValue(baseSubKey, string.Empty, "URL:The Empty Room Protocol");
            ok &= TrySetRegistryStringValue(baseSubKey, "URL Protocol", string.Empty);
            ok &= TrySetRegistryStringValue(iconSubKey, string.Empty, $"\"{exePath}\",0");
            ok &= TrySetRegistryStringValue(commandSubKey, string.Empty, $"\"{exePath}\" \"%1\"");

            if (ok)
            {
                Debug.Log($"[GameDeepLinkBridge] Registered custom URL protocol '{ProtocolPrefix}' -> \"{exePath}\" \"%1\"");
            }
            else
            {
                Debug.LogWarning("[GameDeepLinkBridge] Failed to register one or more HKCU protocol registry keys.");
            }
        }

        private static string GetCurrentExecutablePath()
        {
            try
            {
                int capacity = 1024;
                while (capacity <= 32768)
                {
                    var buffer = new StringBuilder(capacity);
                    uint length = GetModuleFileName(IntPtr.Zero, buffer, buffer.Capacity);
                    if (length == 0)
                    {
                        break;
                    }

                    if (length < buffer.Capacity - 1)
                    {
                        return buffer.ToString();
                    }

                    capacity *= 2;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] GetModuleFileName failed: {ex.Message}");
            }

            try
            {
                string[] args = System.Environment.GetCommandLineArgs();
                if (args != null && args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
                {
                    return Path.GetFullPath(args[0]);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Fallback executable path lookup failed: {ex.Message}");
            }

            return null;
        }

        private static bool TrySetRegistryStringValue(string subKey, string valueName, string value)
        {
            IntPtr hKey = IntPtr.Zero;
            try
            {
                int createResult = RegCreateKeyEx(
                    HKEY_CURRENT_USER,
                    subKey,
                    0,
                    null,
                    0,
                    KEY_WRITE,
                    IntPtr.Zero,
                    out hKey,
                    out _);

                if (createResult != 0 || hKey == IntPtr.Zero)
                {
                    Debug.LogWarning($"[GameDeepLinkBridge] RegCreateKeyEx failed for '{subKey}' (error {createResult}).");
                    return false;
                }

                string safeValue = value ?? string.Empty;
                int byteCount = (safeValue.Length + 1) * sizeof(char);
                int setResult = RegSetValueEx(hKey, valueName, 0, REG_SZ, safeValue, byteCount);
                if (setResult != 0)
                {
                    Debug.LogWarning($"[GameDeepLinkBridge] RegSetValueEx failed for '{subKey}\\{valueName}' (error {setResult}).");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Registry write exception for '{subKey}': {ex.Message}");
                return false;
            }
            finally
            {
                if (hKey != IntPtr.Zero)
                {
                    RegCloseKey(hKey);
                }
            }
        }

        // ── Win32 Window Discovery & Foreground Restoration ──────────────────

        private static IntPtr GetCurrentUnityWindowHandle()
        {
            if (_cachedMainWindowHandle != IntPtr.Zero && IsWindow(_cachedMainWindowHandle))
            {
                return _cachedMainWindowHandle;
            }

            IntPtr hwnd = FindWindowForProcess(GetCurrentProcessId());
            if (hwnd != IntPtr.Zero)
            {
                _cachedMainWindowHandle = hwnd;
            }

            return hwnd;
        }

        private static bool TryFindPrimaryGameWindow(out uint targetPid, out IntPtr targetHwnd)
        {
            targetPid = 0;
            targetHwnd = IntPtr.Zero;

            try
            {
                uint currentPid = GetCurrentProcessId();
                string processName;
                using (Process current = Process.GetCurrentProcess())
                {
                    processName = current.ProcessName;
                }

                Process[] candidates = Process.GetProcessesByName(processName);
                try
                {
                    foreach (Process candidate in candidates)
                    {
                        uint pid = (uint)candidate.Id;
                        if (pid == currentPid)
                        {
                            continue;
                        }

                        IntPtr hwnd = FindWindowForProcess(pid);
                        if (hwnd == IntPtr.Zero)
                        {
                            try
                            {
                                hwnd = candidate.MainWindowHandle;
                            }
                            catch
                            {
                                hwnd = IntPtr.Zero;
                            }
                        }

                        if (hwnd != IntPtr.Zero)
                        {
                            targetPid = pid;
                            targetHwnd = hwnd;
                            return true;
                        }

                        if (targetPid == 0)
                        {
                            targetPid = pid;
                        }
                    }
                }
                finally
                {
                    foreach (Process candidate in candidates)
                    {
                        candidate.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Failed searching for primary game window: {ex.Message}");
            }

            return targetHwnd != IntPtr.Zero;
        }

        private static IntPtr FindWindowForProcess(uint pid)
        {
            lock (_enumLock)
            {
                _enumTargetPid = pid;
                _enumExactUnityWindow = IntPtr.Zero;
                _enumFallbackWindow = IntPtr.Zero;

                EnumWindows(EnumWindowsCallback, IntPtr.Zero);

                return _enumExactUnityWindow != IntPtr.Zero
                    ? _enumExactUnityWindow
                    : _enumFallbackWindow;
            }
        }

        [MonoPInvokeCallback(typeof(EnumWindowsProc))]
        private static bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam)
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != _enumTargetPid)
            {
                return true;
            }

            _enumClassNameBuffer.Clear();
            int len = GetClassName(hWnd, _enumClassNameBuffer, _enumClassNameBuffer.Capacity);
            if (len > 0 && string.Equals(_enumClassNameBuffer.ToString(), "UnityWndClass", StringComparison.Ordinal))
            {
                _enumExactUnityWindow = hWnd;
                return false;
            }

            if (_enumFallbackWindow == IntPtr.Zero && IsWindowVisible(hWnd))
            {
                _enumFallbackWindow = hWnd;
            }

            return true;
        }

        private static void BringWindowToForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
            {
                return;
            }

            try
            {
                if (IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                }
                else if (!IsWindowVisible(hwnd))
                {
                    ShowWindow(hwnd, SW_SHOW);
                }

                if (SetForegroundWindow(hwnd))
                {
                    return;
                }

                IntPtr foregroundHwnd = GetForegroundWindow();
                uint foregroundThreadId = foregroundHwnd != IntPtr.Zero
                    ? GetWindowThreadProcessId(foregroundHwnd, out _)
                    : 0;
                uint currentThreadId = GetCurrentThreadId();
                uint targetThreadId = GetWindowThreadProcessId(hwnd, out _);

                bool attachedForeground = false;
                bool attachedTarget = false;
                try
                {
                    if (foregroundThreadId != 0 && foregroundThreadId != currentThreadId)
                    {
                        attachedForeground = AttachThreadInput(currentThreadId, foregroundThreadId, true);
                    }

                    if (targetThreadId != 0 && targetThreadId != currentThreadId)
                    {
                        attachedTarget = AttachThreadInput(currentThreadId, targetThreadId, true);
                    }

                    BringWindowToTop(hwnd);
                    ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : SW_SHOW);
                    SetForegroundWindow(hwnd);
                }
                finally
                {
                    if (attachedTarget)
                    {
                        AttachThreadInput(currentThreadId, targetThreadId, false);
                    }

                    if (attachedForeground)
                    {
                        AttachThreadInput(currentThreadId, foregroundThreadId, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameDeepLinkBridge] Failed bringing window to foreground: {ex.Message}");
            }
        }

        // ── Win32 P/Invoke Declarations ──────────────────────────────────────

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetModuleFileName(IntPtr hModule, StringBuilder lpFilename, int nSize);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegCreateKeyEx(
            IntPtr hKey,
            string lpSubKey,
            int reserved,
            string lpClass,
            uint dwOptions,
            int samDesired,
            IntPtr lpSecurityAttributes,
            out IntPtr phkResult,
            out uint lpdwDisposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegSetValueEx(
            IntPtr hKey,
            string lpValueName,
            int reserved,
            uint dwType,
            string lpData,
            int cbData);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegCloseKey(IntPtr hKey);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(uint dwProcessId);
#endif
    }
}
