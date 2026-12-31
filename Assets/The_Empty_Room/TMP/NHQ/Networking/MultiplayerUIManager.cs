using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    public class MultiplayerUIManager : MonoBehaviour
    {
        [Header("--- PANELS ---")]
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private GameObject createRoomPanel;
        [SerializeField] private GameObject insideRoomPanel;
        [SerializeField] private GameObject passwordPopupPanel;

        [Header("--- ENVIRONMENT ---")]
        [SerializeField] private GameObject floorPlane; // THÊM BIẾN NÀY ĐỂ CHỨA SÀN NHÀ

        [Header("--- LOBBY PANEL (TÌM PHÒNG) ---")]
        [SerializeField] private Transform roomListContent;
        [SerializeField] private GameObject roomItemPrefab;
        [SerializeField] private TMP_InputField searchRoom_Input;

        [Header("--- LOBBY PANEL (THÔNG TIN NGƯỜI CHƠI) ---")]
        [Tooltip("Text displaying the logged-in player's name (auto-resolves LobbyPanel/NamePlayer if left empty).")]
        [SerializeField] private TMP_Text playerName_Text;
        [SerializeField] private string playerNamePrefix = "Người chơi: ";

        [Header("--- LOBBY PANEL (JOIN CODE) ---")]
        [SerializeField] private TMP_InputField roomID_Input;
        [SerializeField] private Button join_Btn;
        [SerializeField] private Button openCreatePanel_Btn;

        [Header("--- CREATE ROOM PANEL ---")]
        [SerializeField] private TMP_InputField roomName_Input;
        [SerializeField] private TMP_InputField password_Input;
        [SerializeField] private Button confirmCreate_Btn;
        [SerializeField] private Button backToLobby_Btn;

        [Header("--- PASSWORD POPUP ---")]
        [SerializeField] private TMP_InputField popupPassword_Input;
        [SerializeField] private Button popupConfirm_Btn;
        [SerializeField] private Button popupCancel_Btn;

        [Header("--- INSIDE ROOM PANEL ---")]
        [SerializeField] private Button startGameBtn;
        [SerializeField] private Button leaveRoom_Btn;
        [SerializeField] private TMP_Text insideRoomName_Text;
        [SerializeField] private TMP_Text insideRoomCode_Text;
        [Tooltip("Tùy chọn: Text hiển thị lỗi ở Sảnh/Trong phòng (VD: Cần tối thiểu 2 người chơi)")]
        [SerializeField] private TMP_Text errorNotification_Text;
        [Tooltip("Tùy chọn: Text hiển thị số người trong phòng (VD: Người chơi: 2/4)")]
        [SerializeField] private TMP_Text insideRoomPlayers_Text;

        [Header("--- DISCONNECT NOTICE POPUP (TÙY CHỌN) ---")]
        [SerializeField] private GameObject disconnectNoticePanel;
        [SerializeField] private TMP_Text disconnectNotice_Text;
        [SerializeField] private Button disconnectNoticeConfirm_Btn;

        [Header("--- LOGOUT / EXIT ---")]
        [SerializeField] private Button logout_Btn;
        [SerializeField] private string loginSceneName = "Home 1";
        [SerializeField] private string exitToCharSelectSceneName = "CharSelect";

        [Header("--- STORE ---")]
        [SerializeField] private Button shop_Btn;
        [Tooltip("Web Store URL to open. Leave empty to use AuthConfig.WebsiteUrl.")]
        [SerializeField] private string storeUrl = "";

        [Header("--- LOADING OVERLAY (TÙY CHỌN) ---")]
        [Tooltip("Tùy chọn: Gắn panel loading riêng trong Scene nếu muốn; nếu để trống sẽ tự dùng màn hình loading sẵn có của GameSceneManager.")]
        [SerializeField] private GameObject createRoomLoadingOverlay;

        [Header("--- ROOM FRIENDS INVITE UI (AUTO-RESOLVED) ---")]
        [SerializeField] private MultiplayerRoomFriendsUI roomFriendsUI;

        private Coroutine errorHideRoutine;
        private bool isLoggingOut;
        private bool isCreatingRoom;
        private bool shownGlobalLoadingOverlay;
        private bool isOpeningShop;
        private bool isAutoJoiningFromInvite;
        private bool isSessionEventsBound;
        private System.Threading.Tasks.Task<bool> ugsReadyTask;

        /// <summary>
        /// Returns true ONLY when the player is on LobbyPanel or CreateRoomPanel in Multiplayer 1,
        /// is not inside any room/session, and is not currently creating/joining/exiting.
        /// </summary>
        public bool CanDisplayRoomInvitePopup()
        {
            if (this == null || !isActiveAndEnabled || !isSessionEventsBound || isLoggingOut || isCreatingRoom || isAutoJoiningFromInvite)
            {
                return false;
            }

            if (Services.SessionManager.IsSessionBusy)
            {
                return false;
            }

            if (insideRoomPanel != null && insideRoomPanel.activeInHierarchy)
            {
                return false;
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                return false;
            }

            if (Services.SessionManager.Instance != null && Services.SessionManager.Instance.HasActiveSession)
            {
                return false;
            }

            bool onLobby = lobbyPanel != null && lobbyPanel.activeInHierarchy;
            bool onCreateRoom = createRoomPanel != null && createRoomPanel.activeInHierarchy;
            return onLobby || onCreateRoom;
        }

        /// <summary>
        /// Accepts a real-time room invitation directly from LobbyPanel or CreateRoomPanel
        /// without reloading the Multiplayer 1 scene.
        /// </summary>
        public bool TryAcceptRoomInviteInPlace(TER.Social.RoomInviteDto invite)
        {
            if (invite == null || !CanDisplayRoomInvitePopup())
            {
                return false;
            }

            if (invite.IsExpired)
            {
                HandleError($"Lời mời từ {invite.InviterUsername} đã hết hạn.");
                return false;
            }

            if (!invite.HasJoinTarget || Services.SessionManager.Instance == null)
            {
                HandleError("Không thể tham gia phòng được mời (thiếu mã phòng).");
                return false;
            }

            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            TER.Social.RoomInviteManager.ClearPendingJoinInvite();
            TER.Social.RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);

            if (passwordPopupPanel != null) passwordPopupPanel.SetActive(false);
            if (disconnectNoticePanel != null) disconnectNoticePanel.SetActive(false);
            if (createRoomPanel != null) createRoomPanel.SetActive(false);

            _ = JoinInvitedRoomInPlaceAsync(invite);
            return true;
        }

        private async System.Threading.Tasks.Task JoinInvitedRoomInPlaceAsync(TER.Social.RoomInviteDto invite)
        {
            isAutoJoiningFromInvite = true;
            ShowCreateRoomLoading($"Đang vào phòng của {invite.InviterUsername}...");

            try
            {
                bool cloudReady = await EnsureUnityServicesReadyAsync();
                if (this == null || isLoggingOut)
                {
                    return;
                }

                if (!cloudReady || Services.SessionManager.Instance == null)
                {
                    HandleError("Hệ thống Unity Services chưa sẵn sàng. Vui lòng thử lại!");
                    return;
                }

                if (invite.IsExpired)
                {
                    HandleError($"Lời mời từ {invite.InviterUsername} đã hết hạn.");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(invite.LobbyCode))
                {
                    Services.SessionManager.Instance.JoinSessionByCodeAsync(invite.LobbyCode, invite.RoomPassword ?? string.Empty);
                }
                else
                {
                    Services.SessionManager.Instance.JoinSessionByIdAsync(invite.SessionId, invite.RoomPassword ?? string.Empty);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MultiplayerUIManager] Lỗi khi tham gia phòng được mời: {ex.Message}");
                if (this != null && !isLoggingOut)
                {
                    HandleError("Không thể tham gia phòng được mời. Vui lòng thử lại!");
                }
            }
        }

        private System.Threading.Tasks.Task<bool> EnsureUnityServicesReadyAsync()
        {
            bool isSignedIn = Unity.Services.Core.UnityServices.State == Unity.Services.Core.ServicesInitializationState.Initialized
                && Unity.Services.Authentication.AuthenticationService.Instance != null
                && Unity.Services.Authentication.AuthenticationService.Instance.IsSignedIn;
            if (isSignedIn)
            {
                return System.Threading.Tasks.Task.FromResult(true);
            }

            if (ugsReadyTask != null && !ugsReadyTask.IsCompleted)
            {
                return ugsReadyTask;
            }

            ugsReadyTask = InitializeUnityServicesInternalAsync();
            return ugsReadyTask;
        }

        private async System.Threading.Tasks.Task<bool> InitializeUnityServicesInternalAsync()
        {
            if (Services.UnityServicesManager.Instance == null)
            {
                return false;
            }

            string displayName = (TER.Auth.AuthManager.Instance != null && !string.IsNullOrWhiteSpace(TER.Auth.AuthManager.Instance.Username))
                ? TER.Auth.AuthManager.Instance.Username.Trim()
                : "EditorTester";

            await Services.UnityServicesManager.Instance.InitializeAndSignInAsync(displayName);
            RefreshLoggedInPlayerNameUI();

            return Unity.Services.Core.UnityServices.State == Unity.Services.Core.ServicesInitializationState.Initialized
                && Unity.Services.Authentication.AuthenticationService.Instance != null
                && Unity.Services.Authentication.AuthenticationService.Instance.IsSignedIn;
        }

        // BIẾN LƯU TRỮ TRẠNG THÁI JOIN
        private string currentJoinTarget = "";
        private bool isJoiningByCode = false;

        // BỘ NHỚ ĐỆM TÌM PHÒNG
        private List<ISessionInfo> cachedSessions = new List<ISessionInfo>();

        private void Awake()
        {
            // When arriving via an accepted room invite, hide all intermediate Lobby UI before the first frame renders.
            if (TER.Social.RoomInviteManager.HasPendingJoinInvite)
            {
                isAutoJoiningFromInvite = true;
                if (lobbyPanel != null) lobbyPanel.SetActive(false);
                if (createRoomPanel != null) createRoomPanel.SetActive(false);
                if (insideRoomPanel != null) insideRoomPanel.SetActive(false);
                if (passwordPopupPanel != null) passwordPopupPanel.SetActive(false);
                if (floorPlane != null) floorPlane.SetActive(false);
            }
        }

        private async void Start()
        {
            // Display the logged-in player's name immediately before any async cloud operations.
            RefreshLoggedInPlayerNameUI();

            if (TER.Auth.AuthManager.Instance != null)
            {
                TER.Auth.AuthManager.Instance.OnLoginSuccess += HandleAuthStateChanged;
                TER.Auth.AuthManager.Instance.OnLoggedOut += RefreshLoggedInPlayerNameUI;
            }

            // Tự động khởi tạo hoặc đăng nhập lại Unity Services nếu chưa SignIn (hỗ trợ cả sau khi Logout -> Login tài khoản mới)
            await EnsureUnityServicesReadyAsync();

            // Nút chuyển Panel
            openCreatePanel_Btn.onClick.AddListener(() =>
            {
                TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
                SwitchPanel(createRoomPanel);
            });
            backToLobby_Btn.onClick.AddListener(() =>
            {
                if (!isCreatingRoom)
                {
                    TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
                    SwitchPanel(lobbyPanel);
                }
            });

            // Nút Tạo / Join Code / Đăng xuất
            confirmCreate_Btn.onClick.AddListener(OnConfirmCreateClicked);
            join_Btn.onClick.AddListener(OnJoinByCodeClicked);
            leaveRoom_Btn.onClick.AddListener(OnLeaveRoomClicked);
            startGameBtn.onClick.AddListener(OnStartGameClicked);
            if (logout_Btn != null)
                logout_Btn.onClick.AddListener(OnExitToCharSelectClicked);
            if (shop_Btn != null)
                shop_Btn.onClick.AddListener(OnShopButtonClicked);

            // Live Search
            searchRoom_Input.onValueChanged.AddListener(OnSearchInputChanged);

            // Popup Password
            popupConfirm_Btn.onClick.AddListener(OnPopupConfirmClicked);
            popupCancel_Btn.onClick.AddListener(() => passwordPopupPanel.SetActive(false));

            // Lắng nghe Server
            Services.SessionManager.Instance.OnJoinSuccess += HandleJoinSuccess;
            Services.SessionManager.Instance.OnError += HandleError;
            Services.SessionManager.Instance.OnSessionListUpdated += CacheAndRenderRoomList;
            Services.SessionManager.Instance.OnRequirePassword += ShowPasswordPopup;
            Services.SessionManager.OnDisconnectedFromSession += HandleDisconnectedFromSession;
            isSessionEventsBound = true;

            passwordPopupPanel.SetActive(false);
            if (createRoomLoadingOverlay != null)
                createRoomLoadingOverlay.SetActive(false);
            if (disconnectNoticePanel != null)
                disconnectNoticePanel.SetActive(false);
            if (disconnectNoticeConfirm_Btn != null)
                disconnectNoticeConfirm_Btn.onClick.AddListener(HideDisconnectNotice);

            string roomName = string.Empty;
            string roomCode = string.Empty;
            bool stillInRoom = NetworkManager.Singleton != null
                && NetworkManager.Singleton.IsListening
                && Services.SessionManager.Instance.TryGetCurrentRoom(out roomName, out roomCode);

            if (roomFriendsUI == null)
            {
                roomFriendsUI = GetComponentInChildren<MultiplayerRoomFriendsUI>(true)
                    ?? FindFirstObjectByType<MultiplayerRoomFriendsUI>(FindObjectsInactive.Include);
            }

            if (stillInRoom)
            {
                HandleJoinSuccess(roomName, roomCode);
            }
            else if (TER.Social.RoomInviteManager.TryConsumePendingJoinInvite(out TER.Social.RoomInviteDto pendingInvite))
            {
                TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
                if (lobbyPanel != null) lobbyPanel.SetActive(false);
                if (createRoomPanel != null) createRoomPanel.SetActive(false);
                if (insideRoomPanel != null) insideRoomPanel.SetActive(false);
                if (floorPlane != null) floorPlane.SetActive(false);

                if (pendingInvite.IsExpired)
                {
                    isAutoJoiningFromInvite = false;
                    SwitchPanel(lobbyPanel);
                    shownGlobalLoadingOverlay = true;
                    HandleError($"Lời mời từ {pendingInvite.InviterUsername} đã hết hạn.");
                    Services.SessionManager.Instance.RefreshSessionListAsync();
                }
                else if (Services.SessionManager.Instance == null || !pendingInvite.HasJoinTarget)
                {
                    isAutoJoiningFromInvite = false;
                    SwitchPanel(lobbyPanel);
                    shownGlobalLoadingOverlay = true;
                    HandleError("Không thể tham gia phòng được mời (thiếu mã phòng).");
                    Services.SessionManager.Instance?.RefreshSessionListAsync();
                }
                else
                {
                    isAutoJoiningFromInvite = true;
                    // Keep the full-screen GameSceneManager loading overlay opaque (never reveal LobbyPanel underneath).
                    isCreatingRoom = true;
                    SetCreateRoomInputsInteractable(false);
                    shownGlobalLoadingOverlay = true;
                    GameSceneManager.ShowLoadingOverlay($"Đang vào phòng của {pendingInvite.InviterUsername}...");

                    if (!string.IsNullOrWhiteSpace(pendingInvite.LobbyCode))
                    {
                        Services.SessionManager.Instance.JoinSessionByCodeAsync(pendingInvite.LobbyCode, pendingInvite.RoomPassword ?? string.Empty);
                    }
                    else
                    {
                        Services.SessionManager.Instance.JoinSessionByIdAsync(pendingInvite.SessionId, pendingInvite.RoomPassword ?? string.Empty);
                    }
                }
            }
            else if (TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad)
            {
                TER.SaveSystem.MultiplayerSaveData pendingSave = TER.SaveSystem.MultiplayerLocalSaveSystem.PendingSaveData;
                SwitchPanel(createRoomPanel);
                if (floorPlane != null) floorPlane.SetActive(false);

                if (roomName_Input != null && !string.IsNullOrWhiteSpace(pendingSave.RoomName))
                {
                    roomName_Input.text = pendingSave.RoomName;
                }

                if (password_Input != null)
                {
                    password_Input.text = string.Empty;
                }

                Services.SessionManager.SelectedDifficulty = System.Enum.IsDefined(typeof(Services.GameDifficulty), pendingSave.Difficulty)
                    ? (Services.GameDifficulty)pendingSave.Difficulty
                    : Services.GameDifficulty.Easy;
                Services.SessionManager.SelectedLevelCount = Mathf.Clamp(pendingSave.RoundCount, 1, Services.FloorRecipe.MaxRounds);
                Services.SessionManager.SelectedSingleFloorIndex = pendingSave.SingleFloorIndex;

                string sceneLabel = TER.SaveSystem.MultiplayerLocalSaveSystem.FormatSceneDisplayLabel(pendingSave.SceneName);
                HandleError($"Đang tải phòng đã lưu: {pendingSave.RoomName} ({sceneLabel}) — Tạo phòng để mời người chơi.");
            }
            else
            {
                SwitchPanel(lobbyPanel);
                if (floorPlane != null) floorPlane.SetActive(false);
                Services.SessionManager.Instance.RefreshSessionListAsync();

                string pendingNotice = Services.SessionManager.ConsumePendingDisconnectNotice();
                if (!string.IsNullOrWhiteSpace(pendingNotice))
                {
                    ShowDisconnectNotice(pendingNotice);
                }
            }

            InvokeRepeating(nameof(AutoRefreshLobby), 5f, 5f); // Quét phòng 5s/lần
        }

        private void Update()
        {
            // Nếu không còn ở Scene Multiplayer / Multiplayer 1 (đã vào game), tự động tắt bảng UI này đi
            string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (activeScene != "Multiplayer" && activeScene != "Multiplayer 1")
            {
                gameObject.SetActive(false);
            }
            else
            {
                // NẾU ĐANG Ở SẢNH CHỜ: Bắt buộc mở khóa và hiện con chuột!
                // Bất chấp script nhân vật nào cố tình khóa nó lại.
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                if (insideRoomPlayers_Text != null && insideRoomPanel != null && insideRoomPanel.activeInHierarchy && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    int count = NetworkManager.Singleton.IsServer
                        ? NetworkManager.Singleton.ConnectedClientsIds.Count
                        : TER.Player.Visibility.PlayerVisibilityController.ActivePlayers.Count;
                    insideRoomPlayers_Text.text = $"Người chơi: {Mathf.Max(1, count)}/4 (Tối thiểu 2)";
                }
            }
        }

        private void OnStartGameClicked()
        {
            if (isCreatingRoom || isLoggingOut || Services.SessionManager.IsSessionBusy)
                return;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
            {
                roomFriendsUI?.CloseFriendsPanel();
                if (UnityEngine.EventSystems.EventSystem.current != null)
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);

                Services.SessionManager.Instance.StartMultiplayerGame();
            }
            else
            {
                Debug.Log("Chỉ có Chủ phòng mới được ấn nút Bắt đầu!");
            }
        }

        private void OnDestroy()
        {
            HideCreateRoomLoading();
            Services.SessionManager.OnDisconnectedFromSession -= HandleDisconnectedFromSession;

            if (TER.Auth.AuthManager.Instance != null)
            {
                TER.Auth.AuthManager.Instance.OnLoginSuccess -= HandleAuthStateChanged;
                TER.Auth.AuthManager.Instance.OnLoggedOut -= RefreshLoggedInPlayerNameUI;
            }

            if (Services.SessionManager.Instance != null)
            {
                Services.SessionManager.Instance.OnJoinSuccess -= HandleJoinSuccess;
                Services.SessionManager.Instance.OnError -= HandleError;
                Services.SessionManager.Instance.OnSessionListUpdated -= CacheAndRenderRoomList;
                Services.SessionManager.Instance.OnRequirePassword -= ShowPasswordPopup;
            }

            if (disconnectNoticeConfirm_Btn != null)
                disconnectNoticeConfirm_Btn.onClick.RemoveListener(HideDisconnectNotice);
            if (logout_Btn != null)
                logout_Btn.onClick.RemoveListener(OnExitToCharSelectClicked);
            if (shop_Btn != null)
                shop_Btn.onClick.RemoveListener(OnShopButtonClicked);
        }

        private void HandleDisconnectedFromSession(string notice)
        {
            if (this == null || isLoggingOut)
                return;

            isAutoJoiningFromInvite = false;
            HideCreateRoomLoading();
            if (passwordPopupPanel != null)
                passwordPopupPanel.SetActive(false);
            if (floorPlane != null)
                floorPlane.SetActive(false);

            SwitchPanel(lobbyPanel);
            Services.SessionManager.Instance?.RefreshSessionListAsync();

            if (!string.IsNullOrWhiteSpace(notice))
            {
                ShowDisconnectNotice(notice);
            }
        }

        private void OnLeaveRoomClicked()
        {
            if (Services.SessionManager.IsSessionBusy || isLoggingOut)
                return;

            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            _ = Services.SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: false);

            if (floorPlane != null) floorPlane.SetActive(false); // Ẩn sàn
            SwitchPanel(lobbyPanel);
        }

        /// <summary>
        /// Exits the Multiplayer Lobby back to CharSelect while preserving the logged-in AuthManager,
        /// Unity Services, and Vivox sessions so the player can re-enter Multiplayer seamlessly.
        /// Cleans up any active cloud session and local NetworkManager to prevent singleton duplicates.
        /// </summary>
        public async void OnExitToCharSelectClicked()
        {
            if (isLoggingOut)
                return;

            string targetScene = string.IsNullOrWhiteSpace(exitToCharSelectSceneName)
                ? "CharSelect"
                : exitToCharSelectSceneName.Trim();

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Debug.LogError($"[MultiplayerUIManager] Target scene '{targetScene}' is not enabled in Build Settings.");
                return;
            }

            isLoggingOut = true;
            roomFriendsUI?.SetInRoomState(false);
            TER.Social.RoomInviteManager.ClearPendingJoinInvite();
            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            HideCreateRoomLoading();
            if (logout_Btn != null) logout_Btn.interactable = false;
            CancelInvoke(nameof(AutoRefreshLobby));

            try
            {
                // 1. Leave any active room/session cleanly without logging out of AuthManager or UGS.
                if (Services.SessionManager.Instance != null)
                {
                    await Services.SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: false);
                    Services.SessionManager.ConsumePendingDisconnectNotice();
                }

                // 2. Shut down and destroy NetworkManager.Singleton so re-entering Multiplayer 1 spawns a fresh instance cleanly.
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                    if (NetworkManager.Singleton.IsListening ||
                        NetworkManager.Singleton.IsClient ||
                        NetworkManager.Singleton.IsServer)
                    {
                        NetworkManager.Singleton.Shutdown();
                    }

                    await System.Threading.Tasks.Task.Yield();
                    if (NetworkManager.Singleton != null)
                    {
                        Destroy(NetworkManager.Singleton.gameObject);
                    }
                }

                // 3. Reset timeScale, input locks, and cursor state before loading CharSelect.
                Time.timeScale = 1f;
                TER.Player.Core.PlayerInteractionLock.ForceInterruptAll();
                TER.Player.Core.PlayerCameraController.LookLocked = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                if (GameSceneManager.Instance != null)
                {
                    GameSceneManager.Instance.ForceLoadScene(targetScene);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(
                        targetScene,
                        UnityEngine.SceneManagement.LoadSceneMode.Single);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MultiplayerUIManager] Lỗi khi thoát về {targetScene}: {ex.Message}");
                isLoggingOut = false;
                if (logout_Btn != null) logout_Btn.interactable = true;
            }
        }

        /// <summary>
        /// Fully shuts down Vivox, Unity Cloud Session/Relay, Netcode NetworkManager,
        /// Unity Authentication, and local AuthManager session before returning to the Login scene.
        /// Kept available as a standby method for an explicit Logout button (e.g. in CharSelect).
        /// </summary>
        public async void OnLogoutButtonClicked()
        {
            if (isLoggingOut)
                return;

            isLoggingOut = true;
            roomFriendsUI?.SetInRoomState(false);
            TER.Social.RoomInviteManager.ClearPendingJoinInvite();
            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            HideCreateRoomLoading();
            if (logout_Btn != null) logout_Btn.interactable = false;
            CancelInvoke(nameof(AutoRefreshLobby));

            try
            {
                // 1. Leave all Vivox voice channels and log out of Vivox so mic state never leaks.
                if (TER.Voice.VivoxManager.Instance != null)
                {
                    await TER.Voice.VivoxManager.Instance.LogoutAndDisconnectAsync();
                }

                // 2. Leave/Delete any active Unity Cloud Session (Relay/Lobby) and shut down NGO via SessionManager.
                if (Services.SessionManager.Instance != null)
                {
                    await Services.SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: false);
                    Services.SessionManager.ConsumePendingDisconnectNotice();
                }

                // 3. Fallback guarantee that Netcode NetworkManager is fully shut down and removed before returning to Login.
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                    if (NetworkManager.Singleton.IsListening ||
                        NetworkManager.Singleton.IsClient ||
                        NetworkManager.Singleton.IsServer)
                    {
                        NetworkManager.Singleton.Shutdown();
                    }

                    await System.Threading.Tasks.Task.Yield();
                    if (NetworkManager.Singleton != null)
                    {
                        Destroy(NetworkManager.Singleton.gameObject);
                    }
                }

                // 4. Sign out of Unity Authentication so the next login gets a fresh PlayerId and display name.
                Services.UnityServicesManager.Instance?.SignOutCleanly();

                // 5. Clear local backend auth credentials (JWT token, user ID, username) and wait briefly for API logout.
                if (TER.Auth.AuthManager.Instance != null)
                {
                    var logoutDone = new System.Threading.Tasks.TaskCompletionSource<bool>();
                    TER.Auth.AuthManager.Instance.Logout(() => logoutDone.TrySetResult(true));
                    await System.Threading.Tasks.Task.WhenAny(
                        logoutDone.Task,
                        System.Threading.Tasks.Task.Delay(3000));
                }

                // 6. Reset cursor/input/timeScale cleanly and transition to the Login scene.
                Time.timeScale = 1f;
                TER.Player.Core.PlayerInteractionLock.ForceInterruptAll();
                TER.Player.Core.PlayerCameraController.LookLocked = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                string targetScene = string.IsNullOrWhiteSpace(loginSceneName) ? "Home 1" : loginSceneName;
                if (GameSceneManager.Instance != null)
                {
                    GameSceneManager.Instance.ForceLoadScene(targetScene);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(
                        targetScene,
                        UnityEngine.SceneManagement.LoadSceneMode.Single);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MultiplayerUIManager] Lỗi trong quá trình đăng xuất: {ex.Message}");
                isLoggingOut = false;
                if (logout_Btn != null) logout_Btn.interactable = true;
            }
        }

        /// <summary>
        /// Opens the Web Store in the system browser, or focuses the already-open Web Portal window
        /// for the same logged-in account to avoid duplicate tabs and redundant SSO rotation.
        /// </summary>
        public void OnShopButtonClicked()
        {
            if (isOpeningShop || isLoggingOut)
                return;

            TER.Auth.WebStoreLauncher.OpenOrFocusStore(
                configuredUrl: storeUrl,
                useSsoAutoLogin: true,
                preferDedicatedAppWindow: false,
                onBusyStateChanged: busy =>
                {
                    isOpeningShop = busy;
                    if (this != null && shop_Btn != null)
                    {
                        shop_Btn.interactable = !busy;
                    }
                });
        }

        private void AutoRefreshLobby()
        {
            if (this == null || isLoggingOut || lobbyPanel == null || !lobbyPanel.activeInHierarchy)
                return;

            Services.SessionManager.Instance.RefreshSessionListAsync();
        }

        // --- XỬ LÝ LỌC DANH SÁCH ---
        private void CacheAndRenderRoomList(List<ISessionInfo> sessions)
        {
            cachedSessions = sessions;
            if (this == null || roomListContent == null || searchRoom_Input == null)
                return;

            RenderRooms(searchRoom_Input.text);
        }

        private void OnSearchInputChanged(string searchText)
        {
            RenderRooms(searchText);
        }

        private void RenderRooms(string filterText)
        {
            if (this == null || roomListContent == null)
                return;

            foreach (Transform child in roomListContent) Destroy(child.gameObject);

            string lowerFilter = filterText.ToLower().Trim();

            foreach (var session in cachedSessions)
            {
                if (!Services.SessionManager.IsSessionJoinableInLobbyList(session)) continue;
                if (!string.IsNullOrEmpty(lowerFilter) && !session.Name.ToLower().Contains(lowerFilter)) continue;

                GameObject itemObj = Instantiate(roomItemPrefab, roomListContent);
                RoomItemUI itemUI = itemObj.GetComponent<RoomItemUI>();
                if (itemUI != null) itemUI.Setup(session, OnRoomItemJoinClicked);
            }
        }

        // --- XỬ LÝ POPUP & JOIN ---
        private void OnRoomItemJoinClicked(string sessionId, bool hasPassword)
        {
            if (isCreatingRoom || isLoggingOut || Services.SessionManager.IsSessionBusy) return;

            if (hasPassword)
            {
                ShowPasswordPopup(sessionId, false);
            }
            else
            {
                if (Services.SessionManager.Instance == null)
                {
                    HandleError("Hệ thống mạng chưa sẵn sàng. Vui lòng thử lại!");
                    return;
                }

                ShowCreateRoomLoading("Đang kết nối vào phòng...");
                Services.SessionManager.Instance.JoinSessionByIdAsync(sessionId, "");
            }
        }

        private void OnJoinByCodeClicked()
        {
            if (isCreatingRoom || isLoggingOut || Services.SessionManager.IsSessionBusy) return;

            string joinCode = roomID_Input != null ? roomID_Input.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(joinCode))
            {
                HandleError("Vui lòng nhập mã phòng!");
                return;
            }

            if (Services.SessionManager.Instance == null)
            {
                HandleError("Hệ thống mạng chưa sẵn sàng. Vui lòng thử lại!");
                return;
            }

            ShowCreateRoomLoading("Đang tìm & vào phòng...");
            Services.SessionManager.Instance.JoinSessionByCodeAsync(joinCode, "");
        }

        private void ShowPasswordPopup(string target, bool isCode)
        {
            if (isAutoJoiningFromInvite)
            {
                isAutoJoiningFromInvite = false;
                SwitchPanel(lobbyPanel);
            }

            HideCreateRoomLoading();
            currentJoinTarget = target;
            isJoiningByCode = isCode;

            popupPassword_Input.text = "";
            passwordPopupPanel.SetActive(true);
        }

        private void OnPopupConfirmClicked()
        {
            if (isCreatingRoom || isLoggingOut || Services.SessionManager.IsSessionBusy) return;

            string pass = popupPassword_Input != null ? popupPassword_Input.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(pass))
            {
                HandleError("Vui lòng nhập mật khẩu phòng!");
                return;
            }

            if (Services.SessionManager.Instance == null)
            {
                HandleError("Hệ thống mạng chưa sẵn sàng. Vui lòng thử lại!");
                return;
            }

            ShowCreateRoomLoading("Đang kết nối vào phòng...");
            if (isJoiningByCode)
            {
                Services.SessionManager.Instance.JoinSessionByCodeAsync(currentJoinTarget, pass);
            }
            else
            {
                Services.SessionManager.Instance.JoinSessionByIdAsync(currentJoinTarget, pass);
            }
        }

        // --- CÁC HÀM CÒN LẠI ---
        private void OnConfirmCreateClicked()
        {
            if (isCreatingRoom || isLoggingOut || Services.SessionManager.IsSessionBusy)
                return;

            string roomName = roomName_Input != null ? roomName_Input.text.Trim() : string.Empty;
            string password = password_Input != null ? password_Input.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(roomName))
            {
                HandleError("Vui lòng nhập tên phòng!");
                return;
            }

            if (Services.SessionManager.Instance == null)
            {
                HandleError("Hệ thống mạng chưa sẵn sàng. Vui lòng thử lại!");
                return;
            }

            ShowCreateRoomLoading("Đang tạo phòng...");
            Services.SessionManager.Instance.CreateSessionAsync(roomName, password);
        }

        private void ShowCreateRoomLoading(string statusMessage)
        {
            isCreatingRoom = true;
            SetCreateRoomInputsInteractable(false);

            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);

            if (createRoomLoadingOverlay != null)
            {
                createRoomLoadingOverlay.SetActive(true);
                createRoomLoadingOverlay.transform.SetAsLastSibling();
                shownGlobalLoadingOverlay = false;
            }
            else
            {
                GameSceneManager.ShowLoadingOverlay(statusMessage);
                shownGlobalLoadingOverlay = true;
            }
        }

        private void HideCreateRoomLoading()
        {
            isCreatingRoom = false;
            SetCreateRoomInputsInteractable(true);

            if (createRoomLoadingOverlay != null)
            {
                createRoomLoadingOverlay.SetActive(false);
            }

            if (shownGlobalLoadingOverlay)
            {
                shownGlobalLoadingOverlay = false;
                GameSceneManager.HideLoadingOverlay();
            }
        }

        private void SetCreateRoomInputsInteractable(bool interactable)
        {
            if (confirmCreate_Btn != null) confirmCreate_Btn.interactable = interactable;
            if (backToLobby_Btn != null) backToLobby_Btn.interactable = interactable;
            if (roomName_Input != null) roomName_Input.interactable = interactable;
            if (password_Input != null) password_Input.interactable = interactable;
            if (join_Btn != null) join_Btn.interactable = interactable;
            if (openCreatePanel_Btn != null) openCreatePanel_Btn.interactable = interactable;
            if (roomID_Input != null) roomID_Input.interactable = interactable;
            if (popupConfirm_Btn != null) popupConfirm_Btn.interactable = interactable;
            if (popupCancel_Btn != null) popupCancel_Btn.interactable = interactable;
            if (popupPassword_Input != null) popupPassword_Input.interactable = interactable;
        }

        private void HandleJoinSuccess(string roomName, string roomCode)
        {
            isAutoJoiningFromInvite = false;
            passwordPopupPanel.SetActive(false);
            if (floorPlane != null) floorPlane.SetActive(true);

            if (insideRoomName_Text != null) insideRoomName_Text.text = $"Phòng: {roomName}";
            if (insideRoomCode_Text != null) insideRoomCode_Text.text = $"Mã Code: {roomCode}";

            if (startGameBtn != null && NetworkManager.Singleton != null)
            {
                startGameBtn.gameObject.SetActive(NetworkManager.Singleton.IsHost);
            }

            SwitchPanel(insideRoomPanel);
            HideCreateRoomLoading();
        }

        private void HandleError(string errorMsg)
        {
            if (isAutoJoiningFromInvite)
            {
                isAutoJoiningFromInvite = false;
                SwitchPanel(lobbyPanel);
                Services.SessionManager.Instance?.RefreshSessionListAsync();
            }

            HideCreateRoomLoading();
            Debug.LogError($"[UI] Server báo lỗi: {errorMsg}");
            if (errorNotification_Text != null)
            {
                errorNotification_Text.text = errorMsg;
                errorNotification_Text.gameObject.SetActive(true);
                if (errorHideRoutine != null) StopCoroutine(errorHideRoutine);
                errorHideRoutine = StartCoroutine(HideErrorAfterDelay());
            }
        }

        private System.Collections.IEnumerator HideErrorAfterDelay()
        {
            yield return new WaitForSeconds(3.5f);
            if (errorNotification_Text != null)
                errorNotification_Text.gameObject.SetActive(false);
            errorHideRoutine = null;
        }

        private void ShowDisconnectNotice(string message)
        {
            EnsureFallbackDisconnectNoticePopup();

            if (disconnectNotice_Text != null)
                disconnectNotice_Text.text = message;

            if (disconnectNoticePanel != null)
            {
                disconnectNoticePanel.SetActive(true);
                disconnectNoticePanel.transform.SetAsLastSibling();
            }

            HandleError(message);
        }

        private void HideDisconnectNotice()
        {
            if (disconnectNoticePanel != null)
                disconnectNoticePanel.SetActive(false);

            // Guarantee lobby inputs are unlocked and refresh room list so full/closed rooms disappear.
            HideCreateRoomLoading();
            if (lobbyPanel != null && lobbyPanel.activeInHierarchy)
            {
                Services.SessionManager.Instance?.RefreshSessionListAsync();
            }
        }

        private void EnsureFallbackDisconnectNoticePopup()
        {
            if (disconnectNoticePanel != null && disconnectNotice_Text != null)
                return;

            Canvas parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas == null)
                parentCanvas = TER.Interaction.OverlayCanvas.Create("DisconnectNoticeCanvas", 100);

            TMP_FontAsset font = errorNotification_Text != null
                ? errorNotification_Text.font
                : (insideRoomName_Text != null ? insideRoomName_Text.font : TMP_Settings.defaultFontAsset);
            if (font == null)
                font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

            disconnectNoticePanel = new GameObject("DisconnectNoticePopup", typeof(RectTransform));
            disconnectNoticePanel.transform.SetParent(parentCanvas.transform, false);
            RectTransform overlayRect = disconnectNoticePanel.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            Image dimmer = disconnectNoticePanel.AddComponent<Image>();
            dimmer.color = new Color(0f, 0f, 0f, 0.65f);

            GameObject card = new GameObject("Card", typeof(RectTransform));
            card.transform.SetParent(disconnectNoticePanel.transform, false);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.3f, 0.36f);
            cardRect.anchorMax = new Vector2(0.7f, 0.64f);
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;

            Image cardBg = card.AddComponent<Image>();
            cardBg.color = new Color(0.11f, 0.12f, 0.15f, 0.96f);

            GameObject titleObj = new GameObject("Title", typeof(RectTransform));
            titleObj.transform.SetParent(card.transform, false);
            RectTransform titleRect = titleObj.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0.06f, 0.7f);
            titleRect.anchorMax = new Vector2(0.94f, 0.92f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            TMP_Text title = titleObj.AddComponent<TextMeshProUGUI>();
            if (font != null) title.font = font;
            title.fontSize = 26;
            title.alignment = TextAlignmentOptions.Center;
            title.color = new Color(1f, 0.78f, 0.3f);
            title.text = "Thông báo kết nối";
            title.raycastTarget = false;

            GameObject bodyObj = new GameObject("Message", typeof(RectTransform));
            bodyObj.transform.SetParent(card.transform, false);
            RectTransform bodyRect = bodyObj.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0.08f, 0.34f);
            bodyRect.anchorMax = new Vector2(0.92f, 0.68f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;

            disconnectNotice_Text = bodyObj.AddComponent<TextMeshProUGUI>();
            if (font != null) disconnectNotice_Text.font = font;
            disconnectNotice_Text.fontSize = 20;
            disconnectNotice_Text.alignment = TextAlignmentOptions.Center;
            disconnectNotice_Text.color = Color.white;
            disconnectNotice_Text.textWrappingMode = TextWrappingModes.Normal;
            disconnectNotice_Text.raycastTarget = false;

            GameObject btnObj = new GameObject("ConfirmButton", typeof(RectTransform));
            btnObj.transform.SetParent(card.transform, false);
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.32f, 0.08f);
            btnRect.anchorMax = new Vector2(0.68f, 0.28f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;

            Image btnBg = btnObj.AddComponent<Image>();
            btnBg.color = new Color(0.2f, 0.52f, 0.82f, 1f);

            disconnectNoticeConfirm_Btn = btnObj.AddComponent<Button>();
            disconnectNoticeConfirm_Btn.onClick.AddListener(HideDisconnectNotice);

            GameObject btnLabelObj = new GameObject("Label", typeof(RectTransform));
            btnLabelObj.transform.SetParent(btnObj.transform, false);
            RectTransform btnLabelRect = btnLabelObj.GetComponent<RectTransform>();
            btnLabelRect.anchorMin = Vector2.zero;
            btnLabelRect.anchorMax = Vector2.one;
            btnLabelRect.offsetMin = Vector2.zero;
            btnLabelRect.offsetMax = Vector2.zero;

            TMP_Text btnLabel = btnLabelObj.AddComponent<TextMeshProUGUI>();
            if (font != null) btnLabel.font = font;
            btnLabel.fontSize = 20;
            btnLabel.alignment = TextAlignmentOptions.Center;
            btnLabel.color = Color.white;
            btnLabel.text = "Đã hiểu";
            btnLabel.raycastTarget = false;

            disconnectNoticePanel.SetActive(false);
        }

        private void SwitchPanel(GameObject activePanel)
        {
            lobbyPanel.SetActive(false);
            createRoomPanel.SetActive(false);
            insideRoomPanel.SetActive(false);
            activePanel.SetActive(true);

            roomFriendsUI?.SetInRoomState(activePanel == insideRoomPanel);

            if (activePanel == lobbyPanel)
            {
                RefreshLoggedInPlayerNameUI();
            }
        }

        /// <summary>
        /// Returns the currently logged-in player's name from AuthManager, falling back to
        /// Unity Authentication's player name (without discriminator) or a default guest label.
        /// </summary>
        public string GetLoggedInPlayerName()
        {
            if (TER.Auth.AuthManager.Instance != null &&
                !string.IsNullOrWhiteSpace(TER.Auth.AuthManager.Instance.Username))
            {
                return TER.Auth.AuthManager.Instance.Username.Trim();
            }

            if (Unity.Services.Core.UnityServices.State == Unity.Services.Core.ServicesInitializationState.Initialized &&
                Unity.Services.Authentication.AuthenticationService.Instance != null &&
                Unity.Services.Authentication.AuthenticationService.Instance.IsSignedIn)
            {
                string ugsName = Unity.Services.Authentication.AuthenticationService.Instance.PlayerName;
                if (!string.IsNullOrWhiteSpace(ugsName))
                {
                    int hashIndex = ugsName.IndexOf('#');
                    string cleanName = hashIndex > 0 ? ugsName.Substring(0, hashIndex) : ugsName;
                    if (!string.IsNullOrWhiteSpace(cleanName))
                        return cleanName.Trim();
                }
            }

            return "Guest";
        }

        /// <summary>
        /// Updates the Lobby player name label with the currently logged-in player's username.
        /// </summary>
        public void RefreshLoggedInPlayerNameUI()
        {
            if (this == null)
                return;

            if (playerName_Text == null && lobbyPanel != null)
            {
                Transform nameTransform = lobbyPanel.transform.Find("NamePlayer");
                if (nameTransform != null)
                {
                    playerName_Text = nameTransform.GetComponent<TMP_Text>();
                }
            }

            if (playerName_Text != null)
            {
                string prefix = playerNamePrefix ?? string.Empty;
                playerName_Text.text = $"{prefix}{GetLoggedInPlayerName()}";
            }
        }

        private void HandleAuthStateChanged(TER.Auth.AuthResponse _)
        {
            RefreshLoggedInPlayerNameUI();
        }
    }
}