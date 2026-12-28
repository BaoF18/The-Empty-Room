using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using TER.Auth;
using TER.Player.Character;
using TER.Player.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace TER.Services
{
    /// <summary>
    /// Host-authoritative live room reporter that mirrors active multiplayer room state
    /// to the Backend Admin Live Room Monitor without ever blocking gameplay or exposing room passwords.
    /// Only the active Host (IsHost &amp;&amp; IsServer) reports; regular clients never call these endpoints.
    /// </summary>
    public sealed class LiveRoomReporter : MonoBehaviour
    {
        private const float HeartbeatIntervalSeconds = 25f;
        private const float DebounceDelaySeconds = 0.4f;
        private const int RequestTimeoutSeconds = 6;
        private const int QuitRequestTimeoutMs = 1200;

        private const string SyncEndpointPath = "/api/live-rooms/sync";
        private const string CloseEndpointPrefix = "/api/live-rooms/";

        private static LiveRoomReporter _instance;
        private static readonly HttpClient QuitHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMilliseconds(QuitRequestTimeoutMs)
        };

        private readonly Dictionary<ulong, DateTime> _clientJoinedAtUtc = new Dictionary<ulong, DateTime>(8);
        private string _activeReportedRoomId;
        private string _lastKnownAuthToken;
        private AuthManager _hookedAuthManager;

        private Coroutine _heartbeatCoroutine;
        private Coroutine _debounceCoroutine;
        private bool _isSyncRequestInFlight;
        private bool _syncQueuedAfterInFlight;
        private string _pendingOverrideSceneName;
        private bool? _pendingForceInGame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapAfterSceneLoad()
        {
            EnsureInstance();
        }

        public static LiveRoomReporter EnsureInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindFirstObjectByType<LiveRoomReporter>();
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject("LiveRoomReporter_Auto");
            _instance = go.AddComponent<LiveRoomReporter>();
            return _instance;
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
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleUnitySceneLoaded;
            PlayerCharacterAppearance.OnAnyCharacterAppearanceChanged += HandlePlayerMetadataChanged;
            PlayerNetworkSync.OnAnyPlayerDisplayNameChanged += HandlePlayerMetadataChanged;
            TryHookAuthEvents();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleUnitySceneLoaded;
            PlayerCharacterAppearance.OnAnyCharacterAppearanceChanged -= HandlePlayerMetadataChanged;
            PlayerNetworkSync.OnAnyPlayerDisplayNameChanged -= HandlePlayerMetadataChanged;
            UnhookAuthEvents();
            StopAllReporterCoroutines();
        }

        private void Update()
        {
            TryHookAuthEvents();

            if (AuthManager.Instance != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.Token))
            {
                _lastKnownAuthToken = AuthManager.Instance.Token;
            }
        }

        private void OnApplicationQuit()
        {
            if (!string.IsNullOrWhiteSpace(_activeReportedRoomId))
            {
                HandleHostRoomClosedInternal(_activeReportedRoomId, isApplicationQuit: true);
            }
        }

        // =========================================================================
        // PUBLIC STATIC HOOKS CALLED BY SessionManager (HOST-ONLY)
        // =========================================================================

        public static void NotifyHostRoomCreated()
        {
            LiveRoomReporter inst = EnsureInstance();
            if (inst == null || !IsActiveHost())
                return;

            inst._clientJoinedAtUtc.Clear();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                inst._clientJoinedAtUtc[nm.LocalClientId] = DateTime.UtcNow;
            }

            inst.StartHeartbeatLoop();
            inst.TriggerImmediateSync(overrideSceneName: null, forceInGame: false);
        }

        public static void NotifyHostPlayerJoined(ulong clientId)
        {
            LiveRoomReporter inst = EnsureInstance();
            if (inst == null || !IsActiveHost())
                return;

            if (!inst._clientJoinedAtUtc.ContainsKey(clientId))
            {
                inst._clientJoinedAtUtc[clientId] = DateTime.UtcNow;
            }

            inst.EnsureHeartbeatLoopRunning();
            inst.ScheduleDebouncedSync();
        }

        public static void NotifyHostPlayerLeft(ulong clientId)
        {
            LiveRoomReporter inst = EnsureInstance();
            if (inst == null || !IsActiveHost())
                return;

            inst._clientJoinedAtUtc.Remove(clientId);
            inst.ScheduleDebouncedSync();
        }

        public static void NotifyHostRoomStateChanged(string overrideSceneName = null, bool? forceInGame = null)
        {
            LiveRoomReporter inst = EnsureInstance();
            if (inst == null || !IsActiveHost())
                return;

            inst.EnsureHeartbeatLoopRunning();
            inst.TriggerImmediateSync(overrideSceneName, forceInGame);
        }

        public static void NotifyHostRoomClosed(string roomIdOverride = null, bool isApplicationQuit = false)
        {
            if (_instance == null)
                return;

            _instance.HandleHostRoomClosedInternal(roomIdOverride, isApplicationQuit);
        }

        // =========================================================================
        // INTERNAL EVENT HANDLERS
        // =========================================================================

        private void TryHookAuthEvents()
        {
            AuthManager auth = AuthManager.Instance;
            if (auth == _hookedAuthManager)
                return;

            UnhookAuthEvents();
            if (auth == null)
                return;

            _hookedAuthManager = auth;
            _hookedAuthManager.OnLoggedOut += HandleAuthEnded;
            _hookedAuthManager.OnSessionRevoked += HandleAuthSessionRevoked;

            if (!string.IsNullOrWhiteSpace(_hookedAuthManager.Token))
            {
                _lastKnownAuthToken = _hookedAuthManager.Token;
            }
        }

        private void UnhookAuthEvents()
        {
            if (_hookedAuthManager == null)
                return;

            _hookedAuthManager.OnLoggedOut -= HandleAuthEnded;
            _hookedAuthManager.OnSessionRevoked -= HandleAuthSessionRevoked;
            _hookedAuthManager = null;
        }

        private void HandleAuthEnded()
        {
            if (!string.IsNullOrWhiteSpace(_activeReportedRoomId))
            {
                HandleHostRoomClosedInternal(_activeReportedRoomId, isApplicationQuit: false);
            }
        }

        private void HandleAuthSessionRevoked(string _)
        {
            HandleAuthEnded();
        }

        private void HandlePlayerMetadataChanged()
        {
            if (!IsActiveHost())
                return;

            EnsureHeartbeatLoopRunning();
            ScheduleDebouncedSync();
        }

        private void HandleUnitySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsActiveHost())
            {
                if (!string.IsNullOrWhiteSpace(_activeReportedRoomId))
                {
                    HandleHostRoomClosedInternal(_activeReportedRoomId, isApplicationQuit: false);
                }
                return;
            }

            bool inGame = SessionManager.IsMatchInProgress || !SessionManager.IsMultiplayerLobbyScene(scene.name);
            EnsureHeartbeatLoopRunning();
            TriggerImmediateSync(overrideSceneName: scene.name, forceInGame: inGame);
        }

        private static bool IsActiveHost()
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening && nm.IsHost && nm.IsServer;
        }

        // =========================================================================
        // SYNC SCHEDULING & HEARTBEAT
        // =========================================================================

        private void EnsureHeartbeatLoopRunning()
        {
            if (_heartbeatCoroutine == null && isActiveAndEnabled)
            {
                StartHeartbeatLoop();
            }
        }

        private void StartHeartbeatLoop()
        {
            if (_heartbeatCoroutine != null)
            {
                StopCoroutine(_heartbeatCoroutine);
                _heartbeatCoroutine = null;
            }

            if (isActiveAndEnabled)
            {
                _heartbeatCoroutine = StartCoroutine(HeartbeatLoopCoroutine());
            }
        }

        private void StopAllReporterCoroutines()
        {
            if (_heartbeatCoroutine != null)
            {
                StopCoroutine(_heartbeatCoroutine);
                _heartbeatCoroutine = null;
            }

            if (_debounceCoroutine != null)
            {
                StopCoroutine(_debounceCoroutine);
                _debounceCoroutine = null;
            }
        }

        private IEnumerator HeartbeatLoopCoroutine()
        {
            WaitForSecondsRealtime wait = new WaitForSecondsRealtime(HeartbeatIntervalSeconds);
            while (true)
            {
                yield return wait;

                if (!IsActiveHost())
                {
                    if (!string.IsNullOrWhiteSpace(_activeReportedRoomId))
                    {
                        HandleHostRoomClosedInternal(_activeReportedRoomId, isApplicationQuit: false);
                    }
                    _heartbeatCoroutine = null;
                    yield break;
                }

                TriggerImmediateSync(overrideSceneName: null, forceInGame: null);
            }
        }

        private void ScheduleDebouncedSync()
        {
            if (!isActiveAndEnabled || !IsActiveHost())
                return;

            if (_debounceCoroutine != null)
            {
                StopCoroutine(_debounceCoroutine);
            }

            _debounceCoroutine = StartCoroutine(DebouncedSyncCoroutine());
        }

        private IEnumerator DebouncedSyncCoroutine()
        {
            yield return new WaitForSecondsRealtime(DebounceDelaySeconds);
            _debounceCoroutine = null;
            TriggerImmediateSync(overrideSceneName: null, forceInGame: null);
        }

        private void TriggerImmediateSync(string overrideSceneName, bool? forceInGame)
        {
            if (!isActiveAndEnabled || !IsActiveHost())
                return;

            if (!string.IsNullOrWhiteSpace(overrideSceneName))
                _pendingOverrideSceneName = overrideSceneName;

            if (forceInGame.HasValue)
                _pendingForceInGame = forceInGame.Value;

            if (_isSyncRequestInFlight)
            {
                _syncQueuedAfterInFlight = true;
                return;
            }

            string sceneOverride = _pendingOverrideSceneName;
            bool? inGameOverride = _pendingForceInGame;
            _pendingOverrideSceneName = null;
            _pendingForceInGame = null;

            StartCoroutine(SendSyncRoomCoroutine(sceneOverride, inGameOverride));
        }

        // =========================================================================
        // NON-BLOCKING HTTP SYNC & CLOSE
        // =========================================================================

        private IEnumerator SendSyncRoomCoroutine(string overrideSceneName, bool? forceInGame)
        {
            if (!IsActiveHost())
                yield break;

            string token = ResolveBearerToken();
            if (string.IsNullOrWhiteSpace(token))
                yield break;

            if (!TryBuildSyncPayloadJson(overrideSceneName, forceInGame, out string roomId, out string jsonBody))
                yield break;

            _activeReportedRoomId = roomId;
            _isSyncRequestInFlight = true;

            string url = $"{AuthConfig.ApiBaseUrl}{SyncEndpointPath}";
            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);

            UnityWebRequest request = null;
            try
            {
                request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
                request.uploadHandler = new UploadHandlerRaw(bodyBytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = RequestTimeoutSeconds;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LiveRoomReporter] Failed to prepare live room sync request: {ex.Message}");
                request?.Dispose();
                _isSyncRequestInFlight = false;
                yield break;
            }

            yield return request.SendWebRequest();

            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning(
                        $"[LiveRoomReporter] Live room sync failed (HTTP {request.responseCode}): {request.error}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LiveRoomReporter] Error reading live room sync response: {ex.Message}");
            }
            finally
            {
                request.Dispose();
                _isSyncRequestInFlight = false;
            }

            if (_syncQueuedAfterInFlight)
            {
                _syncQueuedAfterInFlight = false;
                if (IsActiveHost() && isActiveAndEnabled)
                {
                    TriggerImmediateSync(overrideSceneName: null, forceInGame: null);
                }
            }
        }

        private void HandleHostRoomClosedInternal(string roomIdOverride, bool isApplicationQuit)
        {
            string targetRoomId = !string.IsNullOrWhiteSpace(roomIdOverride)
                ? roomIdOverride.Trim()
                : _activeReportedRoomId;

            _activeReportedRoomId = null;
            _syncQueuedAfterInFlight = false;
            _pendingOverrideSceneName = null;
            _pendingForceInGame = null;
            _clientJoinedAtUtc.Clear();
            StopAllReporterCoroutines();

            if (string.IsNullOrWhiteSpace(targetRoomId))
                return;

            string token = ResolveBearerToken();
            if (string.IsNullOrWhiteSpace(token))
                return;

            if (isApplicationQuit || !isActiveAndEnabled)
            {
                SendCloseRoomBestEffortOnQuit(targetRoomId, token);
            }
            else
            {
                StartCoroutine(SendCloseRoomCoroutine(targetRoomId, token));
            }
        }

        private IEnumerator SendCloseRoomCoroutine(string roomId, string token)
        {
            string url = $"{AuthConfig.ApiBaseUrl}{CloseEndpointPrefix}{Uri.EscapeDataString(roomId)}";
            UnityWebRequest request = null;

            try
            {
                request = UnityWebRequest.Delete(url);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = RequestTimeoutSeconds;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LiveRoomReporter] Failed to prepare live room close request: {ex.Message}");
                request?.Dispose();
                yield break;
            }

            yield return request.SendWebRequest();

            try
            {
                // Ignore 404 silently because the room may already have been evicted or closed.
                if (request.result != UnityWebRequest.Result.Success && request.responseCode != 404)
                {
                    Debug.LogWarning(
                        $"[LiveRoomReporter] Live room close failed (HTTP {request.responseCode}): {request.error}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LiveRoomReporter] Error reading live room close response: {ex.Message}");
            }
            finally
            {
                request.Dispose();
            }
        }

        private static void SendCloseRoomBestEffortOnQuit(string roomId, string token)
        {
            try
            {
                string url = $"{AuthConfig.ApiBaseUrl}{CloseEndpointPrefix}{Uri.EscapeDataString(roomId)}";
                using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Delete, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                // Brief bounded wait so Host room cleanup finishes before OS process exit without hanging.
                QuitHttpClient.SendAsync(req).Wait(QuitRequestTimeoutMs);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LiveRoomReporter] Best-effort quit cleanup skipped: {ex.Message}");
            }
        }

        private string ResolveBearerToken()
        {
            if (AuthManager.Instance != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.Token))
            {
                _lastKnownAuthToken = AuthManager.Instance.Token;
                return _lastKnownAuthToken;
            }

            return _lastKnownAuthToken;
        }

        // =========================================================================
        // STRICT JSON PAYLOAD BUILDER (NEVER EXPOSES PLAIN-TEXT PASSWORD)
        // =========================================================================

        private bool TryBuildSyncPayloadJson(
            string overrideSceneName,
            bool? forceInGame,
            out string roomId,
            out string jsonBody)
        {
            roomId = null;
            jsonBody = null;

            SessionManager sessionMgr = SessionManager.Instance;
            NetworkManager nm = NetworkManager.Singleton;
            if (sessionMgr == null || nm == null || !nm.IsHost || !nm.IsServer)
                return false;

            if (!sessionMgr.TryGetHostRoomSnapshotMetadata(
                out roomId,
                out string lobbyCode,
                out string roomName,
                out bool hasPassword,
                out int maxPlayers,
                out bool isLoadedFromSave,
                out DateTime? createdAtUtc,
                out DateTime? matchStartedAtUtc))
            {
                return false;
            }

            string currentScene = !string.IsNullOrWhiteSpace(overrideSceneName)
                ? overrideSceneName.Trim()
                : SceneManager.GetActiveScene().name;

            if (string.IsNullOrWhiteSpace(currentScene))
                currentScene = SessionManager.MultiplayerSceneName;

            bool isInGame = forceInGame.HasValue
                ? forceInGame.Value
                : (SessionManager.IsMatchInProgress || !SessionManager.IsMultiplayerLobbyScene(currentScene));

            string status = isInGame ? "IN_GAME" : "WAITING";
            DateTime? effectiveMatchStartedAt = isInGame
                ? (matchStartedAtUtc ?? DateTime.UtcNow)
                : null;

            StringBuilder sb = new StringBuilder(512);
            sb.Append('{');

            sb.Append("\"roomId\":");
            AppendJsonString(sb, roomId);

            sb.Append(",\"lobbyCode\":");
            AppendJsonString(sb, lobbyCode ?? string.Empty);

            sb.Append(",\"roomName\":");
            AppendJsonString(sb, roomName ?? string.Empty);

            sb.Append(",\"hasPassword\":");
            sb.Append(hasPassword ? "true" : "false");

            sb.Append(",\"maxPlayers\":");
            sb.Append(Mathf.Clamp(maxPlayers, 1, 8).ToString(CultureInfo.InvariantCulture));

            sb.Append(",\"isLoadedFromSave\":");
            sb.Append(isLoadedFromSave ? "true" : "false");

            sb.Append(",\"status\":");
            AppendJsonString(sb, status);

            sb.Append(",\"currentScene\":");
            AppendJsonString(sb, currentScene);

            sb.Append(",\"createdAtUtc\":");
            AppendJsonUtcTimestamp(sb, createdAtUtc);

            sb.Append(",\"matchStartedAtUtc\":");
            AppendJsonUtcTimestamp(sb, effectiveMatchStartedAt);

            sb.Append(",\"players\":[");
            AppendPlayersJsonArray(sb, nm, sessionMgr);
            sb.Append("]}");

            jsonBody = sb.ToString();
            return true;
        }

        private void AppendPlayersJsonArray(StringBuilder sb, NetworkManager nm, SessionManager sessionMgr)
        {
            ulong hostClientId = nm.LocalClientId;
            bool hostIncluded = false;
            bool wroteAny = false;

            IReadOnlyList<NetworkClient> clients = nm.ConnectedClientsList;
            if (clients != null)
            {
                for (int i = 0; i < clients.Count; i++)
                {
                    NetworkClient client = clients[i];
                    if (client == null)
                        continue;

                    ulong clientId = client.ClientId;
                    bool isHost = clientId == hostClientId;
                    if (isHost)
                        hostIncluded = true;

                    ResolvePlayerFields(clientId, client.PlayerObject, isHost, sessionMgr,
                        out string userId, out string username, out string characterKey, out DateTime joinedAtUtc);

                    if (wroteAny)
                        sb.Append(',');
                    AppendPlayerJsonObject(sb, userId, username, characterKey, isHost, joinedAtUtc);
                    wroteAny = true;
                }
            }

            if (!hostIncluded)
            {
                NetworkObject localPlayerObj = nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
                ResolvePlayerFields(hostClientId, localPlayerObj, isHost: true, sessionMgr,
                    out string userId, out string username, out string characterKey, out DateTime joinedAtUtc);

                if (wroteAny)
                    sb.Append(',');
                AppendPlayerJsonObject(sb, userId, username, characterKey, isHost: true, joinedAtUtc);
            }
        }

        private void ResolvePlayerFields(
            ulong clientId,
            NetworkObject playerObject,
            bool isHost,
            SessionManager sessionMgr,
            out string userId,
            out string username,
            out string characterKey,
            out DateTime joinedAtUtc)
        {
            userId = null;
            if (sessionMgr.TryGetHostAccountId(clientId, out string mappedAccountId) &&
                !string.IsNullOrWhiteSpace(mappedAccountId))
            {
                userId = mappedAccountId.Trim();
            }
            else if (isHost && AuthManager.Instance != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.UserId))
            {
                userId = AuthManager.Instance.UserId.Trim();
            }

            username = null;
            if (playerObject != null)
            {
                PlayerNetworkSync netSync = playerObject.GetComponent<PlayerNetworkSync>();
                if (netSync != null)
                {
                    string syncedName = netSync.GetDisplayNameForSave();
                    if (!string.IsNullOrWhiteSpace(syncedName))
                        username = syncedName.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(username) && isHost &&
                AuthManager.Instance != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.Username))
            {
                username = AuthManager.Instance.Username.Trim();
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                username = isHost ? "Host" : $"Player {clientId}";
            }

            characterKey = null;
            if (playerObject != null)
            {
                PlayerCharacterAppearance appearance = playerObject.GetComponent<PlayerCharacterAppearance>();
                if (appearance != null && !string.IsNullOrWhiteSpace(appearance.SyncedCharacterKey))
                {
                    characterKey = appearance.SyncedCharacterKey.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(characterKey) && isHost)
            {
                characterKey = CharacterSelection.SelectedId;
            }

            if (string.IsNullOrWhiteSpace(characterKey))
            {
                characterKey = CharacterSelection.DefaultId;
            }

            if (!_clientJoinedAtUtc.TryGetValue(clientId, out joinedAtUtc))
            {
                joinedAtUtc = DateTime.UtcNow;
                _clientJoinedAtUtc[clientId] = joinedAtUtc;
            }
        }

        private static void AppendPlayerJsonObject(
            StringBuilder sb,
            string userId,
            string username,
            string characterKey,
            bool isHost,
            DateTime joinedAtUtc)
        {
            sb.Append('{');

            sb.Append("\"userId\":");
            if (string.IsNullOrWhiteSpace(userId))
                sb.Append("null");
            else
                AppendJsonString(sb, userId);

            sb.Append(",\"username\":");
            AppendJsonString(sb, username);

            sb.Append(",\"characterKey\":");
            AppendJsonString(sb, characterKey);

            sb.Append(",\"isHost\":");
            sb.Append(isHost ? "true" : "false");

            sb.Append(",\"joinedAtUtc\":");
            AppendJsonUtcTimestamp(sb, joinedAtUtc);

            sb.Append('}');
        }

        private static void AppendJsonUtcTimestamp(StringBuilder sb, DateTime? utcValue)
        {
            if (!utcValue.HasValue)
            {
                sb.Append("null");
                return;
            }

            DateTime normalized = utcValue.Value.Kind == DateTimeKind.Utc
                ? utcValue.Value
                : utcValue.Value.ToUniversalTime();

            AppendJsonString(sb, normalized.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}

