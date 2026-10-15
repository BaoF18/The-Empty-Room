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
                SessionOptions options = new SessionOptions()
                {
                    MaxPlayers = maxPlayersPerRoom,
                    Name = roomName,
                    IsPrivate = false,
                    IsLocked = false
                };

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
        }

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

        // --- 3. JOIN BẰNG CODE ---
        public async void JoinSessionByCodeAsync(string joinCode, string password = "")
        {
            try
            {
                JoinSessionOptions joinOptions = new JoinSessionOptions();
                if (!string.IsNullOrEmpty(password)) joinOptions.Password = password;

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

                currentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);
                StartNetcode(false);
                OnJoinSuccess?.Invoke(currentSession.Name, currentSession.Code);
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(currentSession.Name);
            }
            catch (SessionException e)
            {
                HandleJoinException(e, sessionId, false, password);
            }
        }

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

        // --- HỆ THỐNG NETCODE & SPAWN (FIX ĐỒNG BỘ 100%) ---
        private void StartNetcode(bool isHost)
        {
            if (NetworkManager.Singleton == null) return;

            NetworkManager.Singleton.ConnectionApprovalCallback = ApprovalCheck;

            // Xóa sự kiện cũ và đăng ký lại để tránh việc hàm chạy 2 lần
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;

            if (isHost) NetworkManager.Singleton.StartHost();
            else NetworkManager.Singleton.StartClient();
        }

        private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = true;
            response.CreatePlayerObject = true;
        }

        private async void OnClientConnected(ulong clientId)
        {
            // Chờ 0.15s để đảm bảo mạng đã load xong Prefab vật lý trên cả 2 máy
            await Task.Delay(150);

            // 1. Máy chủ (Server) sẽ chủ động ép vị trí cho tất cả mọi người
            if (NetworkManager.Singleton.IsServer)
            {
                if (NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client))
                {
                    ForcePosition(client.PlayerObject, clientId);
                }
            }

            // 2. ĐỒNG THỜI: Ép máy Client tự thi hành lệnh dời vị trí cho chính nhân vật của nó
            // (Mẹo này chống lại việc Client dùng ClientNetworkTransform ghi đè lệnh của Server)
            if (clientId == NetworkManager.Singleton.LocalClientId)
            {
                var localObj = NetworkManager.Singleton.SpawnManager.GetLocalPlayerObject();
                ForcePosition(localObj, clientId);
            }
        }

        // Hàm xử lý dời chỗ dùng chung cho cả Server và Client
        private void ForcePosition(NetworkObject playerObj, ulong clientId)
        {
            if (playerObj == null) return;

            // Tính toán vị trí xếp hàng
            int playerIndex = (int)(clientId % (ulong)maxPlayersPerRoom);
            float spacing = 2f;
            float xPos = (playerIndex * spacing) - ((maxPlayersPerRoom - 1) * spacing / 2f);

            // Tắt Character Controller -> Đặt vị trí -> Bật lại
            var cc = playerObj.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            playerObj.transform.position = new Vector3(xPos, 0f, 0f);
            playerObj.transform.rotation = Quaternion.Euler(0, 180, 0);

            if (cc != null) cc.enabled = true;
        }
    }
}