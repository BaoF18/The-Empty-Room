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

        private Coroutine errorHideRoutine;

        // BIẾN LƯU TRỮ TRẠNG THÁI JOIN
        private string currentJoinTarget = "";
        private bool isJoiningByCode = false;

        // BỘ NHỚ ĐỆM TÌM PHÒNG
        private List<ISessionInfo> cachedSessions = new List<ISessionInfo>();

        private async void Start()
        {
            // Tự động đăng nhập / khởi tạo Unity Services nếu chưa làm (hỗ trợ bấm Play trực tiếp từ scene Multiplayer)
            if (Unity.Services.Core.UnityServices.State == Unity.Services.Core.ServicesInitializationState.Uninitialized)
            {
                if (Services.UnityServicesManager.Instance != null)
                {
                    await Services.UnityServicesManager.Instance.InitializeAndSignInAsync("EditorTester");
                }
            }

            // Nút chuyển Panel
            openCreatePanel_Btn.onClick.AddListener(() => SwitchPanel(createRoomPanel));
            backToLobby_Btn.onClick.AddListener(() => SwitchPanel(lobbyPanel));

            // Nút Tạo / Join Code
            confirmCreate_Btn.onClick.AddListener(OnConfirmCreateClicked);
            join_Btn.onClick.AddListener(OnJoinByCodeClicked);
            leaveRoom_Btn.onClick.AddListener(OnLeaveRoomClicked);
            startGameBtn.onClick.AddListener(OnStartGameClicked);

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

            passwordPopupPanel.SetActive(false);
            if (disconnectNoticePanel != null)
                disconnectNoticePanel.SetActive(false);
            if (disconnectNoticeConfirm_Btn != null)
                disconnectNoticeConfirm_Btn.onClick.AddListener(HideDisconnectNotice);

            string roomName = string.Empty;
            string roomCode = string.Empty;
            bool stillInRoom = NetworkManager.Singleton != null
                && NetworkManager.Singleton.IsListening
                && Services.SessionManager.Instance.TryGetCurrentRoom(out roomName, out roomCode);

            if (stillInRoom)
            {
                HandleJoinSuccess(roomName, roomCode);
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
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
            {
                Services.SessionManager.Instance.StartMultiplayerGame();
            }
            else
            {
                Debug.Log("Chỉ có Chủ phòng mới được ấn nút Bắt đầu!");
            }
        }

        private void OnDestroy()
        {
            Services.SessionManager.OnDisconnectedFromSession -= HandleDisconnectedFromSession;

            if (Services.SessionManager.Instance != null)
            {
                Services.SessionManager.Instance.OnJoinSuccess -= HandleJoinSuccess;
                Services.SessionManager.Instance.OnError -= HandleError;
                Services.SessionManager.Instance.OnSessionListUpdated -= CacheAndRenderRoomList;
                Services.SessionManager.Instance.OnRequirePassword -= ShowPasswordPopup;
            }

            if (disconnectNoticeConfirm_Btn != null)
                disconnectNoticeConfirm_Btn.onClick.RemoveListener(HideDisconnectNotice);
        }

        private void HandleDisconnectedFromSession(string notice)
        {
            if (this == null)
                return;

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
            if (Services.SessionManager.IsSessionBusy)
                return;

            _ = Services.SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: false);

            if (floorPlane != null) floorPlane.SetActive(false); // Ẩn sàn
            SwitchPanel(lobbyPanel);
        }

        private void AutoRefreshLobby()
        {
            if (this == null || lobbyPanel == null || !lobbyPanel.activeInHierarchy)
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
                if (!string.IsNullOrEmpty(lowerFilter) && !session.Name.ToLower().Contains(lowerFilter)) continue;

                GameObject itemObj = Instantiate(roomItemPrefab, roomListContent);
                RoomItemUI itemUI = itemObj.GetComponent<RoomItemUI>();
                if (itemUI != null) itemUI.Setup(session, OnRoomItemJoinClicked);
            }
        }

        // --- XỬ LÝ POPUP & JOIN ---
        private void OnRoomItemJoinClicked(string sessionId, bool hasPassword)
        {
            if (Services.SessionManager.IsSessionBusy) return;

            if (hasPassword)
            {
                ShowPasswordPopup(sessionId, false);
            }
            else
            {
                Services.SessionManager.Instance.JoinSessionByIdAsync(sessionId, "");
            }
        }

        private void OnJoinByCodeClicked()
        {
            if (Services.SessionManager.IsSessionBusy) return;

            string joinCode = roomID_Input.text.Trim();
            if (string.IsNullOrEmpty(joinCode)) return;

            Services.SessionManager.Instance.JoinSessionByCodeAsync(joinCode, "");
        }

        private void ShowPasswordPopup(string target, bool isCode)
        {
            currentJoinTarget = target;
            isJoiningByCode = isCode;

            popupPassword_Input.text = "";
            passwordPopupPanel.SetActive(true);
        }

        private void OnPopupConfirmClicked()
        {
            if (Services.SessionManager.IsSessionBusy) return;

            string pass = popupPassword_Input.text.Trim();
            if (string.IsNullOrEmpty(pass)) return;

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
            if (Services.SessionManager.IsSessionBusy) return;

            string roomName = roomName_Input.text.Trim();
            string password = password_Input.text.Trim();
            if (string.IsNullOrEmpty(roomName)) return;

            Services.SessionManager.Instance.CreateSessionAsync(roomName, password);
        }

        private void HandleJoinSuccess(string roomName, string roomCode)
        {
            passwordPopupPanel.SetActive(false);
            if (floorPlane != null) floorPlane.SetActive(true);

            if (insideRoomName_Text != null) insideRoomName_Text.text = $"Phòng: {roomName}";
            if (insideRoomCode_Text != null) insideRoomCode_Text.text = $"Mã Code: {roomCode}";

            if (startGameBtn != null && NetworkManager.Singleton != null)
            {
                startGameBtn.gameObject.SetActive(NetworkManager.Singleton.IsHost);
            }

            SwitchPanel(insideRoomPanel);
        }

        private void HandleError(string errorMsg)
        {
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
        }
    }
}