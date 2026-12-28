using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TER.Auth;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.Social
{
    /// <summary>
    /// Persistent DontDestroyOnLoad manager that maintains a lightweight WebSocket connection
    /// (/ws/room-invites) to receive room invite push events without HTTP polling,
    /// dispatches REST invite/decline requests, and holds pending auto-join invite state across scenes.
    /// </summary>
    public sealed class RoomInviteManager : MonoBehaviour
    {
        private const string WebSocketPath = "/ws/room-invites";

        [Serializable]
        private sealed class SendRoomInviteBody
        {
            public string targetUserId;
            public string roomName;
            public string lobbyCode;
            public string sessionId;
            public string roomPassword;
        }

        private static RoomInviteManager _instance;
        public static RoomInviteManager Instance
        {
            get
            {
                if (_instance == null && !_isQuitting)
                {
                    _instance = FindFirstObjectByType<RoomInviteManager>();
                    if (_instance == null)
                    {
                        GameObject go = new GameObject("RoomInviteManager");
                        _instance = go.AddComponent<RoomInviteManager>();
                    }
                }

                return _instance;
            }
        }

        private static bool _isQuitting;
        private static RoomInviteDto _pendingJoinInvite;

        public event Action<RoomInviteDto> OnInviteReceived;
        public event Action OnInviteCleared;

        public RoomInviteDto ActivePopupInvite { get; private set; }
        public bool IsSocketConnected => _isSocketConnected;

        private readonly ConcurrentQueue<RoomInviteDto> _incomingQueue = new ConcurrentQueue<RoomInviteDto>();

        private CancellationTokenSource _socketCts;
        private string _connectedToken;
        private volatile bool _isSocketConnected;
        private bool _authHooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnDomainReload()
        {
            _isQuitting = false;
            _pendingJoinInvite = null;
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapAfterSceneLoad()
        {
            if (!_isQuitting)
            {
                _ = Instance;
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            TryHookAuthEvents();
        }

        private void Start()
        {
            TryHookAuthEvents();
            SyncWebSocketWithAuthState();
        }

        private void Update()
        {
            if (!_authHooked)
            {
                TryHookAuthEvents();
                if (_authHooked)
                {
                    SyncWebSocketWithAuthState();
                }
            }

            // Drain incoming WebSocket invites onto the Unity main thread.
            while (_incomingQueue.TryDequeue(out RoomInviteDto invite))
            {
                if (invite == null || !invite.HasJoinTarget)
                {
                    continue;
                }

                invite.StampReceivedRealtime(Time.realtimeSinceStartup);
                if (invite.IsExpired)
                {
                    continue;
                }

                // Ignore invites not addressed to the currently logged-in account.
                string currentUserId = AuthManager.Instance != null ? AuthManager.Instance.UserId : string.Empty;
                if (!string.IsNullOrWhiteSpace(invite.TargetUserId) &&
                    !string.IsNullOrWhiteSpace(currentUserId) &&
                    !string.Equals(invite.TargetUserId, currentUserId, StringComparison.Ordinal))
                {
                    continue;
                }

                ActivePopupInvite = invite;
                OnInviteReceived?.Invoke(invite);
            }

            // Expire active popup invite automatically after its 60-second TTL.
            if (ActivePopupInvite != null && ActivePopupInvite.IsExpired)
            {
                ActivePopupInvite = null;
                OnInviteCleared?.Invoke();
            }
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
            StopWebSocketLoop();
            ClearAllPendingInvites();
        }

        private void OnDestroy()
        {
            UnhookAuthEvents();
            StopWebSocketLoop();
            if (_instance == this)
            {
                _instance = null;
            }
        }

        // =====================================================================
        // PENDING INVITE STATE (CROSS-SCENE AUTO-JOIN)
        // =====================================================================
        public static bool HasPendingJoinInvite => _pendingJoinInvite != null && !_pendingJoinInvite.IsExpired;

        public static bool TryConsumePendingJoinInvite(out RoomInviteDto invite)
        {
            invite = _pendingJoinInvite;
            _pendingJoinInvite = null;
            return invite != null;
        }

        public static void ClearPendingJoinInvite()
        {
            _pendingJoinInvite = null;
        }

        public void AcceptInviteForAutoJoin(RoomInviteDto invite)
        {
            if (invite == null)
            {
                return;
            }

            _pendingJoinInvite = invite;
            ActivePopupInvite = null;
            OnInviteCleared?.Invoke();
        }

        public void DismissActivePopupInvite(bool notifyServerDecline)
        {
            RoomInviteDto dismissed = ActivePopupInvite;
            ActivePopupInvite = null;
            OnInviteCleared?.Invoke();

            if (notifyServerDecline && dismissed != null && !string.IsNullOrWhiteSpace(dismissed.InviteId))
            {
                StartCoroutine(DeclineInviteRoutine(dismissed.InviteId));
            }
        }

        public void ClearAllPendingInvites()
        {
            _pendingJoinInvite = null;
            if (ActivePopupInvite != null)
            {
                ActivePopupInvite = null;
                OnInviteCleared?.Invoke();
            }

            while (_incomingQueue.TryDequeue(out _)) { }
        }

        // =====================================================================
        // EVENT-DRIVEN REST CALLS (ZERO POLLING)
        // =====================================================================
        public void SendInvite(
            string targetUserId,
            string roomName,
            string lobbyCode,
            string sessionId,
            string roomPassword,
            Action<SendRoomInviteResult> onCompleted)
        {
            StartCoroutine(SendInviteRoutine(targetUserId, roomName, lobbyCode, sessionId, roomPassword, onCompleted));
        }

        private IEnumerator SendInviteRoutine(
            string targetUserId,
            string roomName,
            string lobbyCode,
            string sessionId,
            string roomPassword,
            Action<SendRoomInviteResult> onCompleted)
        {
            string token = AuthManager.Instance != null ? AuthManager.Instance.Token : null;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new SendRoomInviteResult(false, false, null, 0, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(targetUserId))
            {
                onCompleted?.Invoke(new SendRoomInviteResult(false, false, null, 0, "Không tìm thấy người bạn cần mời.", 400));
                yield break;
            }

            string baseUrl = (AuthManager.ApiBaseUrl ?? string.Empty).TrimEnd('/');
            string url = $"{baseUrl}/api/room-invites";

            var body = new SendRoomInviteBody
            {
                targetUserId = targetUserId.Trim(),
                roomName = roomName ?? string.Empty,
                lobbyCode = lobbyCode ?? string.Empty,
                sessionId = sessionId ?? string.Empty,
                roomPassword = roomPassword ?? string.Empty
            };

            string json = JsonUtility.ToJson(body);
            yield return AuthHttpClient.PostRaw(
                url,
                json,
                (statusCode, rawBody) =>
                {
                    Dictionary<string, object> root = SimpleJson.ParseObject(rawBody);
                    if (statusCode == 401)
                    {
                        string msg = SimpleJson.ExtractErrorMessage(root, "Phiên đăng nhập đã hết hạn.");
                        AuthManager.Instance?.HandleUnauthorizedResponse(401, msg);
                        onCompleted?.Invoke(new SendRoomInviteResult(false, false, null, 0, msg, 401, "SESSION_REVOKED"));
                        return;
                    }

                    if (statusCode < 200 || statusCode >= 300)
                    {
                        string errCode = ExtractErrorCode(root);
                        string fallback = statusCode == 429
                            ? "Bạn vừa mời người chơi này. Vui lòng đợi vài giây."
                            : "Không thể gửi lời mời vào phòng.";
                        string errMsg = SimpleJson.ExtractErrorMessage(root, fallback);
                        int retryCooldown = statusCode == 429 ? 15 : 0;
                        onCompleted?.Invoke(new SendRoomInviteResult(false, false, null, retryCooldown, errMsg, statusCode, errCode));
                        return;
                    }

                    Dictionary<string, object> data = SimpleJson.GetObject(root, "data");
                    string inviteId = SimpleJson.GetString(data, "inviteId");
                    bool delivered = data != null && SimpleJson.TryGetBool(data, out bool d, "deliveredRealtime") && d;
                    int cooldown = (data != null && SimpleJson.TryGetInt(data, out int cd, "cooldownSeconds") && cd > 0) ? cd : 15;
                    string successMsg = SimpleJson.GetString(root, "message");
                    if (string.IsNullOrWhiteSpace(successMsg))
                    {
                        successMsg = delivered
                            ? "Đã gửi lời mời vào phòng!"
                            : "Đã gửi lời mời (bạn bè hiện chưa mở game).";
                    }

                    onCompleted?.Invoke(new SendRoomInviteResult(true, delivered, inviteId, cooldown, successMsg, statusCode));
                },
                error =>
                {
                    string msg = (!string.IsNullOrWhiteSpace(error) && error.IndexOf("Offline", StringComparison.OrdinalIgnoreCase) >= 0)
                        ? "Không có kết nối mạng."
                        : "Không thể kết nối máy chủ để gửi lời mời.";
                    onCompleted?.Invoke(new SendRoomInviteResult(false, false, null, 0, msg, 0));
                },
                bearerToken: token);
        }

        private IEnumerator DeclineInviteRoutine(string inviteId)
        {
            string token = AuthManager.Instance != null ? AuthManager.Instance.Token : null;
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(inviteId))
            {
                yield break;
            }

            string baseUrl = (AuthManager.ApiBaseUrl ?? string.Empty).TrimEnd('/');
            string url = $"{baseUrl}/api/room-invites/{UnityWebRequest.EscapeURL(inviteId.Trim())}/decline";

            yield return AuthHttpClient.PostRaw(
                url,
                "{}",
                (_, _) => { },
                _ => { },
                bearerToken: token);
        }

        // =====================================================================
        // AUTH HOOKS & WEBSOCKET PUSH LOOP
        // =====================================================================
        private void TryHookAuthEvents()
        {
            if (_authHooked || AuthManager.Instance == null)
            {
                return;
            }

            AuthManager.Instance.OnLoginSuccess -= HandleAuthLoggedIn;
            AuthManager.Instance.OnLoginSuccess += HandleAuthLoggedIn;
            AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
            AuthManager.Instance.OnLoggedOut += HandleAuthLoggedOut;
            _authHooked = true;
        }

        private void UnhookAuthEvents()
        {
            if (!_authHooked || AuthManager.Instance == null)
            {
                return;
            }

            AuthManager.Instance.OnLoginSuccess -= HandleAuthLoggedIn;
            AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
            _authHooked = false;
        }

        private void HandleAuthLoggedIn(AuthResponse _)
        {
            SyncWebSocketWithAuthState();
        }

        private void HandleAuthLoggedOut()
        {
            StopWebSocketLoop();
            ClearAllPendingInvites();
        }

        public void SyncWebSocketWithAuthState()
        {
            if (_isQuitting || AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn || string.IsNullOrWhiteSpace(AuthManager.Instance.Token))
            {
                StopWebSocketLoop();
                return;
            }

            string token = AuthManager.Instance.Token.Trim();
            if (_socketCts != null && !_socketCts.IsCancellationRequested &&
                string.Equals(_connectedToken, token, StringComparison.Ordinal))
            {
                return;
            }

            StopWebSocketLoop();

            Uri wsUri = BuildWebSocketUri(AuthManager.ApiBaseUrl);
            if (wsUri == null)
            {
                return;
            }

            _connectedToken = token;
            _socketCts = new CancellationTokenSource();
            CancellationToken ct = _socketCts.Token;

            _ = Task.Run(() => WebSocketReceiveLoopAsync(wsUri, token, ct), ct);
        }

        private void StopWebSocketLoop()
        {
            _isSocketConnected = false;
            _connectedToken = null;

            if (_socketCts != null)
            {
                try
                {
                    _socketCts.Cancel();
                }
                catch
                {
                    // Ignore cancellation errors during teardown.
                }

                _socketCts.Dispose();
                _socketCts = null;
            }
        }

        private async Task WebSocketReceiveLoopAsync(Uri wsUri, string bearerToken, CancellationToken ct)
        {
            int[] backoffSeconds = { 2, 4, 8, 15, 30 };
            int attempt = 0;

            while (!ct.IsCancellationRequested)
            {
                using (var socket = new ClientWebSocket())
                {
                    try
                    {
                        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
                        socket.Options.SetRequestHeader("Authorization", "Bearer " + bearerToken);

                        using (var connectTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            connectTimeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
                            await socket.ConnectAsync(wsUri, connectTimeoutCts.Token).ConfigureAwait(false);
                        }

                        _isSocketConnected = true;
                        attempt = 0;
                        Debug.Log($"[RoomInvite] WebSocket connected: {wsUri}");

                        byte[] buffer = new byte[4096];
                        using (var ms = new MemoryStream())
                        {
                            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                            {
                                ms.SetLength(0);
                                WebSocketReceiveResult result;
                                do
                                {
                                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                                    if (result.MessageType == WebSocketMessageType.Close)
                                    {
                                        break;
                                    }

                                    if (result.Count > 0)
                                    {
                                        ms.Write(buffer, 0, result.Count);
                                    }
                                }
                                while (!result.EndOfMessage && !ct.IsCancellationRequested);

                                if (result.MessageType == WebSocketMessageType.Close)
                                {
                                    break;
                                }

                                if (result.MessageType == WebSocketMessageType.Text && ms.Length > 0)
                                {
                                    string rawJson = Encoding.UTF8.GetString(ms.ToArray());
                                    HandleSocketTextFrame(rawJson);
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (WebSocketException ex)
                    {
                        // Stop retrying immediately if the server rejected the JWT with 401.
                        if (ex.Message != null && ex.Message.IndexOf("401", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Debug.LogWarning("[RoomInvite] WebSocket auth rejected (401); pausing reconnect until next login.");
                            break;
                        }

                        Debug.LogWarning($"[RoomInvite] WebSocket disconnected: {ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[RoomInvite] WebSocket error: {ex.Message}");
                    }
                    finally
                    {
                        _isSocketConnected = false;
                        if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
                        {
                            try
                            {
                                using (var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
                                {
                                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client closing", closeCts.Token).ConfigureAwait(false);
                                }
                            }
                            catch
                            {
                                // Ignore close errors on already-dropped sockets.
                            }
                        }
                    }
                }

                if (ct.IsCancellationRequested)
                {
                    break;
                }

                int delaySec = backoffSeconds[Math.Min(attempt, backoffSeconds.Length - 1)];
                attempt++;
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delaySec), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            _isSocketConnected = false;
        }

        private void HandleSocketTextFrame(string rawJson)
        {
            Dictionary<string, object> envelope = SimpleJson.ParseObject(rawJson);
            if (envelope == null)
            {
                return;
            }

            string eventType = SimpleJson.GetString(envelope, "type");
            if (!string.Equals(eventType, "ROOM_INVITE_RECEIVED", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Dictionary<string, object> data = SimpleJson.GetObject(envelope, "data");
            if (data == null)
            {
                return;
            }

            string inviteId = SimpleJson.GetString(data, "inviteId");
            string inviterUserId = SimpleJson.GetString(data, "inviterUserId");
            string inviterUsername = SimpleJson.GetString(data, "inviterUsername");
            string targetUserId = SimpleJson.GetString(data, "targetUserId");
            string roomName = SimpleJson.GetString(data, "roomName");
            string lobbyCode = SimpleJson.GetString(data, "lobbyCode");
            string sessionId = SimpleJson.GetString(data, "sessionId");
            string roomPassword = SimpleJson.GetString(data, "roomPassword");
            DateTime createdAtUtc = ParseUtcOrDefault(SimpleJson.GetString(data, "createdAtUtc"), DateTime.UtcNow);
            DateTime expiresAtUtc = ParseUtcOrDefault(SimpleJson.GetString(data, "expiresAtUtc"), createdAtUtc.AddSeconds(60));

            // Capture monotonic realtime on main thread inside Update if needed; approximate safely here via DateTime diff.
            // To avoid calling UnityEngine.Time from a worker thread, pass -1 and stamp receivedRealtime on drain,
            // or compute accurate TTL now and stamp in Update.
            _incomingQueue.Enqueue(new RoomInviteDto(
                inviteId,
                inviterUserId,
                inviterUsername,
                targetUserId,
                roomName,
                lobbyCode,
                sessionId,
                roomPassword,
                createdAtUtc,
                expiresAtUtc,
                receivedRealtime: -1f));
        }

        private static Uri BuildWebSocketUri(string apiBaseUrl)
        {
            if (string.IsNullOrWhiteSpace(apiBaseUrl))
            {
                return null;
            }

            string trimmed = apiBaseUrl.Trim().TrimEnd('/');
            string wsBase;
            if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                wsBase = "wss://" + trimmed.Substring("https://".Length);
            }
            else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                wsBase = "ws://" + trimmed.Substring("http://".Length);
            }
            else
            {
                wsBase = "wss://" + trimmed;
            }

            return Uri.TryCreate(wsBase + WebSocketPath, UriKind.Absolute, out Uri uri) ? uri : null;
        }

        private static DateTime ParseUtcOrDefault(string isoString, DateTime fallbackUtc)
        {
            if (!string.IsNullOrWhiteSpace(isoString) &&
                DateTime.TryParse(
                    isoString,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime parsed))
            {
                return parsed.ToUniversalTime();
            }

            return fallbackUtc;
        }

        private static string ExtractErrorCode(Dictionary<string, object> root)
        {
            if (root == null) return string.Empty;
            string code = SimpleJson.GetString(root, "errorCode", "code");
            if (!string.IsNullOrWhiteSpace(code)) return code;
            Dictionary<string, object> data = SimpleJson.GetObject(root, "data");
            return data != null ? SimpleJson.GetString(data, "errorCode", "code") : string.Empty;
        }
    }
}
