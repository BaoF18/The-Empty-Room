using System;
using System.Collections;
using TER.Auth;
using TER.Player.Core;
using TER.Player.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TicketSystem
{
    /// <summary>
    /// Modal ticket presentation panel displaying the static lore hint, dynamic gift code,
    /// Copy Code button, Web Store SSO button, and server-synced 'My Ticket' viewer.
    /// Automatically builds a clean default overlay Canvas if custom UI references are unassigned.
    /// </summary>
    public class GiftTicketUI : MonoBehaviour
    {
        private enum StatusMessageTone
        {
            Neutral,
            Highlight,
            Error
        }

        private const float CopyFeedbackDurationSeconds = 1.5f;
        private const float SsoFallbackTimeoutSeconds = 8.0f;

        // Visual palette extracted directly from Home 1.unity's Multiplayer Login UI.
        private static readonly Color LoginHighlightYellow = new Color(1f, 0.92156863f, 0.015686275f, 1f);
        private static readonly Color LoginErrorRed = new Color(1f, 0.22f, 0.22f, 1f);
        private static readonly Color LoginNeutralText = new Color(0.92f, 0.92f, 0.92f, 1f);
        private static readonly Color LoginPlaceholderColor = new Color(1f, 1f, 1f, 0.5f);
        private static readonly Color LoginCaretColor = Color.white;
        private static readonly Color LoginSelectionColor = new Color(0.65882355f, 0.80784315f, 1f, 0.7529412f);

        [Header("Shared Ticket Settings (Auto-Loads From Resources If Empty)")]
        [SerializeField] private TicketSystemSettings sharedSettings;

        [Header("Custom UI References (Optional — Auto-Built If Empty)")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text staticHintText;
        [SerializeField] private TMP_Text codeText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Button copyCodeButton;
        [SerializeField] private TMP_Text copyCodeButtonLabel;
        [SerializeField] private Button openStoreButton;
        [SerializeField] private TMP_Text openStoreButtonLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text closeButtonLabel;

        [Header("Inline Quick Login (Optional — Auto-Built If Empty)")]
        [SerializeField] private GameObject loginFormRoot;
        [SerializeField] private TMP_InputField usernameOrEmailInput;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private Button submitLoginButton;
        [SerializeField] private TMP_Text submitLoginButtonLabel;

        [Header("Fallback Canvas")]
        [SerializeField] private bool createDefaultUiIfUnassigned = true;

        public static GiftTicketUI Instance { get; private set; }

        public bool IsOpen => _isOpen;

        private PlayerInputReader _inputReader;
        private bool _isOpen;
        private bool _acquiredInteractionLock;
        private CursorLockMode _cursorLockBeforeOpen = CursorLockMode.Locked;
        private bool _cursorVisibleBeforeOpen;
        private int _openedFrame = -1;
        private string _displayedCode = string.Empty;

        private Action _cancelPendingRequestAction;
        private Coroutine _activeSyncCoroutine;
        private TicketRequestHandle _activeSyncHandle;
        private Coroutine _copyFeedbackCoroutine;
        private Coroutine _ssoTimeoutCoroutine;
        private bool _isOpeningStore;

        private GameObject _codeBoxRoot;
        private Action _onInlineLoginSucceeded;
        private TicketRequestHandle _activeInlineLoginHandle;
        private bool _isInlineLoginSubmitting;
        private string _currentSubmitLoginLabel = "Đăng nhập & Nhận vé";

        /// <summary>
        /// Closes the currently open Gift Ticket panel (if any) and returns true.
        /// Used by <see cref="TER.TDKHOA.UI.SettingMenuController"/> to prevent Escape collisions.
        /// </summary>
        public static bool TryCloseOpenPanel()
        {
            if (Instance == null || !Instance._isOpen)
                return false;

            Instance.CancelPendingRequestAndClose();
            return true;
        }

        /// <summary>
        /// Resolves the active <see cref="GiftTicketUI"/> instance, attaching one to the player if needed.
        /// </summary>
        public static GiftTicketUI GetOrCreateForPlayer(GameObject player)
        {
            if (Instance != null)
                return Instance;

            if (player != null)
            {
                GiftTicketUI existingOnPlayer = player.GetComponent<GiftTicketUI>();
                if (existingOnPlayer != null)
                    return existingOnPlayer;

                return player.AddComponent<GiftTicketUI>();
            }

            return GetOrCreateStandalone();
        }

        /// <summary>
        /// Resolves the active <see cref="GiftTicketUI"/> instance, or creates a lightweight host object
        /// (useful in menus/lobbies where no Player GameObject is spawned).
        /// </summary>
        public static GiftTicketUI GetOrCreateStandalone()
        {
            if (Instance != null)
                return Instance;

            GiftTicketUI existingInScene = FindFirstObjectByType<GiftTicketUI>(FindObjectsInactive.Include);
            if (existingInScene != null)
                return existingInScene;

            GameObject host = new GameObject("GiftTicketUI_Host");
            return host.AddComponent<GiftTicketUI>();
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }

            _inputReader = GetComponent<PlayerInputReader>();

            if (panelRoot == null && createDefaultUiIfUnassigned)
            {
                BuildDefaultTicketCanvas();
            }

            BindButtons();
            SetPanelVisible(false);
        }

        private void OnEnable()
        {
            if (_inputReader != null)
            {
                _inputReader.OnCancelPressed += HandleCancelInputPressed;
            }

            PlayerInteractionLock.OnForceInterrupt += ForceCloseFromInterrupt;
        }

        private void OnDisable()
        {
            if (_inputReader != null)
            {
                _inputReader.OnCancelPressed -= HandleCancelInputPressed;
            }

            PlayerInteractionLock.OnForceInterrupt -= ForceCloseFromInterrupt;

            if (_isOpen)
            {
                CancelPendingRequestAndClose();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            CancelActiveSyncRequest();
            ResetInlineLoginState();

            if (_isOpen)
            {
                _cancelPendingRequestAction?.Invoke();
                _cancelPendingRequestAction = null;
                _isOpen = false;
                ReleaseInteractionLockAndCursor();
            }
        }

        public void ShowLoadingState(
            string title,
            string hint,
            Action onCancelRequested,
            string customStatusMessage = null)
        {
            CancelActiveSyncRequest();
            ResetInlineLoginState();
            _cancelPendingRequestAction = onCancelRequested;
            _displayedCode = string.Empty;

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay("ĐANG TẢI...");
            SetStatusMessage(string.IsNullOrWhiteSpace(customStatusMessage)
                ? "Đang kết nối máy chủ để xác thực vé của bạn. Nhấn ESC hoặc Hủy bất cứ lúc nào."
                : customStatusMessage);
            SetActionButtons(showCopy: false, showStore: false);
            SetCloseButtonLabel("Hủy");

            OpenPanel();
        }

        /// <summary>
        /// Displays an inline sign-in form directly inside the Ticket modal so Single-Player users
        /// can log in and immediately complete their ticket claim or sync without leaving the scene.
        /// </summary>
        public void ShowInlineLoginPrompt(
            string title,
            string hint,
            string promptMessage,
            string submitButtonLabel,
            Action onLoginSucceeded,
            Action onCancelled)
        {
            CancelActiveSyncRequest();
            ResetInlineLoginState();

            _onInlineLoginSucceeded = onLoginSucceeded;
            _cancelPendingRequestAction = onCancelled;
            _displayedCode = string.Empty;
            _currentSubmitLoginLabel = string.IsNullOrWhiteSpace(submitButtonLabel)
                ? "Đăng nhập & Tiếp tục"
                : submitButtonLabel;

            SetHeaderAndHint(title, hint);
            SetStatusMessage(string.IsNullOrWhiteSpace(promptMessage)
                ? "Đăng nhập tài khoản The Empty Room để nhận mã quà tặng vào tài khoản của bạn."
                : promptMessage);
            SetInlineLoginMode(true);
            SetInlineLoginInteractable(true, _currentSubmitLoginLabel);
            SetActionButtons(showCopy: false, showStore: false);
            SetCloseButtonLabel("Hủy");

            OpenPanel();
            FocusUsernameInput();
        }

        public void ShowClaimedCode(string title, string hint, string code, string statusMessage)
        {
            ResetInlineLoginState();
            _cancelPendingRequestAction = null;
            _displayedCode = code ?? string.Empty;

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay(_displayedCode);
            SetStatusMessage(
                string.IsNullOrWhiteSpace(statusMessage)
                    ? "Mã đã được lưu vào tài khoản của bạn. Hãy sao chép mã hoặc mở Web Store để đổi nhân vật."
                    : statusMessage,
                StatusMessageTone.Highlight);
            SetActionButtons(showCopy: !string.IsNullOrWhiteSpace(_displayedCode), showStore: true);
            SetCloseButtonLabel("Đóng");

            OpenPanel();
        }

        public void ShowAlreadyHoldingUnusedKey(
            string title,
            string hint,
            string existingCode,
            string warningMessage)
        {
            ResetInlineLoginState();
            _cancelPendingRequestAction = null;
            _displayedCode = existingCode ?? string.Empty;

            bool hasCode = !string.IsNullOrWhiteSpace(_displayedCode);

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay(hasCode ? _displayedCode : "ĐANG GIỮ MÃ CHƯA DÙNG");
            SetStatusMessage(
                string.IsNullOrWhiteSpace(warningMessage)
                    ? "Bạn đang giữ một mã quà tặng chưa sử dụng. Hãy đổi trên Web Store trước khi nhặt vé mới."
                    : warningMessage,
                StatusMessageTone.Highlight);
            SetActionButtons(showCopy: hasCode, showStore: true);
            SetCloseButtonLabel("Đóng");

            OpenPanel();
        }

        public void ShowOutOfStockWithFallbackReward(
            string title,
            string hint,
            string statusMessage,
            FallbackRewardGrantResult rewardResult)
        {
            ResetInlineLoginState();
            _cancelPendingRequestAction = null;
            _displayedCode = string.Empty;

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay("ĐÃ HẾT MÃ QUÀ TẶNG");

            string rewardSummary = BuildFallbackRewardSummary(rewardResult);
            string combinedMessage = string.IsNullOrWhiteSpace(statusMessage)
                ? rewardSummary
                : $"{statusMessage}\n{rewardSummary}";

            SetStatusMessage(combinedMessage, StatusMessageTone.Highlight);
            SetActionButtons(showCopy: false, showStore: false);
            SetCloseButtonLabel("Đóng");

            OpenPanel();
        }

        public void ShowRecoverableError(string title, string hint, string errorMessage)
        {
            ResetInlineLoginState();
            _cancelPendingRequestAction = null;
            _displayedCode = string.Empty;

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay("KHÔNG KHẢ DỤNG");
            SetStatusMessage(
                string.IsNullOrWhiteSpace(errorMessage)
                    ? "Không thể kết nối máy chủ. Tờ vé vẫn còn nguyên — hãy thử lại nhé."
                    : errorMessage,
                StatusMessageTone.Error);
            SetActionButtons(showCopy: false, showStore: false);
            SetCloseButtonLabel("Đóng");

            OpenPanel();
        }

        /// <summary>
        /// Opens the Gift Ticket viewer from Settings / Menu, verifies active unused key status
        /// against GET /api/tickets/my-key (or Mock), and falls back to locally cached code if offline.
        /// </summary>
        public void OpenAndSyncMyTicket(TicketSystemSettings settingsOverride = null)
        {
            TicketSystemSettings settings = ResolveSettings(settingsOverride);
            string title = settings.DefaultTicketTitle;
            string hint = settings.DefaultStaticHint;

            if (settings.UseMockApi || TicketAuthSessionResolver.IsAlreadySignedIn())
            {
                ExecuteActiveTicketSync(settings, title, hint);
                return;
            }

            EnsureAuthenticatedBeforeSyncingMyTicket(settings, title, hint);
        }

        private void EnsureAuthenticatedBeforeSyncingMyTicket(
            TicketSystemSettings settings,
            string title,
            string hint)
        {
            ShowLoadingState(
                title,
                hint,
                CancelActiveSyncRequest,
                "Đang kiểm tra phiên đăng nhập của bạn...");

            TicketRequestHandle restoreHandle = new TicketRequestHandle();
            _activeSyncHandle = restoreHandle;

            TicketAuthSessionResolver.TryRestoreSavedSessionIfAvailable(
                settings.AutoRestoreSavedSession,
                restoreHandle,
                onReady: () => ExecuteActiveTicketSync(settings, title, hint),
                onSignInRequired: reasonMessage =>
                {
                    if (restoreHandle.IsCancelled || !_isOpen)
                        return;

                    HandleUnauthenticatedMyTicketView(settings, title, hint, reasonMessage);
                });
        }

        private void HandleUnauthenticatedMyTicketView(
            TicketSystemSettings settings,
            string title,
            string hint,
            string reasonMessage)
        {
            string userId = TicketAuthSessionResolver.GetCurrentUserId();

            if (!settings.AllowInlineLoginWhenUnauthenticated)
            {
                string offlineNotice = string.IsNullOrWhiteSpace(reasonMessage)
                    ? "Hãy đăng nhập để đồng bộ vé quà tặng với máy chủ."
                    : reasonMessage;
                ShowOfflineOrLocalCachedTicket(userId, title, hint, offlineNotice);
                return;
            }

            string promptMessage = string.IsNullOrWhiteSpace(reasonMessage)
                ? "Đăng nhập tài khoản The Empty Room để xem và đồng bộ vé quà tặng của bạn."
                : reasonMessage;

            ShowInlineLoginPrompt(
                title,
                hint,
                promptMessage,
                submitButtonLabel: "Đăng nhập & Xem vé",
                onLoginSucceeded: () => ExecuteActiveTicketSync(settings, title, hint),
                onCancelled: CancelActiveSyncRequest);
        }

        private void ExecuteActiveTicketSync(
            TicketSystemSettings settings,
            string title,
            string hint)
        {
            ShowLoadingState(title, hint, CancelActiveSyncRequest);

            TicketRequestHandle syncHandle = new TicketRequestHandle();
            _activeSyncHandle = syncHandle;

            string userId = TicketAuthSessionResolver.GetCurrentUserId();
            ITicketGateway gateway = settings.CreateGateway(userId);
            string bearerToken = TicketAuthSessionResolver.GetBearerToken();

            _activeSyncCoroutine = StartCoroutine(
                gateway.FetchActiveTicketKey(
                    bearerToken,
                    syncHandle,
                    status => HandleActiveTicketSyncCompleted(status, userId, title, hint)));
        }

        /// <summary>
        /// Immediately displays the last locally saved code without making a network request.
        /// </summary>
        public void ShowSavedTicketForCurrentUser()
        {
            TicketSystemSettings settings = ResolveSettings();
            ShowOfflineOrLocalCachedTicket(
                TicketAuthSessionResolver.GetCurrentUserId(),
                settings.DefaultTicketTitle,
                settings.DefaultStaticHint,
                "Đang hiển thị mã quà tặng đã lưu gần nhất của bạn.");
        }

        public void CopyDisplayedCodeToClipboard()
        {
            if (string.IsNullOrWhiteSpace(_displayedCode))
                return;

            GUIUtility.systemCopyBuffer = _displayedCode;

            if (_copyFeedbackCoroutine != null)
            {
                StopCoroutine(_copyFeedbackCoroutine);
            }

            _copyFeedbackCoroutine = StartCoroutine(ShowCopyFeedbackRoutine());
        }

        public void OpenWebStoreWithSso()
        {
            if (_isOpeningStore)
                return;

            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                SetStatusMessage("Không có kết nối mạng. Hãy kết nối lại Wi-Fi trước khi mở Web Store.", StatusMessageTone.Error);
                return;
            }

            string targetUrl = BuildStoreTargetUrl();
            AuthManager auth = AuthManager.Instance;

            if (auth == null || !auth.IsLoggedIn || string.IsNullOrWhiteSpace(auth.Token))
            {
                Application.OpenURL(targetUrl);
                return;
            }

            _isOpeningStore = true;
            SetOpenStoreButtonState(interactable: false, label: "Đang mở Store...");

            bool hasCompleted = false;
            _ssoTimeoutCoroutine = StartCoroutine(SsoTimeoutFallbackRoutine(() =>
            {
                if (hasCompleted)
                    return;

                hasCompleted = true;
                FinishOpeningStore(targetUrl);
            }));

            auth.RequestStoreSsoCode(
                ssoCode =>
                {
                    if (hasCompleted)
                        return;

                    hasCompleted = true;
                    StopSsoTimeoutCoroutine();

                    string separator = targetUrl.Contains("?") ? "&" : "?";
                    string authenticatedUrl = $"{targetUrl}{separator}code={Uri.EscapeDataString(ssoCode)}";
                    FinishOpeningStore(authenticatedUrl);
                },
                errorMessage =>
                {
                    if (hasCompleted)
                        return;

                    hasCompleted = true;
                    StopSsoTimeoutCoroutine();
                    Debug.LogWarning($"[GiftTicketUI] SSO handoff failed ({errorMessage}). Opening store URL directly.");
                    FinishOpeningStore(targetUrl);
                });
        }

        public void CancelPendingRequestAndClose()
        {
            CancelActiveSyncRequest();

            Action cancelAction = _cancelPendingRequestAction;
            _cancelPendingRequestAction = null;
            cancelAction?.Invoke();

            ClosePanel();
        }

        private void HandleActiveTicketSyncCompleted(
            ActiveTicketStatus status,
            string userId,
            string title,
            string hint)
        {
            _activeSyncCoroutine = null;
            _activeSyncHandle = null;

            if (!_isOpen)
                return;

            if (status != null && status.RequestSucceeded)
            {
                if (status.HasUnusedKey)
                {
                    TicketStorage.SaveClaimedCodeForUser(userId, status.Code);
                    ShowClaimedCode(
                        title,
                        hint,
                        status.Code,
                        "Đã xác nhận mã quà tặng chưa sử dụng. Hãy sao chép mã hoặc mở Web Store để đổi nhân vật.");
                }
                else
                {
                    bool hadCachedCode = TicketStorage.TryLoadSavedCodeForUser(userId, out _);
                    TicketStorage.ClearSavedCodeForUser(userId);

                    // Refresh owned characters in case the player just redeemed their previous code on Web.
                    if (hadCachedCode && AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
                    {
                        AuthManager.Instance.RefreshOwnedItems();
                    }

                    string emptyMessage = hadCachedCode
                        ? "Mã quà tặng trước đó của bạn đã được đổi! Giờ bạn có thể săn vé quà tặng mới."
                        : "Bạn chưa có mã quà tặng nào chưa sử dụng. Hãy tiêu diệt các thực thể hiếm để tìm vé.";
                    ShowNoActiveTicketState(title, hint, emptyMessage);
                }

                return;
            }

            string offlineNotice = status != null && !string.IsNullOrWhiteSpace(status.Message)
                ? $"{status.Message} Đang hiển thị mã đã lưu gần nhất."
                : "Chế độ ngoại tuyến — đang hiển thị mã đã lưu gần nhất (chưa xác thực với máy chủ).";
            ShowOfflineOrLocalCachedTicket(userId, title, hint, offlineNotice);
        }

        private void ShowOfflineOrLocalCachedTicket(string userId, string title, string hint, string notice)
        {
            if (TicketStorage.TryLoadSavedCodeForUser(userId, out string savedCode))
            {
                ShowClaimedCode(title, hint, savedCode, notice);
                return;
            }

            ShowNoActiveTicketState(title, hint, "Bạn chưa có mã quà tặng nào được lưu trên máy.");
        }

        private void ShowNoActiveTicketState(string title, string hint, string message)
        {
            ResetInlineLoginState();
            _cancelPendingRequestAction = null;
            _displayedCode = string.Empty;

            SetInlineLoginMode(false);
            SetHeaderAndHint(title, hint);
            SetCodeDisplay("CHƯA CÓ VÉ HIỆU LỰC");
            SetStatusMessage(message);
            SetActionButtons(showCopy: false, showStore: true);
            SetCloseButtonLabel("Đóng");

            OpenPanel();
        }

        private void SubmitInlineLoginCredentials()
        {
            if (_isInlineLoginSubmitting)
                return;

            string usernameOrEmail = usernameOrEmailInput != null
                ? usernameOrEmailInput.text.Trim()
                : string.Empty;
            string password = passwordInput != null
                ? passwordInput.text
                : string.Empty;

            if (string.IsNullOrWhiteSpace(usernameOrEmail))
            {
                SetStatusMessage("Vui lòng nhập tên đăng nhập hoặc email.", StatusMessageTone.Error);
                FocusUsernameInput();
                return;
            }

            if (string.IsNullOrEmpty(password))
            {
                SetStatusMessage("Vui lòng nhập mật khẩu.", StatusMessageTone.Error);
                FocusPasswordInput();
                return;
            }

            _isInlineLoginSubmitting = true;
            _activeInlineLoginHandle?.Cancel();
            _activeInlineLoginHandle = new TicketRequestHandle();
            TicketRequestHandle loginHandle = _activeInlineLoginHandle;

            SetInlineLoginInteractable(false, "Đang đăng nhập...");
            SetStatusMessage("Đang đăng nhập vào tài khoản của bạn...");

            TicketAuthSessionResolver.SignInWithCredentials(
                usernameOrEmail,
                password,
                loginHandle,
                onSucceeded: () => HandleInlineLoginSucceeded(loginHandle),
                onFailed: errorMessage => HandleInlineLoginFailed(loginHandle, errorMessage));
        }

        private void HandleInlineLoginSucceeded(TicketRequestHandle loginHandle)
        {
            if (loginHandle.IsCancelled || !_isOpen)
                return;

            Action continueAction = _onInlineLoginSucceeded;
            ResetInlineLoginState();
            SetInlineLoginMode(false);
            continueAction?.Invoke();
        }

        private void HandleInlineLoginFailed(TicketRequestHandle loginHandle, string errorMessage)
        {
            if (loginHandle.IsCancelled || !_isOpen)
                return;

            _isInlineLoginSubmitting = false;
            _activeInlineLoginHandle = null;

            SetInlineLoginInteractable(true, _currentSubmitLoginLabel);
            SetStatusMessage(errorMessage, StatusMessageTone.Error);
            FocusPasswordInput();
        }

        private void ResetInlineLoginState()
        {
            _activeInlineLoginHandle?.Cancel();
            _activeInlineLoginHandle = null;
            _onInlineLoginSucceeded = null;
            _isInlineLoginSubmitting = false;

            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
            }
        }

        private void SetInlineLoginMode(bool visible)
        {
            if (_codeBoxRoot != null) _codeBoxRoot.SetActive(!visible);
            if (loginFormRoot != null) loginFormRoot.SetActive(visible);
            if (submitLoginButton != null) submitLoginButton.gameObject.SetActive(visible);
        }

        private void SetInlineLoginInteractable(bool interactable, string submitLabel)
        {
            if (usernameOrEmailInput != null) usernameOrEmailInput.interactable = interactable;
            if (passwordInput != null) passwordInput.interactable = interactable;
            if (submitLoginButton != null) submitLoginButton.interactable = interactable;
            if (submitLoginButtonLabel != null) submitLoginButtonLabel.text = submitLabel;
        }

        private void FocusUsernameInput()
        {
            if (usernameOrEmailInput == null || !usernameOrEmailInput.gameObject.activeInHierarchy)
                return;

            usernameOrEmailInput.Select();
            usernameOrEmailInput.ActivateInputField();
        }

        private void FocusPasswordInput()
        {
            if (passwordInput == null || !passwordInput.gameObject.activeInHierarchy)
                return;

            passwordInput.Select();
            passwordInput.ActivateInputField();
        }

        private void CancelActiveSyncRequest()
        {
            if (_activeSyncHandle != null)
            {
                _activeSyncHandle.Cancel();
                _activeSyncHandle = null;
            }

            if (_activeSyncCoroutine != null)
            {
                StopCoroutine(_activeSyncCoroutine);
                _activeSyncCoroutine = null;
            }
        }

        private void ForceCloseFromInterrupt()
        {
            if (!_isOpen)
                return;

            CancelPendingRequestAndClose();
        }

        private void HandleCancelInputPressed()
        {
            if (!_isOpen || Time.frameCount <= _openedFrame)
                return;

            PlayerInteractionLock.ConsumeEscape();
            CancelPendingRequestAndClose();
        }

        private void OpenPanel()
        {
            SetPanelVisible(true);

            if (_isOpen)
                return;

            _isOpen = true;
            _openedFrame = Time.frameCount;

            _cursorLockBeforeOpen = Cursor.lockState;
            _cursorVisibleBeforeOpen = Cursor.visible;

            if (!PlayerInteractionLock.IsBusy)
            {
                PlayerInteractionLock.SetBusy(true);
                _acquiredInteractionLock = true;
            }
            else
            {
                _acquiredInteractionLock = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ClosePanel()
        {
            if (!_isOpen)
                return;

            StopHelperCoroutines();
            ResetInlineLoginState();
            SetInlineLoginMode(false);
            _isOpeningStore = false;
            SetOpenStoreButtonState(interactable: true, label: "Mở Web Store");
            SetCopyButtonLabel("Sao chép mã");

            SetPanelVisible(false);
            _isOpen = false;
            ReleaseInteractionLockAndCursor();
        }

        private void ReleaseInteractionLockAndCursor()
        {
            if (_acquiredInteractionLock)
            {
                PlayerInteractionLock.SetBusy(false);
                _acquiredInteractionLock = false;
            }

            Cursor.lockState = _cursorLockBeforeOpen;
            Cursor.visible = _cursorVisibleBeforeOpen;
        }

        private void FinishOpeningStore(string urlToOpen)
        {
            _isOpeningStore = false;
            SetOpenStoreButtonState(interactable: true, label: "Mở Web Store");
            Application.OpenURL(urlToOpen);
        }

        private IEnumerator ShowCopyFeedbackRoutine()
        {
            SetCopyButtonLabel("Đã sao chép!");
            yield return new WaitForSecondsRealtime(CopyFeedbackDurationSeconds);
            SetCopyButtonLabel("Sao chép mã");
            _copyFeedbackCoroutine = null;
        }

        private IEnumerator SsoTimeoutFallbackRoutine(Action onTimedOut)
        {
            yield return new WaitForSecondsRealtime(SsoFallbackTimeoutSeconds);
            _ssoTimeoutCoroutine = null;
            onTimedOut?.Invoke();
        }

        private void StopHelperCoroutines()
        {
            if (_copyFeedbackCoroutine != null)
            {
                StopCoroutine(_copyFeedbackCoroutine);
                _copyFeedbackCoroutine = null;
            }

            StopSsoTimeoutCoroutine();
        }

        private void StopSsoTimeoutCoroutine()
        {
            if (_ssoTimeoutCoroutine != null)
            {
                StopCoroutine(_ssoTimeoutCoroutine);
                _ssoTimeoutCoroutine = null;
            }
        }

        private TicketSystemSettings ResolveSettings(TicketSystemSettings overrideSettings = null)
        {
            if (overrideSettings != null) return overrideSettings;
            if (sharedSettings != null) return sharedSettings;
            return TicketSystemSettings.LoadDefault();
        }

        private string BuildStoreTargetUrl()
        {
            string baseUrl = AuthConfig.WebsiteUrl.TrimEnd('/');
            string redeemPath = ResolveSettings().StoreRedeemPath;
            if (string.IsNullOrWhiteSpace(redeemPath))
                return baseUrl;

            string trimmedPath = redeemPath.Trim();
            return trimmedPath.StartsWith("/") ? baseUrl + trimmedPath : $"{baseUrl}/{trimmedPath}";
        }

        private static string BuildFallbackRewardSummary(FallbackRewardGrantResult rewardResult)
        {
            if (!rewardResult.WasGranted)
                return "Chưa cấu hình vật phẩm thưởng dự phòng trong danh sách.";

            if (rewardResult.WasAddedToInventory)
                return $"Phần quà tiếp tế: {rewardResult.DisplayName} (đã thêm vào túi đồ).";

            return $"Phần quà tiếp tế: {rewardResult.DisplayName} (túi đồ đã đầy — đã thả ngay dưới chân bạn!).";
        }

        private void BindButtons()
        {
            if (copyCodeButton != null)
            {
                copyCodeButton.onClick.RemoveListener(CopyDisplayedCodeToClipboard);
                copyCodeButton.onClick.AddListener(CopyDisplayedCodeToClipboard);
            }

            if (openStoreButton != null)
            {
                openStoreButton.onClick.RemoveListener(OpenWebStoreWithSso);
                openStoreButton.onClick.AddListener(OpenWebStoreWithSso);
            }

            if (submitLoginButton != null)
            {
                submitLoginButton.onClick.RemoveListener(SubmitInlineLoginCredentials);
                submitLoginButton.onClick.AddListener(SubmitInlineLoginCredentials);
            }

            if (usernameOrEmailInput != null)
            {
                usernameOrEmailInput.onSubmit.RemoveListener(HandleUsernameInputSubmitted);
                usernameOrEmailInput.onSubmit.AddListener(HandleUsernameInputSubmitted);
            }

            if (passwordInput != null)
            {
                passwordInput.onSubmit.RemoveListener(HandlePasswordInputSubmitted);
                passwordInput.onSubmit.AddListener(HandlePasswordInputSubmitted);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(CancelPendingRequestAndClose);
                closeButton.onClick.AddListener(CancelPendingRequestAndClose);
            }
        }

        private void HandleUsernameInputSubmitted(string _)
        {
            FocusPasswordInput();
        }

        private void HandlePasswordInputSubmitted(string _)
        {
            SubmitInlineLoginCredentials();
        }

        private void SetHeaderAndHint(string title, string hint)
        {
            if (titleText != null) titleText.text = title ?? string.Empty;
            if (staticHintText != null) staticHintText.text = hint ?? string.Empty;
        }

        private void SetCodeDisplay(string code)
        {
            if (codeText != null) codeText.text = code ?? string.Empty;
        }

        private void SetStatusMessage(string message, StatusMessageTone tone = StatusMessageTone.Neutral)
        {
            if (statusText == null)
                return;

            statusText.text = message ?? string.Empty;
            statusText.color = ResolveStatusToneColor(tone);
        }

        private static Color ResolveStatusToneColor(StatusMessageTone tone)
        {
            switch (tone)
            {
                case StatusMessageTone.Error:
                    return LoginErrorRed;
                case StatusMessageTone.Highlight:
                    return LoginHighlightYellow;
                default:
                    return LoginNeutralText;
            }
        }

        private void SetActionButtons(bool showCopy, bool showStore)
        {
            if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(showCopy);
            if (openStoreButton != null) openStoreButton.gameObject.SetActive(showStore);
        }

        private void SetCopyButtonLabel(string label)
        {
            if (copyCodeButtonLabel != null) copyCodeButtonLabel.text = label;
        }

        private void SetOpenStoreButtonState(bool interactable, string label)
        {
            if (openStoreButton != null) openStoreButton.interactable = interactable;
            if (openStoreButtonLabel != null) openStoreButtonLabel.text = label;
        }

        private void SetCloseButtonLabel(string label)
        {
            if (closeButtonLabel != null) closeButtonLabel.text = label;
        }

        private void SetPanelVisible(bool visible)
        {
            if (panelRoot != null) panelRoot.SetActive(visible);
        }

        private void BuildDefaultTicketCanvas()
        {
            TicketSystemSettings theme = ResolveSettings();

            GameObject canvasObject = new GameObject("GiftTicketCanvas");
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            Transform rootTransform = BuildMultiplayerStyledBackdrop(canvasObject.transform, theme);
            BuildTitleBanner(rootTransform, theme);

            Transform contentColumn = BuildCenteredContentColumn(rootTransform);
            staticHintText = CreateTmpLabel(
                contentColumn,
                "StaticHintText",
                21f,
                FontStyles.Normal,
                new Color(0.88f, 0.88f, 0.88f, 0.95f),
                740f,
                74f);

            BuildFolderCodeBox(contentColumn, theme);
            BuildInlineLoginForm(contentColumn, theme);

            statusText = CreateTmpLabel(
                contentColumn,
                "StatusText",
                20f,
                FontStyles.Bold,
                LoginNeutralText,
                680f,
                66f);

            submitLoginButton = CreateLoginStyledButton(
                contentColumn,
                "SubmitLoginButton",
                _currentSubmitLoginLabel,
                theme.PrimaryButtonSprite,
                556f,
                70f,
                26f,
                highlightYellow: false,
                out submitLoginButtonLabel);
            submitLoginButton.gameObject.SetActive(false);

            copyCodeButton = CreateLoginStyledButton(
                contentColumn,
                "CopyCodeButton",
                "Sao chép mã",
                theme.PrimaryButtonSprite,
                556f,
                70f,
                26f,
                highlightYellow: false,
                out copyCodeButtonLabel);

            openStoreButton = CreateLoginStyledButton(
                contentColumn,
                "OpenStoreButton",
                "Mở Web Store",
                theme.PrimaryButtonSprite,
                442f,
                52f,
                24f,
                highlightYellow: true,
                out openStoreButtonLabel);

            closeButton = CreateLoginStyledButton(
                contentColumn,
                "CloseButton",
                "Đóng",
                theme.SecondaryButtonSprite,
                330f,
                46f,
                24f,
                highlightYellow: true,
                out closeButtonLabel);
        }

        private Transform BuildMultiplayerStyledBackdrop(Transform canvasTransform, TicketSystemSettings theme)
        {
            GameObject backdrop = CreateUiObject("TicketPanelBackdrop", canvasTransform);
            Image backdropImage = backdrop.AddComponent<Image>();

            if (theme.PanelBackgroundSprite != null)
            {
                backdropImage.sprite = theme.PanelBackgroundSprite;
                backdropImage.type = Image.Type.Simple;
                backdropImage.color = Color.white;
            }
            else
            {
                backdropImage.color = new Color(0.08f, 0.08f, 0.09f, 0.96f);
            }

            StretchRect(backdrop.GetComponent<RectTransform>());
            panelRoot = backdrop;
            return backdrop.transform;
        }

        private void BuildTitleBanner(Transform parent, TicketSystemSettings theme)
        {
            GameObject banner = CreateUiObject("TitleBanner", parent);
            RectTransform bannerRect = banner.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0.5f, 0.5f);
            bannerRect.anchorMax = new Vector2(0.5f, 0.5f);
            bannerRect.anchoredPosition = new Vector2(0f, 395f);
            bannerRect.sizeDelta = new Vector2(1332f, 168f);

            Image bannerImage = banner.AddComponent<Image>();
            if (theme.HeaderBannerSprite != null)
            {
                bannerImage.sprite = theme.HeaderBannerSprite;
                bannerImage.type = Image.Type.Simple;
                bannerImage.color = Color.white;
            }
            else
            {
                bannerImage.color = new Color(0f, 0f, 0f, 0.85f);
            }

            titleText = CreateTmpLabel(banner.transform, "TitleText", 44f, FontStyles.Normal, Color.white, 920f, 105f);
            titleText.rectTransform.anchoredPosition = Vector2.zero;
        }

        private static Transform BuildCenteredContentColumn(Transform parent)
        {
            GameObject column = CreateUiObject("ContentColumn", parent);
            RectTransform columnRect = column.GetComponent<RectTransform>();
            columnRect.anchorMin = new Vector2(0.5f, 0.5f);
            columnRect.anchorMax = new Vector2(0.5f, 0.5f);
            columnRect.pivot = new Vector2(0.5f, 1f);
            columnRect.anchoredPosition = new Vector2(0f, 290f);
            columnRect.sizeDelta = new Vector2(760f, 760f);

            VerticalLayoutGroup layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            return column.transform;
        }

        private void BuildFolderCodeBox(Transform parent, TicketSystemSettings theme)
        {
            GameObject codeBox = CreateUiObject("CodeBox", parent);
            codeBox.GetComponent<RectTransform>().sizeDelta = new Vector2(560f, 118f);
            ApplyFolderBoxVisual(codeBox, theme.FolderFieldSprite);
            _codeBoxRoot = codeBox;

            // Allow clicking anywhere on the code box as a quick copy shortcut.
            Button codeBoxCopyShortcut = codeBox.AddComponent<Button>();
            codeBoxCopyShortcut.transition = Selectable.Transition.None;
            codeBoxCopyShortcut.onClick.AddListener(CopyDisplayedCodeToClipboard);

            CreateFolderTabHeaderLabel(codeBox.transform, "MÃ QUÀ TẶNG", 26f);

            GameObject valueArea = CreateUiObject("CodeValueArea", codeBox.transform);
            RectTransform valueAreaRect = valueArea.GetComponent<RectTransform>();
            valueAreaRect.anchorMin = Vector2.zero;
            valueAreaRect.anchorMax = Vector2.one;
            valueAreaRect.offsetMin = new Vector2(18f, 8f);
            valueAreaRect.offsetMax = new Vector2(-18f, -46f);

            codeText = CreateTmpLabel(valueArea.transform, "CodeText", 34f, FontStyles.Bold, Color.white, 520f, 64f);
            StretchRect(codeText.rectTransform);
        }

        private void BuildInlineLoginForm(Transform parent, TicketSystemSettings theme)
        {
            loginFormRoot = CreateUiObject("InlineLoginForm", parent);
            loginFormRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(560f, 256f);

            VerticalLayoutGroup formLayout = loginFormRoot.AddComponent<VerticalLayoutGroup>();
            formLayout.spacing = 20f;
            formLayout.childAlignment = TextAnchor.UpperCenter;
            formLayout.childControlWidth = false;
            formLayout.childControlHeight = false;
            formLayout.childForceExpandWidth = false;
            formLayout.childForceExpandHeight = false;

            usernameOrEmailInput = CreateFolderTabInputField(
                loginFormRoot.transform,
                "UsernameOrEmailInput",
                "Tài khoản",
                "Nhập tài khoản hoặc email...",
                TMP_InputField.ContentType.Standard,
                theme.FolderFieldSprite);

            passwordInput = CreateFolderTabInputField(
                loginFormRoot.transform,
                "PasswordInput",
                "Mật khẩu",
                "Nhập mật khẩu...",
                TMP_InputField.ContentType.Password,
                theme.FolderFieldSprite);

            ConfigureInputFieldNavigation(usernameOrEmailInput, passwordInput);
            loginFormRoot.SetActive(false);
        }

        private static TMP_InputField CreateFolderTabInputField(
            Transform parent,
            string objectName,
            string tabHeaderLabel,
            string placeholderText,
            TMP_InputField.ContentType contentType,
            Sprite folderSprite)
        {
            GameObject inputObject = CreateUiObject(objectName, parent);
            inputObject.GetComponent<RectTransform>().sizeDelta = new Vector2(560f, 118f);
            Image background = ApplyFolderBoxVisual(inputObject, folderSprite);

            CreateFolderTabHeaderLabel(inputObject.transform, tabHeaderLabel, 28f);

            GameObject textArea = CreateUiObject("Text Area", inputObject.transform);
            RectTransform textAreaRect = textArea.GetComponent<RectTransform>();
            textAreaRect.anchorMin = Vector2.zero;
            textAreaRect.anchorMax = Vector2.one;
            textAreaRect.offsetMin = new Vector2(18f, 10f);
            textAreaRect.offsetMax = new Vector2(-18f, -48f);
            textArea.AddComponent<RectMask2D>();

            GameObject placeholderObj = CreateUiObject("Placeholder", textArea.transform);
            TextMeshProUGUI placeholderLabel = placeholderObj.AddComponent<TextMeshProUGUI>();
            placeholderLabel.text = placeholderText;
            placeholderLabel.fontSize = 26f;
            placeholderLabel.fontStyle = FontStyles.Italic;
            placeholderLabel.color = LoginPlaceholderColor;
            placeholderLabel.alignment = TextAlignmentOptions.MidlineLeft;
            placeholderLabel.textWrappingMode = TextWrappingModes.NoWrap;
            StretchRect(placeholderLabel.rectTransform);

            GameObject textObj = CreateUiObject("Text", textArea.transform);
            TextMeshProUGUI valueLabel = textObj.AddComponent<TextMeshProUGUI>();
            valueLabel.fontSize = 26f;
            valueLabel.fontStyle = FontStyles.Normal;
            valueLabel.color = Color.white;
            valueLabel.alignment = TextAlignmentOptions.MidlineLeft;
            valueLabel.textWrappingMode = TextWrappingModes.NoWrap;
            StretchRect(valueLabel.rectTransform);

            TMP_InputField inputField = inputObject.AddComponent<TMP_InputField>();
            inputField.textViewport = textAreaRect;
            inputField.textComponent = valueLabel;
            inputField.placeholder = placeholderLabel;
            inputField.contentType = contentType;
            inputField.lineType = TMP_InputField.LineType.SingleLine;
            inputField.caretColor = LoginCaretColor;
            inputField.selectionColor = LoginSelectionColor;
            inputField.targetGraphic = background;

            return inputField;
        }

        private static Image ApplyFolderBoxVisual(GameObject targetObject, Sprite folderSprite)
        {
            Image image = targetObject.AddComponent<Image>();
            if (folderSprite != null)
            {
                image.sprite = folderSprite;
                image.type = Image.Type.Simple;
                image.color = Color.white;
            }
            else
            {
                image.color = new Color(0.18f, 0.18f, 0.19f, 0.96f);
            }

            return image;
        }

        private static void CreateFolderTabHeaderLabel(Transform parent, string labelText, float fontSize)
        {
            GameObject headerObj = CreateUiObject("Header", parent);
            TextMeshProUGUI headerLabel = headerObj.AddComponent<TextMeshProUGUI>();
            headerLabel.text = labelText;
            headerLabel.fontSize = fontSize;
            headerLabel.fontStyle = FontStyles.Normal;
            headerLabel.color = Color.white;
            headerLabel.alignment = TextAlignmentOptions.MidlineLeft;
            headerLabel.textWrappingMode = TextWrappingModes.NoWrap;
            headerLabel.raycastTarget = false;

            RectTransform rect = headerLabel.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(-146f, 38f);
            rect.sizeDelta = new Vector2(246f, 40f);
        }

        private static Button CreateLoginStyledButton(
            Transform parent,
            string objectName,
            string labelText,
            Sprite buttonSprite,
            float width,
            float height,
            float fontSize,
            bool highlightYellow,
            out TMP_Text labelComponent)
        {
            GameObject buttonObject = CreateUiObject(objectName, parent);
            buttonObject.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height);

            Image image = buttonObject.AddComponent<Image>();
            if (buttonSprite != null)
            {
                image.sprite = buttonSprite;
                image.type = Image.Type.Simple;
                image.color = Color.white;
            }
            else
            {
                image.color = highlightYellow
                    ? new Color(0.28f, 0.28f, 0.30f, 1f)
                    : new Color(0.06f, 0.06f, 0.06f, 1f);
            }

            Button button = buttonObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = highlightYellow
                ? LoginHighlightYellow
                : new Color(0.9607843f, 0.9607843f, 0.9607843f, 1f);
            colors.pressedColor = new Color(0.78431374f, 0.78431374f, 0.78431374f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(0.78431374f, 0.78431374f, 0.78431374f, 0.5019608f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.1f;
            button.colors = colors;

            labelComponent = CreateTmpLabel(buttonObject.transform, "Text (TMP)", fontSize, FontStyles.Normal, Color.white, width, height);
            StretchRect(labelComponent.rectTransform);
            labelComponent.text = labelText;

            return button;
        }

        private static void ConfigureInputFieldNavigation(TMP_InputField firstInput, TMP_InputField secondInput)
        {
            if (firstInput == null || secondInput == null)
                return;

            Navigation firstNav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnDown = secondInput
            };
            firstInput.navigation = firstNav;

            Navigation secondNav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = firstInput
            };
            secondInput.navigation = secondNav;
        }

        private static GameObject CreateUiObject(string objectName, Transform parent)
        {
            GameObject uiObject = new GameObject(objectName, typeof(RectTransform));
            uiObject.transform.SetParent(parent, false);
            return uiObject;
        }

        private static TMP_Text CreateTmpLabel(
            Transform parent,
            string objectName,
            float fontSize,
            FontStyles fontStyle,
            Color textColor,
            float width,
            float height)
        {
            GameObject obj = CreateUiObject(objectName, parent);
            TextMeshProUGUI label = obj.AddComponent<TextMeshProUGUI>();
            label.fontSize = fontSize;
            label.fontStyle = fontStyle;
            label.color = textColor;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.sizeDelta = new Vector2(width, height);
            return label;
        }

        private static void StretchRect(RectTransform rectTransform)
        {
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }
    }
}
