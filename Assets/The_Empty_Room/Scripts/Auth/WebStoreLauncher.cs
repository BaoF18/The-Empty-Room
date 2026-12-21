using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TER.Auth
{
    /// <summary>
    /// Shared desktop-aware Web Store launcher used by CharSelect (StoreUrlButton) and Multiplayer 1.
    /// Remembers the last opened account and, on Windows, brings an already-open Web Portal browser window
    /// to the foreground instead of opening duplicate tabs or rotating the Web SSO session unnecessarily.
    /// Automatically resets whenever the player logs out or switches to a different account.
    /// </summary>
    public static class WebStoreLauncher
    {
        public const float DefaultClickCooldownSeconds = 2.5f;

        private static readonly string[] BrowserProcessNames =
        {
            "chrome",
            "msedge",
            "firefox",
            "brave",
            "opera",
            "vivaldi",
            "arc",
            "chromium",
            "waterfox",
            "coccoc"
        };

        private static readonly string[] DefaultPortalTitleKeywords =
        {
            "The Empty Room"
        };

        private static string _lastOpenedUserId;
        private static string _lastOpenedStoreUrl;
        private static float _lastOpenAttemptRealtime = -999f;
        private static bool _isRequestInFlight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ResetTrackedStoreSession();
            _lastOpenAttemptRealtime = -999f;
            _isRequestInFlight = false;
        }

        /// <summary>
        /// Clears the remembered Web Store session so the next account opens with a fresh SSO code.
        /// Called automatically on AuthManager logout and account switch.
        /// </summary>
        public static void ResetTrackedStoreSession()
        {
            _lastOpenedUserId = null;
            _lastOpenedStoreUrl = null;
        }

        /// <summary>
        /// Opens the Web Store or focuses the already-open browser window for the same account.
        /// </summary>
        public static bool OpenOrFocusStore(
            string configuredUrl,
            bool useSsoAutoLogin = true,
            bool preferDedicatedAppWindow = false,
            float cooldownSeconds = DefaultClickCooldownSeconds,
            Action onLaunchedOrFocused = null,
            Action<bool> onBusyStateChanged = null)
        {
            if (_isRequestInFlight)
            {
                return false;
            }

            float effectiveCooldown = Mathf.Clamp(cooldownSeconds, 0.5f, 10f);
            if (Time.realtimeSinceStartup - _lastOpenAttemptRealtime < effectiveCooldown)
            {
                Debug.Log("[WebStoreLauncher] Click ignored due to anti-spam cooldown.");
                return false;
            }

            string baseUrl = ResolveBaseUrl(configuredUrl);
            if (!TryValidateHttpUrl(baseUrl, out string validationError))
            {
                Debug.LogError($"[WebStoreLauncher] Invalid store URL: {validationError}");
                return false;
            }

            _lastOpenAttemptRealtime = Time.realtimeSinceStartup;

            AuthManager auth = AuthManager.Instance;
            bool isLoggedIn = auth != null && auth.IsLoggedIn && !string.IsNullOrEmpty(auth.Token);
            string currentUserId = ResolveAccountIdentity(auth);

            // If a different user logged in without triggering a reset, clear tracked window ownership now.
            if (!string.IsNullOrEmpty(_lastOpenedUserId) &&
                !string.Equals(_lastOpenedUserId, currentUserId, StringComparison.Ordinal))
            {
                ResetTrackedStoreSession();
            }

            // Same account and Web Portal window is already open -> focus it without issuing a new SSO code.
            bool isSameTrackedAccount = !string.IsNullOrEmpty(currentUserId) &&
                                        string.Equals(_lastOpenedUserId, currentUserId, StringComparison.Ordinal);

            if (isSameTrackedAccount && TryFocusExistingPortalWindow())
            {
                Debug.Log("[WebStoreLauncher] Focused existing Web Portal window for current account (skipped redundant SSO).");
                onLaunchedOrFocused?.Invoke();
                return true;
            }

            bool canUseSso = useSsoAutoLogin && isLoggedIn;
            if (!canUseSso)
            {
                LaunchBrowserUrl(baseUrl, preferDedicatedAppWindow);
                RecordOpenedSession(currentUserId, baseUrl);
                onLaunchedOrFocused?.Invoke();
                return true;
            }

            _isRequestInFlight = true;
            onBusyStateChanged?.Invoke(true);

            auth.RequestStoreSsoCode(
                code =>
                {
                    _isRequestInFlight = false;
                    onBusyStateChanged?.Invoke(false);

                    string targetUrl = baseUrl;
                    if (!string.IsNullOrWhiteSpace(code))
                    {
                        string separator = baseUrl.Contains("?") ? "&" : "?";
                        targetUrl = $"{baseUrl}{separator}code={Uri.EscapeDataString(code.Trim())}";
                    }
                    else
                    {
                        Debug.LogWarning("[WebStoreLauncher] Received empty SSO code; opening store URL directly.");
                    }

                    LaunchBrowserUrl(targetUrl, preferDedicatedAppWindow);
                    RecordOpenedSession(currentUserId, baseUrl);
                    onLaunchedOrFocused?.Invoke();
                },
                errorMsg =>
                {
                    _isRequestInFlight = false;
                    onBusyStateChanged?.Invoke(false);

                    Debug.LogWarning($"[WebStoreLauncher] SSO code request failed ({errorMsg}). Falling back to direct store URL.");
                    LaunchBrowserUrl(baseUrl, preferDedicatedAppWindow);
                    RecordOpenedSession(currentUserId, baseUrl);
                    onLaunchedOrFocused?.Invoke();
                });

            return true;
        }

        private static void RecordOpenedSession(string userId, string baseUrl)
        {
            _lastOpenedUserId = userId;
            _lastOpenedStoreUrl = baseUrl;
        }

        private static string ResolveBaseUrl(string configuredUrl)
        {
            string trimmed = configuredUrl != null ? configuredUrl.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(trimmed))
            {
                return trimmed;
            }

            string fallback = AuthConfig.WebsiteUrl;
            return fallback != null ? fallback.Trim() : string.Empty;
        }

        private static string ResolveAccountIdentity(AuthManager auth)
        {
            if (auth == null || !auth.IsLoggedIn)
            {
                return string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(auth.UserId))
            {
                return auth.UserId.Trim();
            }

            return !string.IsNullOrWhiteSpace(auth.Username)
                ? auth.Username.Trim().ToLowerInvariant()
                : string.Empty;
        }

        private static bool TryValidateHttpUrl(string url, out string error)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                error = "URL is empty and AuthConfig.WebsiteUrl fallback is unavailable.";
                return false;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri parsedUri) ||
                (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
            {
                error = $"'{url}' must be an absolute URL starting with http:// or https://.";
                return false;
            }

            error = null;
            return true;
        }

        private static void LaunchBrowserUrl(string url, bool preferDedicatedAppWindow)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (preferDedicatedAppWindow && TryLaunchDedicatedAppWindow(url))
            {
                return;
            }
#endif
            Application.OpenURL(url);
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private const int SwRestore = 9;
        private const int SwShow = 5;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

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

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private static bool TryFocusExistingPortalWindow()
        {
            try
            {
                int currentPid = Process.GetCurrentProcess().Id;
                IntPtr matchedHwnd = IntPtr.Zero;

                EnumWindows((hWnd, _) =>
                {
                    if (!IsWindowVisible(hWnd))
                    {
                        return true;
                    }

                    int titleLen = GetWindowTextLength(hWnd);
                    if (titleLen <= 0)
                    {
                        return true;
                    }

                    var sb = new StringBuilder(titleLen + 1);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    string title = sb.ToString();

                    if (!MatchesPortalTitle(title))
                    {
                        return true;
                    }

                    GetWindowThreadProcessId(hWnd, out uint windowPid);
                    if (windowPid == 0 || windowPid == (uint)currentPid)
                    {
                        return true;
                    }

                    if (!IsBrowserProcess((int)windowPid))
                    {
                        return true;
                    }

                    matchedHwnd = hWnd;
                    return false;
                }, IntPtr.Zero);

                if (matchedHwnd == IntPtr.Zero)
                {
                    return false;
                }

                return BringWindowToForeground(matchedHwnd);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WebStoreLauncher] Window lookup failed ({ex.Message}).");
                return false;
            }
        }

        private static bool MatchesPortalTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            // Skip login/revoked tabs so we never focus a dead login page instead of re-authenticating.
            if (title.IndexOf("Đăng nhập", StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf("Login", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            for (int i = 0; i < DefaultPortalTitleKeywords.Length; i++)
            {
                if (title.IndexOf(DefaultPortalTitleKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsBrowserProcess(int processId)
        {
            try
            {
                using (Process proc = Process.GetProcessById(processId))
                {
                    string procName = proc.ProcessName;
                    for (int i = 0; i < BrowserProcessNames.Length; i++)
                    {
                        if (string.Equals(procName, BrowserProcessNames[i], StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Process may have exited or denied query access.
            }

            return false;
        }

        private static bool BringWindowToForeground(IntPtr targetHwnd)
        {
            if (IsIconic(targetHwnd))
            {
                ShowWindow(targetHwnd, SwRestore);
            }
            else
            {
                ShowWindow(targetHwnd, SwShow);
            }

            IntPtr fgHwnd = GetForegroundWindow();
            uint currentThreadId = GetCurrentThreadId();
            uint fgThreadId = fgHwnd != IntPtr.Zero ? GetWindowThreadProcessId(fgHwnd, out _) : 0;
            uint targetThreadId = GetWindowThreadProcessId(targetHwnd, out _);

            bool attachedFg = false;
            bool attachedTarget = false;

            try
            {
                if (fgThreadId != 0 && fgThreadId != currentThreadId)
                {
                    attachedFg = AttachThreadInput(currentThreadId, fgThreadId, true);
                }

                if (targetThreadId != 0 && targetThreadId != currentThreadId)
                {
                    attachedTarget = AttachThreadInput(currentThreadId, targetThreadId, true);
                }

                BringWindowToTop(targetHwnd);
                return SetForegroundWindow(targetHwnd);
            }
            finally
            {
                if (attachedTarget)
                {
                    AttachThreadInput(currentThreadId, targetThreadId, false);
                }

                if (attachedFg)
                {
                    AttachThreadInput(currentThreadId, fgThreadId, false);
                }
            }
        }

        private static bool TryLaunchDedicatedAppWindow(string url)
        {
            string browserExe = FindChromiumBrowserExecutable();
            if (string.IsNullOrEmpty(browserExe))
            {
                return false;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = browserExe,
                    Arguments = $"--app=\"{url}\"",
                    UseShellExecute = false
                };
                Process.Start(startInfo);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WebStoreLauncher] Dedicated app launch failed ({ex.Message}); falling back to default browser.");
                return false;
            }
        }

        private static string FindChromiumBrowserExecutable()
        {
            string programFiles = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFilesX86);
            string localAppData = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);

            var candidates = new List<string>(6)
            {
                Path.Combine(programFiles, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(programFilesX86, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(programFiles, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(programFilesX86, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(localAppData, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(localAppData, "Microsoft", "Edge", "Application", "msedge.exe")
            };

            for (int i = 0; i < candidates.Count; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i]))
                {
                    return candidates[i];
                }
            }

            return null;
        }
#else
        private static bool TryFocusExistingPortalWindow()
        {
            return false;
        }
#endif
    }
}

