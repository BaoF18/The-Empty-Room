using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Services.Multiplayer;
using UnityEngine;
using Unity.Netcode;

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
        public static int TargetSeed = 0;
        public static int RunTotalKills;
        public static float RunTotalTime;
        public static int FloorIndex;
        public static int RunTeamCoins;
        public static readonly Dictionary<ulong, int> RunKillsPerPlayer = new Dictionary<ulong, int>();

        // --- [BƯỚC 1 - CẤU HÌNH ĐỘ KHÓ & SỐ MÀN THEO GDD] ---
        public static GameDifficulty SelectedDifficulty = GameDifficulty.Easy;
        public static int SelectedLevelCount = 2;
        public static int SelectedSingleFloorIndex = 0;

        public static event Action OnRoomConfigSynced;

        [Header("GDD Room Rules")]
        [SerializeField] private int minPlayersToStart = 2;
        [Tooltip("Bật true để bạn có thể tự bấm Start 1 mình khi test trong Editor")]
        [SerializeField] private bool allowSoloTestInEditor = true;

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

        bool sceneHooked;
        bool messagingHooked;
        private const string RoomConfigMsgName = "TER_RoomConfig";

        private void Update()
        {
            TryHookSceneManager();
            TryHookRoomConfigMessaging();
        }

        private void OnDestroy()
        {
            if (sceneHooked && NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= HandleNetworkSceneLoaded;
                sceneHooked = false;
            }

            if (messagingHooked && NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnectedForConfig;
                NetworkManager.Singleton.CustomMessagingManager?.UnregisterNamedMessageHandler(RoomConfigMsgName);
                messagingHooked = false;
            }
        }

        public static void ResetRun()
        {
            RunTotalKills = 0;
            RunTotalTime = 0f;
            FloorIndex = 0;
            RunTeamCoins = 0;
            RunKillsPerPlayer.Clear();
            ActiveSceneName = null;
        }

        public static void AddPlayerKill(ulong clientId)
        {
            if (clientId == ulong.MaxValue)
                return;

            if (!RunKillsPerPlayer.ContainsKey(clientId))
                RunKillsPerPlayer[clientId] = 0;
            RunKillsPerPlayer[clientId]++;
        }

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

        private void TryHookSceneManager()
        {
            if (sceneHooked || NetworkManager.Singleton == null || NetworkManager.Singleton.SceneManager == null)
                return;

            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += HandleNetworkSceneLoaded;
            sceneHooked = true;
        }

        private void TryHookRoomConfigMessaging()
        {
            if (messagingHooked || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || NetworkManager.Singleton.CustomMessagingManager == null)
                return;

            NetworkManager.Singleton.CustomMessagingManager.RegisterNamedMessageHandler(RoomConfigMsgName, HandleRoomConfigMessage);
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnectedForConfig;
            messagingHooked = true;
        }

        private void HandleClientConnectedForConfig(ulong clientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && clientId != NetworkManager.Singleton.LocalClientId)
            {
                SendRoomConfigToClient(clientId);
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

        private void HandleNetworkSceneLoaded(
            string sceneName,
            UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
            System.Collections.Generic.List<ulong> clientsCompleted,
            System.Collections.Generic.List<ulong> clientsTimedOut)
        {
            if (sceneName != "Multiplayer" && sceneName != "Multiplayer 1")
                return;

            var list = TER.Player.Visibility.PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null)
                    list[i].SetLobbyState(true);
            }
        }

        // --- 1. TẠO PHÒNG ---
        public async void CreateSessionAsync(string roomName, string password = "")
        {
            try
            {
                // BẮT BUỘC: Gắn luật Approval TRƯỚC KHI tạo phòng vì SDK sẽ tự động StartHost()
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = ApprovalCheck;
                }

                SessionOptions options = new SessionOptions()
                {
                    MaxPlayers = maxPlayersPerRoom,
                    Name = roomName,
                    IsPrivate = false,
                    IsLocked = false
                };

                // Bật Relay cho Host
                options.WithRelayNetwork();

                if (!string.IsNullOrEmpty(password))
                {
                    options.Password = password;
                }

                // Hàm này sẽ tự động khởi tạo Relay và gọi NetworkManager.Singleton.StartHost()
                currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                Debug.Log($"[SessionManager] Tạo phòng thành công! Tên: {currentSession.Name}, Mã Code: {currentSession.Code}");

                // KHÔNG GỌI THỦ CÔNG StartNetcode(true) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                Debug.LogError($"[SessionManager] Lỗi tạo phòng: {e.Message}");
                OnError?.Invoke(e.Message);
            }
        }

        // --- 3. JOIN BẰNG CODE ---
        public async void JoinSessionByCodeAsync(string joinCode, string password = "")
        {
            try
            {
                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                // Hàm này sẽ tự động tải Relay IP và gọi NetworkManager.Singleton.StartClient()
                currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode, joinOptions);

                // KHÔNG GỌI THỦ CÔNG StartNetcode(false) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                HandleJoinException(e, joinCode, true, password);
            }
        }

        // --- 4. JOIN BẰNG ID (DANH SÁCH) ---
        public async void JoinSessionByIdAsync(string sessionId, string password = "")
        {
            try
            {
                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                currentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);

                // KHÔNG GỌI THỦ CÔNG StartNetcode(false) NỮA
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                HandleJoinException(e, sessionId, false, password);
            }
        }

        // Ông có thể XÓA HẲN hàm StartNetcode(bool isHost) cũ đi vì không cần dùng nữa.
        /*
        // --- 1. TẠO PHÒNG ---
        public async void CreateSessionAsync(string roomName, string password = "")
        {
            try
            {
                SessionOptions options = new SessionOptions()
                {
                    MaxPlayers = maxPlayersPerRoom,
                    Name = roomName,
                    IsPrivate = false,
                    IsLocked = false
                };

                options.WithRelayNetwork();

                if (!string.IsNullOrEmpty(password))
                {
                    options.Password = password;
                }

                currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                Debug.Log($"[SessionManager] Tạo phòng thành công! Tên: {currentSession.Name}, Mã Code: {currentSession.Code}");

                StartNetcode(true);
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                Debug.LogError($"[SessionManager] Lỗi tạo phòng: {e.Message}");
                OnError?.Invoke(e.Message);
            }
        }*/

        // --- 2. TÌM PHÒNG ---
        public async void RefreshSessionListAsync()
        {
            try
            {
                QuerySessionsOptions queryOptions = new QuerySessionsOptions();
                QuerySessionsResults response = await MultiplayerService.Instance.QuerySessionsAsync(queryOptions);
                List<ISessionInfo> sessionList = new List<ISessionInfo>(response.Sessions);
                OnSessionListUpdated?.Invoke(sessionList);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Lỗi tải danh sách: {e.Message}");
            }
        }
        /*
        // --- 3. JOIN BẰNG CODE ---
        public async void JoinSessionByCodeAsync(string joinCode, string password = "")
        {
            try
            {
                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                joinOptions.WithRelayNetwork();

                currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode, joinOptions);
                StartNetcode(false);
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                HandleJoinException(e, joinCode, true, password);
            }
        }

        // --- 4. JOIN BẰNG ID (DANH SÁCH) ---
        public async void JoinSessionByIdAsync(string sessionId, string password = "")
        {
            try
            {
                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

                joinOptions.WithRelayNetwork();

                currentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);
                StartNetcode(false);
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                HandleJoinException(e, sessionId, false, password);
            }
        }*/

        // --- 5. RỜI PHÒNG (LEAVE SESSION) ---
        public async void LeaveSessionAsync()
        {
            try
            {
                if (NetworkManager.Singleton != null)
                {
                    if (NetworkManager.Singleton.IsHost)
                    {
                        // Gỡ bỏ luật tính vị trí khi Host thoát
                        NetworkManager.Singleton.ConnectionApprovalCallback = null;
                        NetworkManager.Singleton.Shutdown();
                        Debug.Log("[SessionManager] Host đã ngắt kết nối và đóng phòng.");
                    }
                    else if (NetworkManager.Singleton.IsClient)
                    {
                        NetworkManager.Singleton.Shutdown();
                        Debug.Log("[SessionManager] Client đã ngắt kết nối.");
                    }
                }

                if (currentSession != null)
                {
                    await currentSession.LeaveAsync();
                    TER.Voice.VivoxManager.Instance.LeaveCurrentChannel();
                    currentSession = null;
                    Debug.Log("[SessionManager] Đã rời Session trên Cloud thành công.");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionManager] Lỗi khi rời phòng: {e.Message}");
            }
        }

        // --- BỘ LỖI ---
        private void HandleJoinException(SessionException e, string target, bool isCode, string attemptedPassword)
        {
            string msg = e.Message.ToLower();

            if (msg.Contains("password") || msg.Contains("unauthorized") || msg.Contains("invalid_password"))
            {
                if (!string.IsNullOrEmpty(attemptedPassword))
                {
                    OnError?.Invoke("Sai mật khẩu, vui lòng nhập lại!");
                }
                OnRequirePassword?.Invoke(target, isCode);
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

            // Vẫn giữ ApprovalCheck để Server xác nhận luật đẻ
            NetworkManager.Singleton.ConnectionApprovalCallback = ApprovalCheck;

            // Đã xóa toàn bộ vòng lặp OnClientConnected lag lòi cũ ở đây!

            if (isHost) NetworkManager.Singleton.StartHost();
            else NetworkManager.Singleton.StartClient();
        }

        private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = true;
            response.CreatePlayerObject = true;

            // Server cung cấp tọa độ ban đầu (Sẽ được PlayerVisibilityController khóa chốt lại trên Client)
            int playerIndex = (int)(request.ClientNetworkId % (ulong)maxPlayersPerRoom);
            float spacing = 2f;
            float xPos = (playerIndex * spacing) - ((maxPlayersPerRoom - 1) * spacing / 2f);

            response.Position = new Vector3(xPos, 0f, 0f);
            response.Rotation = Quaternion.Euler(0, 180, 0);
        }

        // --- HÀM BẮT ĐẦU GAME (CHỈ HOST ĐƯỢC CHẠY) ---
        public void StartMultiplayerGame()
        {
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

            ResetRun();
            TryHookSceneManager();

            // 1. Host tung xúc xắc chốt Seed. Seed giữ nguyên cho các tầng sau.
            TargetSeed = UnityEngine.Random.Range(10000, 99999);

            string openingScene = RollSceneForRound();
            FloorRecipe opening = CurrentRecipe();
            Debug.Log($"[Host] Bắt đầu {openingScene} | procedural {IsProceduralScene(openingScene)} | {RoundCount} vòng | Seed gốc: {TargetSeed} | Vòng 1 chunk {opening.ChunkSize}, loop {opening.LoopChance:0.00}, {opening.KillQuota} kill.");

            // 2. Kéo cả phòng sang tầng đầu. Tầng kế do CombatFloorDirector load.
            NetworkManager.Singleton.SceneManager.LoadScene(openingScene, UnityEngine.SceneManagement.LoadSceneMode.Single);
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
