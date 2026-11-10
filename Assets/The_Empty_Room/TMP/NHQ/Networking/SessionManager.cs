using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;
using UnityEngine;
using Unity.Netcode;

namespace TER.Services
{
    public class SessionManager : MonoBehaviour
    {
        public static int TargetSeed = 0;

        public static SessionManager Instance { get; private set; }

        [Header("Settings")]
        [SerializeField] private int maxPlayersPerRoom = 4;

        public Action<List<ISessionInfo>> OnSessionListUpdated;
        public Action<string> OnError;
        public Action<string, string> OnJoinSuccess;

        // Sự kiện yêu cầu UI bật bảng nhập Pass. (target = ID hoặc Code, isCode = true/false)
        public Action<string, bool> OnRequirePassword;

        private ISession currentSession;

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

            // 1. Host tung xúc xắc chốt Seed
            TargetSeed = UnityEngine.Random.Range(10000, 99999);

            Debug.Log($"[Host] Bắt đầu chốt Seed và Load Map lúc: {Time.timeAsDouble}s");

            // 2. Host tung xúc xắc chọn Scene Map (thêm bớt tên map vào mảng này tùy ý bác)
            string[] mapScenes = { "Level_0_Net", "Level_29_Net" };
            string selectedScene = mapScenes[UnityEngine.Random.Range(0, mapScenes.Length)];

            Debug.Log($"[Host] Đã chốt Map: {selectedScene} | Seed: {TargetSeed}. Đang bế cả phòng sang...");

            // 3. Sử dụng công cụ kéo Scene của Netcode (Tất cả Client sẽ bị màn hình đen và tự động đi theo Host)
            NetworkManager.Singleton.SceneManager.LoadScene(selectedScene, UnityEngine.SceneManagement.LoadSceneMode.Single);
        }
    }
}
