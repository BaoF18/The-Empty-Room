using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using TER.Player.Core;
using TER.Player.Networking;
using TER.RunEnd;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace TER.Services
{
    public enum GameDifficulty
    {
        Easy = 0,
        Medium = 1,
        Hard = 2
    }

    [Serializable]
    public class RoundSceneEntry
    {
        public string sceneName = FloorRecipe.ProceduralMapScene;
        [Min(0f)] public float weight = 1f;
        [Tooltip("Bật: generate map theo Round Rules. Tắt: scene dựng sẵn, bỏ qua generate và đồ trên sàn.")]
        public bool procedural = true;
    }

    public class SessionManager : MonoBehaviour
    {
        public const string MultiplayerSceneName = "Multiplayer 1";

        public static bool IsMultiplayerLobbyScene(string sceneName)
        {
            return sceneName == MultiplayerSceneName || sceneName == "Multiplayer";
        }

        public static int TargetSeed = 0;
        public static int RunTotalKills;
        public static float RunTotalTime;
        public static int FloorIndex;
        public static int RunTeamCoins;
        public static readonly Dictionary<ulong, int> RunKillsPerPlayer = new Dictionary<ulong, int>();

        // Tracks whether the current run began with teammates and whether the host elected to continue solo.
        public static bool RunStartedWithMultiplePlayers;
        public static bool HostChoseContinueSolo;

        public static bool IsMatchInProgress { get; private set; }
        public static bool IsSessionBusy { get; private set; }
        public static string PendingDisconnectNotice { get; private set; }

        // --- [BƯỚC 1 - CẤU HÌNH ĐỘ KHÓ & SỐ MÀN THEO GDD] ---
        public static GameDifficulty SelectedDifficulty = GameDifficulty.Easy;
        public static int SelectedLevelCount = 2;
        public static int SelectedSingleFloorIndex = 0;

        public static event Action OnRoomConfigSynced;
        public static event Action<string> OnDisconnectedFromSession;

        [Header("GDD Room Rules")]
        [SerializeField] private int minPlayersToStart = 2;
        [Tooltip("Bật true để bạn có thể tự bấm Start 1 mình khi test trong Editor")]
        [SerializeField] private bool allowSoloTestInEditor = true;
        [Tooltip("Timeout (ms) applied to UnityTransport so host/client drops are detected quickly.")]
        [SerializeField, Min(3000)] private int disconnectTimeoutMs = 10000;

        [Header("Lobby Multi-Spawn Points (Tùy chọn)")]
        [Tooltip("Optional 4 lobby standing Transform slots. When unassigned, players are spaced evenly by lobbySlotSpacing.")]
        [SerializeField] private Transform[] lobbySpawnPoints = new Transform[4];
        [SerializeField, Min(0.5f)] private float lobbySlotSpacing = 2f;

        private readonly Dictionary<ulong, int> allocatedLobbySlots = new Dictionary<ulong, int>(4);
        private readonly Dictionary<ulong, float> lobbySlotAllocatedAt = new Dictionary<ulong, float>(4);
        private readonly Dictionary<ulong, string> connectedAccountIds = new Dictionary<ulong, string>(4);

        public static string[] MapScenes => SceneNames();

        public static int RoundCount => Mathf.Clamp(SelectedLevelCount, 1, FloorRecipe.MaxRounds);

        public static bool IsFinalFloor => FloorIndex >= RoundCount - 1;

        public static string ActiveSceneName { get; private set; }

        public static string CurrentMapScene =>
            string.IsNullOrEmpty(ActiveSceneName) ? FloorRecipe.ProceduralMapScene : ActiveSceneName;

        public static FloorRecipe CurrentRecipe()
        {
            return FloorRecipe.Resolve(SelectedDifficulty, FloorIndex, RoundCount, TargetSeed);
        }

        private static SessionManager _instance;
        public static SessionManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<SessionManager>();
                    if (_instance == null)
                    {
                        GameObject go = new GameObject("SessionManager_Auto");
                        _instance = go.AddComponent<SessionManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Settings")]
        [SerializeField] private int maxPlayersPerRoom = 4;

        [Header("Round Rules — sửa trên Inspector. Scene Home, component SessionManager.")]
        [SerializeField] private FloorRoundRules roundRules = null;

        [Header("Scene mỗi vòng — host bốc theo trọng số. Weight 0 = không trúng.")]
        [SerializeField] private List<RoundSceneEntry> roundScenes = new List<RoundSceneEntry>();

        public Action<List<ISessionInfo>> OnSessionListUpdated;
        public Action<string> OnError;
        public Action<string, string> OnJoinSuccess;

        // Sự kiện yêu cầu UI bật bảng nhập Pass. (target = ID hoặc Code, isCode = true/false)
        public Action<string, bool> OnRequirePassword;

        private ISession currentSession;
        private string currentRoomPassword = string.Empty;

        /// <summary>
        /// True while the local player is currently joined to or hosting an active Unity Cloud Session.
        /// </summary>
        public bool HasActiveSession => currentSession != null;
        private bool currentRoomLoadedFromSave;
        private DateTime? currentRoomCreatedAtUtc;
        private DateTime? currentMatchStartedAtUtc;

        /// <summary>
        /// Looks up the authenticated backend UserId recorded for a connected client during ConnectionApproval.
        /// </summary>
        public bool TryGetHostAccountId(ulong clientId, out string accountId)
        {
            return connectedAccountIds.TryGetValue(clientId, out accountId);
        }

        /// <summary>
        /// Reads host-authoritative room metadata for live monitoring without ever exposing the plain-text password.
        /// </summary>
        public bool TryGetHostRoomSnapshotMetadata(
            out string roomId,
            out string lobbyCode,
            out string roomName,
            out bool hasPassword,
            out int maxPlayers,
            out bool isLoadedFromSave,
            out DateTime? createdAtUtc,
            out DateTime? matchStartedAtUtc)
        {
            roomId = null;
            lobbyCode = null;
            roomName = null;
            hasPassword = false;
            maxPlayers = Mathf.Clamp(maxPlayersPerRoom, 1, 8);
            isLoadedFromSave = currentRoomLoadedFromSave;
            createdAtUtc = currentRoomCreatedAtUtc;
            matchStartedAtUtc = currentMatchStartedAtUtc;

            if (currentSession == null)
                return false;

            roomId = !string.IsNullOrWhiteSpace(currentSession.Id)
                ? currentSession.Id
                : currentSession.Code;

            if (string.IsNullOrWhiteSpace(roomId))
                return false;

            lobbyCode = currentSession.Code ?? string.Empty;
            roomName = currentSession.Name ?? string.Empty;
            hasPassword = !string.IsNullOrEmpty(currentRoomPassword);
            maxPlayers = Mathf.Clamp(currentSession.MaxPlayers > 0 ? currentSession.MaxPlayers : maxPlayersPerRoom, 1, 8);
            isLoadedFromSave = currentRoomLoadedFromSave || TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad;
            return true;
        }

        private string GetCurrentSessionRoomId()
        {
            if (currentSession == null)
                return null;

            return !string.IsNullOrWhiteSpace(currentSession.Id)
                ? currentSession.Id
                : currentSession.Code;
        }

        /// <summary>
        /// Builds a stable, immutable Vivox voice channel identifier for a Unity Multiplayer Session.
        /// Prefers Session.Id (then Session.Code) over the player-typed room display name so Host and
        /// all Clients always join the exact same Vivox channel regardless of Vietnamese accents or symbols.
        /// </summary>
        public static string BuildVoiceChannelName(ISession session)
        {
            if (session == null)
                return string.Empty;

            return BuildVoiceChannelName(session.Id, session.Code, session.Name);
        }

        /// <summary>
        /// Deterministic voice channel builder usable by both runtime SessionManager and unit tests.
        /// </summary>
        public static string BuildVoiceChannelName(string sessionId, string sessionCode, string fallbackRoomName = null)
        {
            string rawChannel;
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                rawChannel = "ter_room_" + sessionId.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(sessionCode))
            {
                rawChannel = "ter_room_" + sessionCode.Trim();
            }
            else
            {
                rawChannel = fallbackRoomName ?? string.Empty;
            }

            return TER.Voice.VivoxManager.SanitizeChannelName(rawChannel);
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
            EnsureRules();
            EnsureScenes();
        }

        static FloorRoundRules fallbackRules;

        public static FloorRoundRules ActiveRules
        {
            get
            {
                if (_instance != null)
                {
                    _instance.EnsureRules();
                    return _instance.roundRules;
                }

                if (fallbackRules == null || !fallbackRules.IsUsable)
                    fallbackRules = FloorRoundRules.CreateDefault();
                return fallbackRules;
            }
        }

        void EnsureRules()
        {
            if (roundRules == null || !roundRules.IsUsable)
                roundRules = FloorRoundRules.CreateDefault();
        }

        void EnsureScenes()
        {
            if (roundScenes == null)
                roundScenes = new List<RoundSceneEntry>();
            if (roundScenes.Count == 0)
                roundScenes.Add(DefaultScene());
        }

        static RoundSceneEntry DefaultScene()
        {
            return new RoundSceneEntry
            {
                sceneName = FloorRecipe.ProceduralMapScene,
                weight = 1f,
                procedural = true
            };
        }

        static List<RoundSceneEntry> SourceScenes()
        {
            if (_instance != null)
            {
                _instance.EnsureScenes();
                return _instance.roundScenes;
            }

            return new List<RoundSceneEntry> { DefaultScene() };
        }

        static List<RoundSceneEntry> UsableScenes()
        {
            List<RoundSceneEntry> source = SourceScenes();
            List<RoundSceneEntry> usable = new List<RoundSceneEntry>();
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < source.Count; i++)
            {
                RoundSceneEntry row = source[i];
                if (row == null || string.IsNullOrWhiteSpace(row.sceneName) || row.weight <= 0f)
                    continue;

                string name = row.sceneName.Trim();
                if (!seen.Add(name))
                {
                    Debug.LogWarning("[SessionManager] Scene " + name + " bị lặp. Chỉ giữ dòng đầu.");
                    continue;
                }

                usable.Add(row);
            }

            return usable;
        }

        static string[] SceneNames()
        {
            List<RoundSceneEntry> rows = UsableScenes();
            if (rows.Count == 0)
                return new[] { FloorRecipe.ProceduralMapScene };

            string[] names = new string[rows.Count];
            for (int i = 0; i < rows.Count; i++)
                names[i] = rows[i].sceneName.Trim();
            return names;
        }

        public static string RollSceneForRound()
        {
            List<RoundSceneEntry> rows = UsableScenes();
            float total = 0f;
            for (int i = 0; i < rows.Count; i++)
                total += rows[i].weight;

            if (total <= 0f)
            {
                Debug.LogWarning("[SessionManager] Không có scene nào có trọng số. Dùng Level_0_Net.");
                ActiveSceneName = FloorRecipe.ProceduralMapScene;
                return ActiveSceneName;
            }

            float roll = UnityEngine.Random.value * total;
            for (int i = 0; i < rows.Count; i++)
            {
                roll -= rows[i].weight;
                if (roll <= 0f)
                {
                    ActiveSceneName = rows[i].sceneName.Trim();
                    return ActiveSceneName;
                }
            }

            ActiveSceneName = rows[rows.Count - 1].sceneName.Trim();
            return ActiveSceneName;
        }

        public static bool IsProceduralScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
                return true;

            string name = sceneName.Trim();
            List<RoundSceneEntry> source = SourceScenes();
            for (int i = 0; i < source.Count; i++)
            {
                RoundSceneEntry row = source[i];
                if (row == null || string.IsNullOrWhiteSpace(row.sceneName) || row.weight <= 0f)
                    continue;
                if (row.sceneName.Trim() == name)
                    return row.procedural;
            }

            return name == FloorRecipe.ProceduralMapScene;
        }

        private const string RoomConfigMsgName = "TER_RoomConfig";
        private const string HostClosingMsgName = "TER_HostClosing";
        private const string RoomStatePropertyKey = "room_state";
        private const string RoomStateLobby = "lobby";
        private const string RoomStateInGame = "in_game";

        public const string ReasonRoomFull = "Room is full";
        public const string ReasonMatchInProgress = "Room in game";
        public const string ReasonDuplicateAccount = "Duplicate account";
        public const string RoomFullUserMessage = "Phòng đã đầy! Vui lòng chọn phòng khác.";

        private NetworkManager hookedNetworkManager;
        private NetworkSceneManager hookedSceneManager;
        private CustomMessagingManager hookedMessagingManager;
        private ISession hookedSession;

        private bool isStartingMatch;
        private bool isLeavingSession;
        private bool localInitiatedLeave;
        private string receivedHostCloseReason;

        private void Update()
        {
            TryHookNetworkLifecycle();
            TryHookSceneManager();
            TryHookRoomConfigMessaging();
        }

        private void OnDestroy()
        {
            UnhookAllNetworkAndSessionEvents();
        }

        private void OnApplicationQuit()
        {
            LeaveSessionForApplicationQuit();
        }

        public static string ConsumePendingDisconnectNotice()
        {
            string notice = PendingDisconnectNotice;
            PendingDisconnectNotice = null;
            return notice;
        }

        public static void ResetRun()
        {
            RunTotalKills = 0;
            RunTotalTime = 0f;
            FloorIndex = 0;
            RunTeamCoins = 0;
            RunKillsPerPlayer.Clear();
            ActiveSceneName = null;
            RunStartedWithMultiplePlayers = false;
            HostChoseContinueSolo = false;
            ChestNetworkSync.ClearOpenedChests();
            PlayerNetworkSync.ClearClaimedPickups();
        }

        public static void AddPlayerKill(ulong clientId)
        {
            if (clientId == ulong.MaxValue)
                return;

            if (!RunKillsPerPlayer.ContainsKey(clientId))
                RunKillsPerPlayer[clientId] = 0;
            RunKillsPerPlayer[clientId]++;
        }

        public int MaxPlayersPerRoom => Mathf.Max(1, maxPlayersPerRoom);

        public bool TryGetCurrentRoom(out string roomName, out string roomCode)
        {
            if (currentSession == null)
            {
                roomName = string.Empty;
                roomCode = string.Empty;
                return false;
            }

            roomName = currentSession.Name;
            roomCode = currentSession.Code;
            return true;
        }

        public int GetCurrentRoomPlayerCount()
        {
            int netCount = 0;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                netCount = NetworkManager.Singleton.IsServer
                    ? NetworkManager.Singleton.ConnectedClientsIds.Count
                    : TER.Player.Visibility.PlayerVisibilityController.ActivePlayers.Count;
            }

            int cloudCount = (currentSession != null && currentSession.Players != null)
                ? currentSession.Players.Count
                : 0;

            return Mathf.Max(1, Mathf.Max(netCount, cloudCount));
        }

        /// <summary>
        /// Returns active Unity Lobby & Relay room metadata needed to invite a friend directly into this room.
        /// </summary>
        public bool TryGetCurrentRoomInviteInfo(
            out string roomName,
            out string lobbyCode,
            out string sessionId,
            out string roomPassword,
            out int currentPlayers,
            out int maxPlayers)
        {
            roomName = string.Empty;
            lobbyCode = string.Empty;
            sessionId = string.Empty;
            roomPassword = string.Empty;
            currentPlayers = 0;
            maxPlayers = MaxPlayersPerRoom;

            if (currentSession == null ||
                isLeavingSession ||
                IsMatchInProgress ||
                NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsListening)
            {
                return false;
            }

            roomName = currentSession.Name ?? string.Empty;
            lobbyCode = currentSession.Code ?? string.Empty;
            sessionId = currentSession.Id ?? string.Empty;
            roomPassword = currentRoomPassword ?? string.Empty;
            currentPlayers = GetCurrentRoomPlayerCount();
            maxPlayers = currentSession.MaxPlayers > 0 ? currentSession.MaxPlayers : MaxPlayersPerRoom;
            return !string.IsNullOrWhiteSpace(lobbyCode) || !string.IsNullOrWhiteSpace(sessionId);
        }

        /// <summary>
        /// Checks whether the specified friend is already present in the current Multiplayer room.
        /// Works on both Host (by authoritative accountId) and Clients (by synced player names).
        /// </summary>
        public bool IsPlayerAlreadyInCurrentRoom(string userId, string username)
        {
            if (!string.IsNullOrWhiteSpace(userId))
            {
                if (TER.Auth.AuthManager.Instance != null &&
                    string.Equals(TER.Auth.AuthManager.Instance.UserId, userId.Trim(), StringComparison.Ordinal))
                {
                    return true;
                }

                foreach (var kv in connectedAccountIds)
                {
                    if (string.Equals(kv.Value, userId.Trim(), StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                return false;
            }

            string targetName = username.Trim();
            var activePlayers = TER.Player.Visibility.PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < activePlayers.Count; i++)
            {
                var p = activePlayers[i];
                if (p == null) continue;
                var sync = p.GetComponent<TER.Player.Networking.PlayerNetworkSync>();
                if (sync != null)
                {
                    string syncedName = sync.GetDisplayNameForSave();
                    if (!string.IsNullOrWhiteSpace(syncedName) &&
                        string.Equals(syncedName.Trim(), targetName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void TryHookNetworkLifecycle()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
            {
                // Keep early pre-registered callbacks alive while an async Join/Create is still connecting.
                if (hookedNetworkManager != null && (nm == null || (!nm.IsListening && !IsSessionBusy)))
                {
                    UnhookNetworkManagerCallbacks();
                }
                return;
            }

            HookNetworkManagerCallbacksNow(nm);
        }

        private void HookNetworkManagerCallbacksNow(NetworkManager nm)
        {
            if (nm == null || hookedNetworkManager == nm)
                return;

            UnhookNetworkManagerCallbacks();
            nm.OnClientConnectedCallback += HandleClientConnectedForConfig;
            nm.OnClientDisconnectCallback += HandleNetworkClientDisconnect;
            nm.OnClientStopped += HandleClientStopped;
            nm.OnServerStopped += HandleServerStopped;
            nm.OnTransportFailure += HandleTransportFailure;
            hookedNetworkManager = nm;
        }

        private void UnhookNetworkManagerCallbacks()
        {
            if (hookedNetworkManager != null)
            {
                hookedNetworkManager.OnClientConnectedCallback -= HandleClientConnectedForConfig;
                hookedNetworkManager.OnClientDisconnectCallback -= HandleNetworkClientDisconnect;
                hookedNetworkManager.OnClientStopped -= HandleClientStopped;
                hookedNetworkManager.OnServerStopped -= HandleServerStopped;
                hookedNetworkManager.OnTransportFailure -= HandleTransportFailure;
                hookedNetworkManager = null;
            }
        }

        private void TryHookSceneManager()
        {
            NetworkManager nm = NetworkManager.Singleton;
            NetworkSceneManager sceneMgr = (nm != null && nm.IsListening) ? nm.SceneManager : null;
            if (sceneMgr == null)
            {
                UnhookSceneManager();
                return;
            }

            if (hookedSceneManager == sceneMgr)
                return;

            UnhookSceneManager();
            sceneMgr.OnLoadEventCompleted += HandleNetworkSceneLoaded;
            hookedSceneManager = sceneMgr;
        }

        private void UnhookSceneManager()
        {
            if (hookedSceneManager != null)
            {
                hookedSceneManager.OnLoadEventCompleted -= HandleNetworkSceneLoaded;
                hookedSceneManager = null;
            }
        }

        private void TryHookRoomConfigMessaging()
        {
            NetworkManager nm = NetworkManager.Singleton;
            CustomMessagingManager msgMgr = (nm != null && nm.IsListening) ? nm.CustomMessagingManager : null;
            if (msgMgr == null)
            {
                UnhookCustomMessaging();
                return;
            }

            if (hookedMessagingManager == msgMgr)
                return;

            UnhookCustomMessaging();
            msgMgr.RegisterNamedMessageHandler(RoomConfigMsgName, HandleRoomConfigMessage);
            msgMgr.RegisterNamedMessageHandler(HostClosingMsgName, HandleHostClosingMessage);
            hookedMessagingManager = msgMgr;
        }

        private void UnhookCustomMessaging()
        {
            if (hookedMessagingManager != null)
            {
                hookedMessagingManager.UnregisterNamedMessageHandler(RoomConfigMsgName);
                hookedMessagingManager.UnregisterNamedMessageHandler(HostClosingMsgName);
                hookedMessagingManager = null;
            }
        }

        private void HookSessionEvents(ISession session)
        {
            UnhookSessionEvents();
            if (session == null)
                return;

            hookedSession = session;
            hookedSession.Deleted += HandleCloudSessionDeleted;
            hookedSession.RemovedFromSession += HandleRemovedFromCloudSession;
        }

        private void UnhookSessionEvents()
        {
            if (hookedSession == null)
                return;

            hookedSession.Deleted -= HandleCloudSessionDeleted;
            hookedSession.RemovedFromSession -= HandleRemovedFromCloudSession;
            hookedSession = null;
        }

        private void UnhookAllNetworkAndSessionEvents()
        {
            UnhookSessionEvents();
            UnhookCustomMessaging();
            UnhookSceneManager();
            UnhookNetworkManagerCallbacks();
        }

        private void ApplyTransportDisconnectTimeout()
        {
            if (NetworkManager.Singleton == null)
                return;

            UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.DisconnectTimeoutMS = Mathf.Max(3000, disconnectTimeoutMs);
            }
        }

        private void HandleClientConnectedForConfig(ulong clientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (clientId != NetworkManager.Singleton.LocalClientId)
                {
                    SendRoomConfigToClient(clientId);
                }

                LiveRoomReporter.NotifyHostPlayerJoined(clientId);
            }
        }

        private void BroadcastRoomConfig()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || NetworkManager.Singleton.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(12, Allocator.Temp);
            writer.WriteValueSafe((byte)SelectedDifficulty);
            writer.WriteValueSafe((byte)SelectedLevelCount);
            writer.WriteValueSafe((byte)SelectedSingleFloorIndex);
            NetworkManager.Singleton.CustomMessagingManager.SendNamedMessageToAll(RoomConfigMsgName, writer);
        }

        private void SendRoomConfigToClient(ulong clientId)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || NetworkManager.Singleton.CustomMessagingManager == null)
                return;

            using var writer = new FastBufferWriter(12, Allocator.Temp);
            writer.WriteValueSafe((byte)SelectedDifficulty);
            writer.WriteValueSafe((byte)SelectedLevelCount);
            writer.WriteValueSafe((byte)SelectedSingleFloorIndex);
            NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(RoomConfigMsgName, clientId, writer);
        }

        private void HandleRoomConfigMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;

            reader.ReadValueSafe(out byte diffByte);
            reader.ReadValueSafe(out byte countByte);
            reader.ReadValueSafe(out byte singleByte);

            SelectedDifficulty = (GameDifficulty)Mathf.Clamp(diffByte, 0, 2);
            SelectedLevelCount = Mathf.Clamp(countByte, 1, FloorRecipe.MaxRounds);
            SelectedSingleFloorIndex = Mathf.Clamp(singleByte, 0, FloorRecipe.MaxRounds - 1);
            OnRoomConfigSynced?.Invoke();
        }

        private void BroadcastHostClosing(string reason)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || NetworkManager.Singleton.CustomMessagingManager == null)
                return;

            try
            {
                FixedString128Bytes payload = new FixedString128Bytes(reason ?? string.Empty);
                using var writer = new FastBufferWriter(140, Allocator.Temp);
                writer.WriteValueSafe(payload);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessageToAll(
                    HostClosingMsgName,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Could not broadcast host closing message: {e.Message}");
            }
        }

        private void HandleHostClosingMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;

            reader.ReadValueSafe(out FixedString128Bytes payload);
            string reason = payload.ToString();
            receivedHostCloseReason = string.IsNullOrWhiteSpace(reason)
                ? "Chủ phòng đã đóng phòng."
                : reason;

            HandleUnexpectedDisconnect(receivedHostCloseReason);
        }

        public static string FormatDisconnectReason(string rawReason, string fallbackMessage)
        {
            if (string.IsNullOrWhiteSpace(rawReason))
                return fallbackMessage;

            string trimmed = rawReason.Trim();
            if (string.Equals(trimmed, ReasonRoomFull, StringComparison.OrdinalIgnoreCase) ||
                trimmed.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0 ||
                trimmed.IndexOf("đầy", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return RoomFullUserMessage;
            }

            if (string.Equals(trimmed, ReasonMatchInProgress, StringComparison.OrdinalIgnoreCase))
            {
                return "Trận đấu đã bắt đầu, phòng đã bị khóa!";
            }

            if (string.Equals(trimmed, ReasonDuplicateAccount, StringComparison.OrdinalIgnoreCase))
            {
                return "Tài khoản này đang có mặt trong phòng chơi!";
            }

            return trimmed;
        }

        private void HandleNetworkClientDisconnect(ulong clientId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer)
            {
                ReleasePlayerSlot(clientId);
                LiveRoomReporter.NotifyHostPlayerLeft(clientId);
                return;
            }

            if (isLeavingSession || localInitiatedLeave || nm == null)
                return;

            if (clientId != nm.LocalClientId)
                return;

            string rawReason = !string.IsNullOrWhiteSpace(receivedHostCloseReason)
                ? receivedHostCloseReason
                : nm.DisconnectReason;

            string userMessage = FormatDisconnectReason(
                rawReason,
                "Mất kết nối tới chủ phòng. Bạn đã được đưa về sảnh.");

            HandleUnexpectedDisconnect(userMessage);
        }

        private void HandleClientStopped(bool wasHost)
        {
            if (isLeavingSession || localInitiatedLeave || wasHost)
                return;

            string ngoReason = NetworkManager.Singleton != null ? NetworkManager.Singleton.DisconnectReason : null;
            if (!string.IsNullOrWhiteSpace(ngoReason))
                Debug.LogWarning($"[SessionManager] Client stopped with NGO DisconnectReason: {ngoReason}");

            string rawReason = !string.IsNullOrWhiteSpace(receivedHostCloseReason)
                ? receivedHostCloseReason
                : ngoReason;

            string userMessage = FormatDisconnectReason(
                rawReason,
                "Kết nối tới chủ phòng đã bị ngắt. Bạn đã được đưa về sảnh.");

            HandleUnexpectedDisconnect(userMessage);
        }

        private void HandleServerStopped(bool wasHost)
        {
            if (isLeavingSession || localInitiatedLeave)
                return;

            HandleUnexpectedDisconnect("Phiên máy chủ đã dừng đột ngột. Bạn đã được đưa về sảnh.");
        }

        private void HandleTransportFailure()
        {
            if (isLeavingSession || localInitiatedLeave)
                return;

            HandleUnexpectedDisconnect("Mất kết nối mạng tới máy chủ. Vui lòng kiểm tra lại đường truyền.");
        }

        private void HandleCloudSessionDeleted()
        {
            if (isLeavingSession || localInitiatedLeave)
                return;

            string reason = !string.IsNullOrWhiteSpace(receivedHostCloseReason)
                ? receivedHostCloseReason
                : "Chủ phòng đã đóng phòng.";

            HandleUnexpectedDisconnect(reason);
        }

        private void HandleRemovedFromCloudSession()
        {
            if (isLeavingSession || localInitiatedLeave)
                return;

            string reason = !string.IsNullOrWhiteSpace(receivedHostCloseReason)
                ? receivedHostCloseReason
                : "Bạn đã bị ngắt kết nối khỏi phòng.";

            HandleUnexpectedDisconnect(reason);
        }

        private void HandleUnexpectedDisconnect(string reason)
        {
            if (isLeavingSession)
                return;

            Debug.LogWarning($"[SessionManager] Unexpected disconnect: {reason}");
            _ = LeaveSessionAsync(reason, returnToMultiplayerScene: true);
        }

        private void HandleNetworkSceneLoaded(
            string sceneName,
            UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
            System.Collections.Generic.List<ulong> clientsCompleted,
            System.Collections.Generic.List<ulong> clientsTimedOut)
        {
            if (!IsMultiplayerLobbyScene(sceneName))
            {
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                {
                    LiveRoomReporter.NotifyHostRoomStateChanged(overrideSceneName: sceneName, forceInGame: true);
                }
                return;
            }

            IsMatchInProgress = false;
            isStartingMatch = false;
            currentMatchStartedAtUtc = null;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                ConfigureConnectionApprovalForHost();
                _ = SetSessionMatchStateAsync(inGame: false);
                LiveRoomReporter.NotifyHostRoomStateChanged(overrideSceneName: sceneName, forceInGame: false);
            }

            var list = TER.Player.Visibility.PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null)
                    list[i].SetLobbyState(true);
            }
        }

        private static byte[] BuildAccountConnectionPayload()
        {
            string accountId = TER.Auth.AuthManager.Instance != null
                ? TER.Auth.AuthManager.Instance.UserId
                : null;
            return string.IsNullOrWhiteSpace(accountId)
                ? Array.Empty<byte>()
                : Encoding.UTF8.GetBytes(accountId.Trim());
        }

        private void ConfigureConnectionApprovalForHost()
        {
            if (NetworkManager.Singleton == null)
                return;

            // Enforce ConnectionApproval at runtime even if unchecked on a scene's NetworkManager Inspector.
            if (NetworkManager.Singleton.NetworkConfig != null)
            {
                NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
                NetworkManager.Singleton.NetworkConfig.ConnectionData = BuildAccountConnectionPayload();
            }

            NetworkManager.Singleton.ConnectionApprovalCallback = ApprovalCheck;
        }

        private void ConfigureConnectionApprovalForClient()
        {
            if (NetworkManager.Singleton == null)
                return;

            // Keep Client's ConnectionApproval flag aligned with Host so NetworkConfig hash never mismatches.
            if (NetworkManager.Singleton.NetworkConfig != null)
            {
                NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
                NetworkManager.Singleton.NetworkConfig.ConnectionData = BuildAccountConnectionPayload();
            }

            NetworkManager.Singleton.ConnectionApprovalCallback = null;
            // Register disconnect callbacks BEFORE StartClient() so early approval rejections are never missed.
            HookNetworkManagerCallbacksNow(NetworkManager.Singleton);
        }

        private async Task<bool> SetSessionMatchStateAsync(bool inGame)
        {
            if (currentSession == null || !currentSession.IsHost)
                return false;

            const int maxAttempts = 2;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    IHostSession hostSession = currentSession.AsHost();
                    if (hostSession == null)
                        return false;

                    hostSession.IsLocked = inGame;
                    hostSession.IsPrivate = inGame;
                    hostSession.SetProperty(
                        RoomStatePropertyKey,
                        new SessionProperty(inGame ? RoomStateInGame : RoomStateLobby, VisibilityPropertyOptions.Public));
                    await hostSession.SavePropertiesAsync();
                    Debug.Log($"[SessionManager] Cloud room state updated => {(inGame ? "LOCKED/IN-GAME" : "OPEN/LOBBY")}");
                    return true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[SessionManager] Could not update session match state ({inGame}, attempt {attempt}): {e.Message}");
                    if (attempt < maxAttempts)
                        await Task.Delay(250);
                }
            }

            return false;
        }

        // --- 1. TẠO PHÒNG ---
        public async void CreateSessionAsync(string roomName, string password = "")
        {
            if (IsSessionBusy)
                return;

            IsSessionBusy = true;
            try
            {
                IsMatchInProgress = false;
                isStartingMatch = false;
                receivedHostCloseReason = null;
                allocatedLobbySlots.Clear();
                lobbySlotAllocatedAt.Clear();
                connectedAccountIds.Clear();
                ApplyTransportDisconnectTimeout();

                // BẮT BUỘC: Bật ConnectionApproval và gắn ApprovalCheck TRƯỚC KHI tạo phòng vì SDK sẽ tự động StartHost()
                ConfigureConnectionApprovalForHost();

                SessionOptions options = new SessionOptions()
                {
                    MaxPlayers = maxPlayersPerRoom,
                    Name = roomName,
                    IsPrivate = false,
                    IsLocked = false,
                    SessionProperties = new Dictionary<string, SessionProperty>
                    {
                        { RoomStatePropertyKey, new SessionProperty(RoomStateLobby, VisibilityPropertyOptions.Public) }
                    }
                };

                // Bật Relay cho Host
                options.WithRelayNetwork();

                if (!string.IsNullOrEmpty(password))
                {
                    options.Password = password;
                }

                // Hàm này sẽ tự động khởi tạo Relay và gọi NetworkManager.Singleton.StartHost()
                currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                currentRoomPassword = password ?? string.Empty;
                currentRoomCreatedAtUtc = DateTime.UtcNow;
                currentMatchStartedAtUtc = null;
                currentRoomLoadedFromSave = TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad;
                HookSessionEvents(currentSession);
                Debug.Log($"[SessionManager] Tạo phòng thành công! Tên: {currentSession.Name}, Mã Code: {currentSession.Code}");

                // KHÔNG GỌI THỦ CÔNG StartNetcode(true) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance?.JoinPositionalChannel(BuildVoiceChannelName(currentSession));
                LiveRoomReporter.NotifyHostRoomCreated();
            }
            catch (SessionException e)
            {
                if (NetworkManager.Singleton != null)
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                Debug.LogError($"[SessionManager] Lỗi tạo phòng: {e.Message}");
                OnError?.Invoke(e.Message);
            }
            catch (Exception e)
            {
                if (NetworkManager.Singleton != null)
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                Debug.LogError($"[SessionManager] Lỗi tạo phòng: {e.Message}");
                OnError?.Invoke("Không thể tạo phòng. Vui lòng thử lại!");
            }
            finally
            {
                IsSessionBusy = false;
            }
        }

        // --- 3. JOIN BẰNG CODE ---
        public async void JoinSessionByCodeAsync(string joinCode, string password = "")
        {
            if (IsSessionBusy)
                return;

            IsSessionBusy = true;
            try
            {
                IsMatchInProgress = false;
                receivedHostCloseReason = null;
                ApplyTransportDisconnectTimeout();
                ConfigureConnectionApprovalForClient();

                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                // Hàm này sẽ tự động tải Relay IP và gọi NetworkManager.Singleton.StartClient()
                currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode, joinOptions);
                currentRoomPassword = password ?? string.Empty;
                HookSessionEvents(currentSession);

                if (isLeavingSession)
                    return;

                if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
                {
                    string rejectMsg = FormatDisconnectReason(
                        NetworkManager.Singleton.DisconnectReason,
                        "Không thể kết nối vào phòng. Vui lòng thử lại!");
                    HandleUnexpectedDisconnect(rejectMsg);
                    return;
                }

                // KHÔNG GỌI THỦ CÔNG StartNetcode(false) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance?.JoinPositionalChannel(BuildVoiceChannelName(currentSession));
            }
            catch (SessionException e)
            {
                HandleJoinException(e, joinCode, true, password);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SessionManager] Lỗi vào phòng bằng mã: {e.Message}");
                OnError?.Invoke("Không thể kết nối vào phòng. Vui lòng thử lại!");
            }
            finally
            {
                IsSessionBusy = false;
            }
        }

        // --- 4. JOIN BẰNG ID (DANH SÁCH) ---
        public async void JoinSessionByIdAsync(string sessionId, string password = "")
        {
            if (IsSessionBusy)
                return;

            IsSessionBusy = true;
            try
            {
                IsMatchInProgress = false;
                receivedHostCloseReason = null;
                ApplyTransportDisconnectTimeout();
                ConfigureConnectionApprovalForClient();

                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                currentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);
                currentRoomPassword = password ?? string.Empty;
                HookSessionEvents(currentSession);

                if (isLeavingSession)
                    return;

                if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
                {
                    string rejectMsg = FormatDisconnectReason(
                        NetworkManager.Singleton.DisconnectReason,
                        "Không thể kết nối vào phòng. Vui lòng thử lại!");
                    HandleUnexpectedDisconnect(rejectMsg);
                    return;
                }

                // KHÔNG GỌI THỦ CÔNG StartNetcode(false) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance?.JoinPositionalChannel(BuildVoiceChannelName(currentSession));
            }
            catch (SessionException e)
            {
                HandleJoinException(e, sessionId, false, password);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SessionManager] Lỗi vào phòng: {e.Message}");
                OnError?.Invoke("Không thể kết nối vào phòng. Vui lòng thử lại!");
            }
            finally
            {
                IsSessionBusy = false;
            }
        }

        // --- 2. TÌM PHÒNG ---
        public async void RefreshSessionListAsync()
        {
            try
            {
                QuerySessionsOptions queryOptions = new QuerySessionsOptions
                {
                    Count = 25
                };
                QuerySessionsResults response = await MultiplayerService.Instance.QuerySessionsAsync(queryOptions);
                List<ISessionInfo> sessionList = new List<ISessionInfo>();
                if (response?.Sessions != null)
                {
                    for (int i = 0; i < response.Sessions.Count; i++)
                    {
                        ISessionInfo session = response.Sessions[i];
                        if (IsSessionJoinableInLobbyList(session))
                            sessionList.Add(session);
                    }
                }
                OnSessionListUpdated?.Invoke(sessionList);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Lỗi tải danh sách: {e.Message}");
            }
        }

        /// <summary>
        /// Returns true only when a cloud session is open in the lobby (unlocked, has free slots, and not In-Game).
        /// </summary>
        public static bool IsSessionJoinableInLobbyList(ISessionInfo session)
        {
            if (session == null)
                return false;

            if (session.IsLocked || session.AvailableSlots <= 0)
                return false;

            if (session.Properties != null &&
                session.Properties.TryGetValue(RoomStatePropertyKey, out SessionProperty stateProp) &&
                stateProp != null &&
                string.Equals(stateProp.Value, RoomStateInGame, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        // --- 5. RỜI PHÒNG (LEAVE SESSION) ---
        public void LeaveSessionAsync()
        {
            _ = LeaveSessionAsync(null, returnToMultiplayerScene: false);
        }

        /// <summary>
        /// Cleanly exits the active multiplayer session, deletes the cloud session if host,
        /// resets local state/locks, and optionally returns to the Multiplayer lobby with a notice.
        /// </summary>
        public async Task LeaveSessionAsync(string disconnectNotice, bool returnToMultiplayerScene)
        {
            if (isLeavingSession)
                return;

            isLeavingSession = true;
            IsSessionBusy = true;
            localInitiatedLeave = string.IsNullOrEmpty(disconnectNotice);

            try
            {
                bool wasHost = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
                    || (currentSession != null && currentSession.IsHost);
                string closingRoomId = GetCurrentSessionRoomId();

                string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                bool wasInMatch = IsMatchInProgress || !IsMultiplayerLobbyScene(activeScene);

                if (wasHost)
                {
                    LiveRoomReporter.NotifyHostRoomClosed(closingRoomId, isApplicationQuit: false);
                }

                if (wasHost && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    string hostCloseMsg = wasInMatch
                        ? "Chủ phòng đã thoát khỏi trận đấu. Phòng đã được đóng."
                        : "Chủ phòng đã đóng phòng.";
                    BroadcastHostClosing(hostCloseMsg);

                    // Give the transport a brief window to flush the closing notice before tearing down Relay.
                    await Task.Delay(120);
                }

                UnhookAllNetworkAndSessionEvents();

                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                    if (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer)
                    {
                        NetworkManager.Singleton.Shutdown();
                        Debug.Log(wasHost
                            ? "[SessionManager] Host đã ngắt kết nối và đóng phòng."
                            : "[SessionManager] Client đã ngắt kết nối.");
                    }
                }

                ISession sessionToClose = currentSession;
                currentSession = null;
                if (sessionToClose != null)
                {
                    await CloseCloudSessionAsync(sessionToClose, wasHost);
                }

                TER.Voice.VivoxManager.Instance?.LeaveCurrentChannel();
                CleanupLocalStateAfterDisconnect();

                string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (returnToMultiplayerScene && !IsMultiplayerLobbyScene(currentScene))
                {
                    if (!string.IsNullOrWhiteSpace(disconnectNotice))
                        PendingDisconnectNotice = disconnectNotice;

                    if (GameSceneManager.Instance != null)
                        GameSceneManager.Instance.ForceLoadScene(MultiplayerSceneName);
                    else
                        UnityEngine.SceneManagement.SceneManager.LoadScene(MultiplayerSceneName);
                }
                else
                {
                    OnDisconnectedFromSession?.Invoke(disconnectNotice);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Lỗi khi rời phòng: {e.Message}");
            }
            finally
            {
                isLeavingSession = false;
                localInitiatedLeave = false;
                IsSessionBusy = false;
            }
        }

        /// <summary>
        /// Best-effort synchronous teardown invoked when the application is quitting (Alt+F4 / Quit Game).
        /// </summary>
        public void LeaveSessionForApplicationQuit()
        {
            if (isLeavingSession)
                return;

            isLeavingSession = true;
            localInitiatedLeave = true;

            try
            {
                bool wasHost = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
                    || (currentSession != null && currentSession.IsHost);
                string closingRoomId = GetCurrentSessionRoomId();

                if (wasHost)
                {
                    LiveRoomReporter.NotifyHostRoomClosed(closingRoomId, isApplicationQuit: true);
                }

                if (wasHost && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    BroadcastHostClosing("Chủ phòng đã thoát game. Phòng đã được đóng.");
                }

                UnhookAllNetworkAndSessionEvents();

                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                    if (NetworkManager.Singleton.IsListening)
                        NetworkManager.Singleton.Shutdown();
                }

                ISession sessionToClose = currentSession;
                currentSession = null;
                if (sessionToClose != null)
                {
                    // Best-effort brief wait so Host room deletion flushes before OS terminates the process.
                    Task cleanupTask = CloseCloudSessionAsync(sessionToClose, wasHost);
                    cleanupTask.Wait(400);
                }

                TER.Voice.VivoxManager.Instance?.LeaveCurrentChannel();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Lỗi khi dọn dẹp lúc thoát game: {e.Message}");
            }
            finally
            {
                isLeavingSession = false;
                localInitiatedLeave = false;
            }
        }

        private static async Task CloseCloudSessionAsync(ISession sessionToClose, bool wasHost)
        {
            try
            {
                if (wasHost && sessionToClose.IsHost)
                {
                    await sessionToClose.AsHost().DeleteAsync();
                    Debug.Log("[SessionManager] Host đã xóa Session trên Cloud thành công.");
                }
                else
                {
                    await sessionToClose.LeaveAsync();
                    Debug.Log("[SessionManager] Đã rời Session trên Cloud thành công.");
                }
            }
            catch (Exception e)
            {
                if (wasHost)
                {
                    try
                    {
                        await sessionToClose.LeaveAsync();
                    }
                    catch
                    {
                        // Ignore secondary cleanup error if the session was already removed on Cloud.
                    }
                }
                Debug.LogWarning($"[SessionManager] Cloud session cleanup notice: {e.Message}");
            }
        }

        private void CleanupLocalStateAfterDisconnect()
        {
            currentRoomPassword = string.Empty;
            currentRoomLoadedFromSave = false;
            currentRoomCreatedAtUtc = null;
            currentMatchStartedAtUtc = null;
            IsMatchInProgress = false;
            isStartingMatch = false;
            receivedHostCloseReason = null;
            allocatedLobbySlots.Clear();
            lobbySlotAllocatedAt.Clear();
            connectedAccountIds.Clear();
            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            ResetRun();
            Time.timeScale = 1f;
            PlayerInteractionLock.ForceInterruptAll();
            PlayerCameraController.LookLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            RunRestart.Finish();
        }

        // --- BỘ LỖI ---
        private void HandleJoinException(SessionException e, string target, bool isCode, string attemptedPassword)
        {
            string msg = (e != null && !string.IsNullOrEmpty(e.Message))
                ? e.Message.ToLowerInvariant()
                : string.Empty;

            if (msg.Contains("password") || msg.Contains("unauthorized") || msg.Contains("invalid_password"))
            {
                if (!string.IsNullOrEmpty(attemptedPassword))
                {
                    OnError?.Invoke("Sai mật khẩu, vui lòng nhập lại!");
                }
                OnRequirePassword?.Invoke(target, isCode);
            }
            else if (msg.Contains("full") ||
                     msg.Contains("no available slot") ||
                     msg.Contains("capacity") ||
                     msg.Contains("max players") ||
                     msg.Contains("maxplayers"))
            {
                // Surface a clear Room Full popup for both Room List and Join Code attempts.
                OnDisconnectedFromSession?.Invoke(RoomFullUserMessage);
            }
            else if (msg.Contains("locked"))
            {
                OnDisconnectedFromSession?.Invoke("Phòng đang trong trận đấu, không thể tham gia!");
            }
            else
            {
                OnError?.Invoke(isCode ? "Sai mã phòng hoặc phòng không tồn tại!" : "Phòng đã đầy hoặc không tồn tại!");
            }
        }

        // --- HỆ THỐNG NETCODE & SPAWN (ĐÃ TỐI ƯU SIÊU GỌN) ---
        private void StartNetcode(bool isHost)
        {
            if (NetworkManager.Singleton == null) return;

            // Vẫn giữ ApprovalCheck để Server xác nhận luật đẻ và khóa phòng
            ConfigureConnectionApprovalForHost();

            // Đã xóa toàn bộ vòng lặp OnClientConnected lag lòi cũ ở đây!

            if (isHost) NetworkManager.Singleton.StartHost();
            else NetworkManager.Singleton.StartClient();
        }

        /// <summary>
        /// Evaluates server-side connection approval rules (match state, room capacity, duplicate account)
        /// and outputs a standardized disconnect reason when rejected.
        /// </summary>
        public bool EvaluateConnectionApproval(
            ulong clientNetworkId,
            string incomingAccountId,
            bool isLocalHostApproval,
            string activeSceneName,
            int connectedClientCount,
            out string rejectReason)
        {
            rejectReason = string.Empty;

            if (isLocalHostApproval)
                return true;

            bool isInLobbyScene = IsMultiplayerLobbyScene(activeSceneName);
            if (IsMatchInProgress || isStartingMatch || isLeavingSession || !isInLobbyScene)
            {
                rejectReason = ReasonMatchInProgress;
                return false;
            }

            // Count both ConnectedClients and currently allocated lobby slots to guard same-frame 4th/5th joins.
            int currentPlayerCount = Mathf.Max(connectedClientCount, allocatedLobbySlots.Count);
            if (currentPlayerCount >= maxPlayersPerRoom)
            {
                rejectReason = ReasonRoomFull;
                return false;
            }

            if (!string.IsNullOrEmpty(incomingAccountId))
            {
                foreach (var kv in connectedAccountIds)
                {
                    if (kv.Key != clientNetworkId &&
                        string.Equals(kv.Value, incomingAccountId, StringComparison.OrdinalIgnoreCase))
                    {
                        rejectReason = ReasonDuplicateAccount;
                        return false;
                    }
                }
            }

            return true;
        }

        private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            bool isLocalHostApproval = NetworkManager.Singleton != null
                && request.ClientNetworkId == NetworkManager.Singleton.LocalClientId;

            string incomingAccountId = (request.Payload != null && request.Payload.Length > 0)
                ? Encoding.UTF8.GetString(request.Payload).Trim()
                : string.Empty;

            if (isLocalHostApproval && string.IsNullOrEmpty(incomingAccountId) && TER.Auth.AuthManager.Instance != null)
            {
                incomingAccountId = (TER.Auth.AuthManager.Instance.UserId ?? string.Empty).Trim();
            }

            PruneDisconnectedSlots(excludeClientId: request.ClientNetworkId);

            string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            int connectedCount = NetworkManager.Singleton != null
                ? NetworkManager.Singleton.ConnectedClients.Count
                : 0;

            if (!EvaluateConnectionApproval(
                request.ClientNetworkId,
                incomingAccountId,
                isLocalHostApproval,
                activeScene,
                connectedCount,
                out string rejectReason))
            {
                response.Approved = false;
                response.CreatePlayerObject = false;
                response.Reason = rejectReason;
                Debug.LogWarning($"[SessionManager] Rejected Client {request.ClientNetworkId}: {rejectReason} (Scene={activeScene}, Players={Mathf.Max(connectedCount, allocatedLobbySlots.Count)}/{maxPlayersPerRoom}).");
                return;
            }

            if (!string.IsNullOrEmpty(incomingAccountId))
            {
                connectedAccountIds[request.ClientNetworkId] = incomingAccountId;
            }

            response.Approved = true;
            response.CreatePlayerObject = true;

            // Server allocates the lowest free slot (0..maxPlayersPerRoom-1) so rejoining clients never overlap existing players.
            int slotIndex = GetOrAllocatePlayerSlot(request.ClientNetworkId);
            ResolveLobbySlotPose(slotIndex, out Vector3 spawnPos, out Quaternion spawnRot);
            response.Position = spawnPos;
            response.Rotation = spawnRot;
        }

        /// <summary>
        /// Server-side slot allocator: returns the client's existing slot or assigns the lowest unoccupied slot (0..maxPlayersPerRoom-1).
        /// Automatically prunes stale entries from disconnected clients.
        /// </summary>
        public int GetOrAllocatePlayerSlot(ulong clientId)
        {
            PruneDisconnectedSlots(excludeClientId: clientId);

            if (allocatedLobbySlots.TryGetValue(clientId, out int existingSlot))
            {
                lobbySlotAllocatedAt[clientId] = Time.unscaledTime;
                return existingSlot;
            }

            int capacity = Mathf.Max(1, maxPlayersPerRoom);
            for (int slot = 0; slot < capacity; slot++)
            {
                if (!allocatedLobbySlots.ContainsValue(slot))
                {
                    allocatedLobbySlots[clientId] = slot;
                    lobbySlotAllocatedAt[clientId] = Time.unscaledTime;
                    return slot;
                }
            }

            int fallback = (int)(clientId % (ulong)capacity);
            allocatedLobbySlots[clientId] = fallback;
            lobbySlotAllocatedAt[clientId] = Time.unscaledTime;
            return fallback;
        }

        /// <summary>
        /// Frees the lobby/spawn slot held by a disconnecting client so the next joining player can reuse it.
        /// </summary>
        public void ReleasePlayerSlot(ulong clientId)
        {
            allocatedLobbySlots.Remove(clientId);
            lobbySlotAllocatedAt.Remove(clientId);
            connectedAccountIds.Remove(clientId);
        }

        private void PruneDisconnectedSlots(ulong excludeClientId)
        {
            if (NetworkManager.Singleton == null || allocatedLobbySlots.Count == 0)
                return;

            float now = Time.unscaledTime;
            List<ulong> stale = null;
            foreach (var kv in allocatedLobbySlots)
            {
                if (kv.Key == excludeClientId)
                    continue;

                if (NetworkManager.Singleton.ConnectedClients.ContainsKey(kv.Key))
                    continue;

                // Protect recently approved clients still completing their Netcode handshake from premature pruning.
                if (lobbySlotAllocatedAt.TryGetValue(kv.Key, out float reservedAt) && (now - reservedAt) < 15f)
                    continue;

                stale ??= new List<ulong>();
                stale.Add(kv.Key);
            }

            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    allocatedLobbySlots.Remove(stale[i]);
                    lobbySlotAllocatedAt.Remove(stale[i]);
                    connectedAccountIds.Remove(stale[i]);
                }
            }
        }

        /// <summary>
        /// Resolves world position and rotation for a lobby slot index (0..maxPlayers-1).
        /// Uses Inspector lobbySpawnPoints when assigned, otherwise spaces players symmetrically along X.
        /// </summary>
        public static void ResolveLobbySlotPose(int slotIndex, out Vector3 position, out Quaternion rotation)
        {
            SessionManager inst = Instance;
            int maxPlayers = inst != null ? Mathf.Max(1, inst.maxPlayersPerRoom) : 4;
            int safeSlot = Mathf.Clamp(slotIndex, 0, maxPlayers - 1);

            if (inst != null &&
                inst.lobbySpawnPoints != null &&
                safeSlot < inst.lobbySpawnPoints.Length &&
                inst.lobbySpawnPoints[safeSlot] != null)
            {
                Transform point = inst.lobbySpawnPoints[safeSlot];
                position = point.position;
                rotation = point.rotation;
                return;
            }

            float spacing = inst != null && inst.lobbySlotSpacing > 0.1f ? inst.lobbySlotSpacing : 2f;
            float xPos = (safeSlot * spacing) - ((maxPlayers - 1) * spacing / 2f);
            position = new Vector3(xPos, 0f, 0f);
            rotation = Quaternion.Euler(0f, 180f, 0f);
        }

        // --- HÀM BẮT ĐẦU GAME (CHỈ HOST ĐƯỢC CHẠY) ---
        public async void StartMultiplayerGame()
        {
            if (isStartingMatch || isLeavingSession)
                return;

            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            {
                Debug.LogWarning("[SessionManager] Chỉ Host mới có quyền bấm bắt đầu game!");
                return;
            }
            
            int connectedCount = NetworkManager.Singleton.ConnectedClientsIds.Count;
            bool bypassMinCheck = Application.isEditor && allowSoloTestInEditor;
            if (!bypassMinCheck && connectedCount < minPlayersToStart)
            {
                string msg = $"Cần tối thiểu {minPlayersToStart} người chơi để bắt đầu! (Hiện có: {connectedCount})";
                Debug.LogWarning($"[SessionManager] {msg}");
                OnError?.Invoke(msg);
                return;
            }

            // Lock server-side approval immediately so late joiners cannot sneak in while Cloud updates.
            isStartingMatch = true;
            IsMatchInProgress = true;
            GameSceneManager.ShowLoadingOverlay("Đang khởi tạo trận đấu...");

            try
            {
                await SetSessionMatchStateAsync(inGame: true);

                // Abort scene transition if Host left or lost server state while awaiting Cloud lock.
                if (isLeavingSession || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                {
                    IsMatchInProgress = false;
                    GameSceneManager.HideLoadingOverlay();
                    return;
                }

                ResetRun();
                RunStartedWithMultiplePlayers = connectedCount > 1;
                HostChoseContinueSolo = false;
                TryHookSceneManager();

                string openingScene;
                if (TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad)
                {
                    TER.SaveSystem.MultiplayerSaveData saved = TER.SaveSystem.MultiplayerLocalSaveSystem.PendingSaveData;
                    SelectedDifficulty = Enum.IsDefined(typeof(GameDifficulty), saved.Difficulty)
                        ? (GameDifficulty)saved.Difficulty
                        : GameDifficulty.Easy;
                    SelectedLevelCount = Mathf.Clamp(saved.RoundCount, 1, FloorRecipe.MaxRounds);
                    SelectedSingleFloorIndex = saved.SingleFloorIndex;
                    FloorIndex = Mathf.Clamp(saved.FloorIndex, 0, RoundCount - 1);
                    TargetSeed = saved.MapSeed > 0 ? saved.MapSeed : UnityEngine.Random.Range(10000, 99999);
                    RunTotalKills = Mathf.Max(0, saved.RunTotalKills);
                    RunTotalTime = Mathf.Max(0f, saved.RunTotalTime);
                    RunTeamCoins = Mathf.Max(0, saved.RunTeamCoins);

                    BroadcastRoomConfig();

                    if (!string.IsNullOrWhiteSpace(saved.SceneName) && Application.CanStreamedLevelBeLoaded(saved.SceneName))
                    {
                        openingScene = saved.SceneName;
                        ActiveSceneName = openingScene;
                    }
                    else
                    {
                        openingScene = RollSceneForRound();
                    }

                    Debug.Log($"[Host] Loading saved room '{saved.RoomName}' -> scene '{openingScene}', seed={TargetSeed}, floor={FloorIndex + 1}/{RoundCount}.");
                }
                else
                {
                    // 1. Host tung xúc xắc chốt Seed. Seed giữ nguyên cho các tầng sau.
                    TargetSeed = UnityEngine.Random.Range(10000, 99999);
                    openingScene = RollSceneForRound();
                }

                FloorRecipe opening = CurrentRecipe();
                Debug.Log($"[Host] Bắt đầu {openingScene} | procedural {IsProceduralScene(openingScene)} | {RoundCount} vòng | Seed gốc: {TargetSeed} | Vòng 1 chunk {opening.ChunkSize}, loop {opening.LoopChance:0.00}, {opening.KillQuota} kill.");

                // 2. Chuyển liền mạch màn hình Loading sang chế độ đợi Netcode + MapSyncManager rồi kéo cả phòng sang tầng đầu.
                currentMatchStartedAtUtc = DateTime.UtcNow;
                if (TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad)
                {
                    currentRoomLoadedFromSave = true;
                }
                LiveRoomReporter.NotifyHostRoomStateChanged(overrideSceneName: openingScene, forceInGame: true);

                GameSceneManager.BeginNetworkSceneTransition(openingScene, "Đang tải màn chơi...");
                NetworkManager.Singleton.SceneManager.LoadScene(openingScene, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SessionManager] Lỗi khi bắt đầu trận đấu: {ex.Message}");
                IsMatchInProgress = false;
                GameSceneManager.HideLoadingOverlay();
                OnError?.Invoke("Không thể bắt đầu trận đấu. Vui lòng thử lại!");
            }
            finally
            {
                isStartingMatch = false;
            }
        }

        // --- [BƯỚC 1 - HÀM LẤY THÔNG SỐ THEO BẢNG 5.4 GDD] ---
        public static int GetTargetEnemyCount()
        {
            return FloorRecipe.Resolve(SelectedDifficulty, 0, RoundCount, 0).KillQuota;
        }

        public static float GetDifficultyStatMultiplier()
        {
            float multiplier = ActiveRules.Row(SelectedDifficulty).healthMultiplier;
            return multiplier > 0f ? multiplier : 1f;
        }

        public static float GetFloorTimeLimitSeconds()
        {
            return Mathf.Max(1f, ActiveRules.floorTimeLimitSeconds);
        }

        // Gắn vào Dropdown hoặc 3 nút Easy(0) / Medium(1) / Hard(2) ở UI Tạo phòng
        public void SetDifficultyFromUI(int difficultyIndex)
        {
            SelectedDifficulty = (GameDifficulty)Mathf.Clamp(difficultyIndex, 0, 2);
            BroadcastRoomConfig();
            FloorRecipe preview = FloorRecipe.Resolve(SelectedDifficulty, 0, RoundCount, 0);
            Debug.Log($"[SessionManager] Độ khó {SelectedDifficulty} | Vòng 1: chunk {preview.ChunkSize}, loop {preview.LoopChance:0.00}, {preview.KillQuota} kill | Hệ số máu x{GetDifficultyStatMultiplier()}");
        }

        public void SetLevelCountFromUI(int count)
        {
            SelectedLevelCount = Mathf.Clamp(count, 1, FloorRecipe.MaxRounds);
            BroadcastRoomConfig();
            Debug.Log($"[SessionManager] Số vòng đến màn cuối: {RoundCount}");
        }

        public void SetSingleFloorFromUI(int floorIdx)
        {
            SelectedSingleFloorIndex = Mathf.Clamp(floorIdx, 0, MapScenes.Length - 1);
            BroadcastRoomConfig();
        }
    }
}
