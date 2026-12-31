using System;
using TER.Auth;
using TER.Player.Character;
using TER.SaveSystem;
using TER.Services;
using TER.Social;
using TER.UI.Effects;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Persistent DontDestroyOnLoad overlay controller that displays the exact CharSelect room-invite
    /// Popup across all 4 whitelisted screens without duplication:
    /// 1) CharSelect -> CanvasMain
    /// 2) CharSelect -> CanvasChar
    /// 3) Multiplayer 1 -> LobbyPanel
    /// 4) Multiplayer 1 -> CreateRoomPanel
    /// Automatically hides/dismisses on InsideRoomPanel, Gameplay scenes, Home 1, Logout, or busy states.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomInvitePopupUI : MonoBehaviour
    {
        private const string CharSelectSceneName = "CharSelect";
        private const string DefaultMultiplayerSceneName = "Multiplayer 1";
        private const int OverlayCanvasSortingOrder = 90;

        private static RoomInvitePopupUI _instance;
        private static bool _isQuitting;

        public static RoomInvitePopupUI Instance
        {
            get
            {
                if (_instance == null && !_isQuitting)
                {
                    _instance = FindFirstObjectByType<RoomInvitePopupUI>();
                    if (_instance == null)
                    {
                        GameObject go = new GameObject("RoomInvitePopupUI");
                        _instance = go.AddComponent<RoomInvitePopupUI>();
                    }
                }

                return _instance;
            }
        }

        private Canvas _overlayCanvas;
        private RectTransform _overlayRoot;
        private AudioSource _persistentAudioSource;

        private GameObject _popupWrapper;
        private GameObject _popupRoot;
        private TMP_Text _playerNameText;
        private Image _timeBarImage;
        private Button _acceptButton;
        private Button _declineButton;
        private string _multiplayerSceneName = DefaultMultiplayerSceneName;

        private bool _hasAdoptedArtistTemplate;
        private bool _isAccepting;
        private RoomInviteDto _displayedInvite;
        private string _displayedInviteId;

        // Cached per-scene references (re-resolved cleanly on sceneLoaded).
        private string _cachedSceneName = string.Empty;
        private GameObject _charSelectCanvasMain;
        private GameObject _charSelectCanvasChar;
        private MultiplayerUIManager _multiplayerUI;
        private bool _wasAllowedOnLastCheck;
        private bool _authHooked;
        private bool _inviteHooked;

        public bool HasAdoptedArtistTemplate => _hasAdoptedArtistTemplate && _popupRoot != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnDomainReload()
        {
            _isQuitting = false;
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
            EnsureOverlayCanvas();
            RefreshSceneReferences(SceneManager.GetActiveScene());
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            TryHookManagers();
        }

        private void Start()
        {
            TryHookManagers();
            EvaluateAndSyncVisibility(forceRetriggerAnimation: false);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnhookManagers();
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            UnhookManagers();
            UnbindButtons();
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void Update()
        {
            if (!_inviteHooked || !_authHooked)
            {
                TryHookManagers();
            }

            EvaluateAndSyncVisibility(forceRetriggerAnimation: false);

            if (_displayedInvite != null && _popupRoot != null && _popupRoot.activeSelf)
            {
                if (_displayedInvite.IsExpired)
                {
                    HidePopupVisual(clearDisplayedRef: true);
                }
                else if (_timeBarImage != null)
                {
                    _timeBarImage.fillAmount = _displayedInvite.NormalizedRemaining;
                }
            }
        }

        // =====================================================================
        // TEMPLATE ADOPTION (PRESERVES 100% OF CHARSELECT ARTIST POPUP DESIGN)
        // =====================================================================
        public void AdoptCharSelectPopupTemplate(
            Transform sourceWrapper,
            GameObject sourcePopup,
            TMP_Text sourcePlayerName,
            Image sourceTimeBar,
            string targetMultiplayerScene)
        {
            if (!string.IsNullOrWhiteSpace(targetMultiplayerScene))
            {
                _multiplayerSceneName = targetMultiplayerScene.Trim();
            }

            if (sourcePopup == null)
            {
                return;
            }

            EnsureOverlayCanvas();

            // If we already adopted the original CharSelect popup once, disable any fresh scene copy to prevent duplicates.
            if (HasAdoptedArtistTemplate)
            {
                if (sourcePopup != _popupRoot)
                {
                    sourcePopup.SetActive(false);
                }

                RefreshSceneReferences(SceneManager.GetActiveScene());
                EvaluateAndSyncVisibility(forceRetriggerAnimation: false);
                return;
            }

            // Remove fallback popup if it was created earlier (e.g. Editor launched directly into Multiplayer 1).
            if (_popupWrapper != null)
            {
                UnbindButtons();
                Destroy(_popupWrapper);
                _popupWrapper = null;
                _popupRoot = null;
            }

            // Create a matching wrapper RectTransform so Popup's exact anchor/position inside PanelBottomCenter is preserved 1:1.
            GameObject wrapperGo = new GameObject("RoomInvitePopupContainer", typeof(RectTransform));
            wrapperGo.layer = 5;
            RectTransform wrapperRect = wrapperGo.GetComponent<RectTransform>();
            wrapperRect.SetParent(_overlayRoot, false);
            CopyRectTransformLayout(sourceWrapper as RectTransform, wrapperRect);

            sourcePopup.SetActive(false);
            sourcePopup.transform.SetParent(wrapperRect, false);

            _popupWrapper = wrapperGo;
            _popupRoot = sourcePopup;
            _playerNameText = sourcePlayerName != null
                ? sourcePlayerName
                : _popupRoot.transform.Find("PlayerName")?.GetComponent<TMP_Text>();
            _timeBarImage = sourceTimeBar != null
                ? sourceTimeBar
                : _popupRoot.transform.Find("TimeBar")?.GetComponent<Image>();

            RebindPopupEffectsAudio(_popupRoot);
            ResolveAndBindButtons(_popupRoot.transform);
            _hasAdoptedArtistTemplate = true;

            RefreshSceneReferences(SceneManager.GetActiveScene());
            EvaluateAndSyncVisibility(forceRetriggerAnimation: false);
        }

        private static void CopyRectTransformLayout(RectTransform source, RectTransform destination)
        {
            if (destination == null)
            {
                return;
            }

            if (source != null)
            {
                destination.anchorMin = source.anchorMin;
                destination.anchorMax = source.anchorMax;
                destination.pivot = source.pivot;
                destination.anchoredPosition = source.anchoredPosition;
                destination.sizeDelta = source.sizeDelta;
                destination.localScale = Vector3.one;
                destination.localRotation = Quaternion.identity;
            }
            else
            {
                destination.anchorMin = new Vector2(0.5f, 0f);
                destination.anchorMax = new Vector2(0.5f, 0f);
                destination.pivot = new Vector2(0.5f, 0.5f);
                destination.anchoredPosition = new Vector2(0f, 562.84f);
                destination.sizeDelta = new Vector2(1765.8f, 1080f);
                destination.localScale = Vector3.one;
                destination.localRotation = Quaternion.identity;
            }
        }

        private void RebindPopupEffectsAudio(GameObject root)
        {
            if (root == null || _persistentAudioSource == null)
            {
                return;
            }

            UIButtonEffects[] effectHosts = root.GetComponentsInChildren<UIButtonEffects>(true);
            for (int i = 0; i < effectHosts.Length; i++)
            {
                UIButtonEffects host = effectHosts[i];
                if (host == null || host.Effects == null)
                {
                    continue;
                }

                for (int j = 0; j < host.Effects.Count; j++)
                {
                    host.Effects[j]?.RebindAudioSource(_persistentAudioSource);
                }
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (_overlayCanvas != null && _overlayRoot != null)
            {
                return;
            }

            GameObject canvasGo = new GameObject("RoomInviteOverlayCanvas", typeof(RectTransform));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(transform, false);

            _overlayCanvas = canvasGo.AddComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = OverlayCanvasSortingOrder;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.8f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _overlayRoot = canvasGo.GetComponent<RectTransform>();

            _persistentAudioSource = gameObject.GetComponent<AudioSource>();
            if (_persistentAudioSource == null)
            {
                _persistentAudioSource = gameObject.AddComponent<AudioSource>();
                _persistentAudioSource.playOnAwake = false;
                _persistentAudioSource.spatialBlend = 0f;
            }
        }

        /// <summary>
        /// Fallback popup constructed only when entering Multiplayer 1 directly in Editor without visiting CharSelect first.
        /// Automatically replaced by the exact CharSelect artist template if CharSelect is later loaded.
        /// </summary>
        private void EnsurePopupVisualReady()
        {
            EnsureOverlayCanvas();
            if (_popupRoot != null)
            {
                return;
            }

            GameObject wrapperGo = new GameObject("RoomInvitePopupFallbackContainer", typeof(RectTransform));
            wrapperGo.layer = 5;
            RectTransform wrapperRect = wrapperGo.GetComponent<RectTransform>();
            wrapperRect.SetParent(_overlayRoot, false);
            CopyRectTransformLayout(null, wrapperRect);

            GameObject popupGo = new GameObject("Popup", typeof(RectTransform));
            popupGo.layer = 5;
            RectTransform popupRect = popupGo.GetComponent<RectTransform>();
            popupRect.SetParent(wrapperRect, false);
            popupRect.anchorMin = new Vector2(0.5f, 0.5f);
            popupRect.anchorMax = new Vector2(0.5f, 0.5f);
            popupRect.pivot = new Vector2(0.5f, 0.5f);
            popupRect.anchoredPosition = new Vector2(0f, -493f);
            popupRect.sizeDelta = new Vector2(552.3745f, 89.0927f);

            Image bg = popupGo.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.09f, 0.11f, 0.94f);

            TMP_FontAsset font = TMP_Settings.defaultFontAsset
                ?? Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

            // Yellow inviter name
            GameObject nameObj = new GameObject("PlayerName", typeof(RectTransform));
            nameObj.layer = 5;
            RectTransform nameRect = nameObj.GetComponent<RectTransform>();
            nameRect.SetParent(popupRect, false);
            nameRect.anchorMin = new Vector2(0.05f, 0.52f);
            nameRect.anchorMax = new Vector2(0.72f, 0.92f);
            nameRect.offsetMin = Vector2.zero;
            nameRect.offsetMax = Vector2.zero;
            TMP_Text nameTmp = nameObj.AddComponent<TextMeshProUGUI>();
            if (font != null) nameTmp.font = font;
            nameTmp.fontSize = 24f;
            nameTmp.fontStyle = FontStyles.Bold;
            nameTmp.color = new Color(0.99f, 0.80f, 0.24f, 1f);
            nameTmp.alignment = TextAlignmentOptions.MidlineLeft;
            nameTmp.raycastTarget = false;

            // Subtitle
            GameObject subObj = new GameObject("Subtitle", typeof(RectTransform));
            subObj.layer = 5;
            RectTransform subRect = subObj.GetComponent<RectTransform>();
            subRect.SetParent(popupRect, false);
            subRect.anchorMin = new Vector2(0.05f, 0.14f);
            subRect.anchorMax = new Vector2(0.72f, 0.52f);
            subRect.offsetMin = Vector2.zero;
            subRect.offsetMax = Vector2.zero;
            TMP_Text subTmp = subObj.AddComponent<TextMeshProUGUI>();
            if (font != null) subTmp.font = font;
            subTmp.fontSize = 18f;
            subTmp.color = Color.white;
            subTmp.alignment = TextAlignmentOptions.MidlineLeft;
            subTmp.text = "Mời bạn tham gia phòng";
            subTmp.raycastTarget = false;

            // Accept (Green Check) & Decline (Red X)
            CreateFallbackActionButton(popupRect, "Yes", "✓", new Color(0.16f, 0.68f, 0.36f, 1f), new Vector2(0.75f, 0.22f), new Vector2(0.85f, 0.84f), font);
            CreateFallbackActionButton(popupRect, "No", "✕", new Color(0.80f, 0.22f, 0.22f, 1f), new Vector2(0.87f, 0.22f), new Vector2(0.97f, 0.84f), font);

            // TimeBar
            GameObject barObj = new GameObject("TimeBar", typeof(RectTransform));
            barObj.layer = 5;
            RectTransform barRect = barObj.GetComponent<RectTransform>();
            barRect.SetParent(popupRect, false);
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(1f, 0.08f);
            barRect.offsetMin = Vector2.zero;
            barRect.offsetMax = Vector2.zero;
            Image barImg = barObj.AddComponent<Image>();
            barImg.color = new Color(0.99f, 0.80f, 0.24f, 1f);
            barImg.type = Image.Type.Filled;
            barImg.fillMethod = Image.FillMethod.Horizontal;
            barImg.fillOrigin = 0;
            barImg.fillAmount = 1f;
            barImg.raycastTarget = false;

            popupGo.SetActive(false);

            _popupWrapper = wrapperGo;
            _popupRoot = popupGo;
            _playerNameText = nameTmp;
            _timeBarImage = barImg;
            ResolveAndBindButtons(popupRect);
        }

        private static void CreateFallbackActionButton(
            RectTransform parent,
            string name,
            string label,
            Color bgColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            TMP_FontAsset font)
        {
            GameObject btnGo = new GameObject(name, typeof(RectTransform));
            btnGo.layer = 5;
            RectTransform rect = btnGo.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image img = btnGo.AddComponent<Image>();
            img.color = bgColor;
            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = img;

            GameObject txtGo = new GameObject("Label", typeof(RectTransform));
            txtGo.layer = 5;
            RectTransform txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.SetParent(rect, false);
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;

            TMP_Text tmp = txtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = 24f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.text = label;
            tmp.raycastTarget = false;
        }

        private void ResolveAndBindButtons(Transform popupTransform)
        {
            UnbindButtons();
            if (popupTransform == null)
            {
                return;
            }

            _acceptButton = EnsureButton(popupTransform.Find("Yes"));
            _declineButton = EnsureButton(popupTransform.Find("No"));

            if (_acceptButton != null)
            {
                _acceptButton.onClick.RemoveAllListeners();
                _acceptButton.onClick.AddListener(OnAcceptClicked);
            }

            if (_declineButton != null)
            {
                _declineButton.onClick.RemoveAllListeners();
                _declineButton.onClick.AddListener(OnDeclineClicked);
            }
        }

        private void UnbindButtons()
        {
            if (_acceptButton != null)
            {
                _acceptButton.onClick.RemoveListener(OnAcceptClicked);
                _acceptButton = null;
            }

            if (_declineButton != null)
            {
                _declineButton.onClick.RemoveListener(OnDeclineClicked);
                _declineButton = null;
            }
        }

        private static Button EnsureButton(Transform tf)
        {
            if (tf == null)
            {
                return null;
            }

            Button btn = tf.GetComponent<Button>();
            if (btn == null)
            {
                btn = tf.gameObject.AddComponent<Button>();
                btn.targetGraphic = tf.GetComponent<Graphic>();
                btn.transition = Selectable.Transition.None; // Preserves existing UIButtonEffects animations.
            }

            return btn;
        }

        // =====================================================================
        // STRICT 4-SCREEN WHITELIST VISIBILITY EVALUATOR
        // =====================================================================
        /// <summary>
        /// Evaluates whether the room-invite popup is permitted to be visible on the active screen.
        /// Whitelist:
        ///   1) CharSelect -> CanvasMain
        ///   2) CharSelect -> CanvasChar
        ///   3) Multiplayer 1 -> LobbyPanel
        ///   4) Multiplayer 1 -> CreateRoomPanel
        /// Returns false on InsideRoomPanel, active room/session, Gameplay, Home 1, Logout, or busy states.
        /// </summary>
        public bool CanShowInvitePopupOnCurrentScreen()
        {
            if (_isQuitting || _isAccepting)
            {
                return false;
            }

            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn || string.IsNullOrWhiteSpace(AuthManager.Instance.Token))
            {
                return false;
            }

            if (GameSceneManager.Instance != null && GameSceneManager.Instance.IsBusyOrLoading)
            {
                return false;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            string sceneName = activeScene.name;
            if (!string.Equals(sceneName, _cachedSceneName, StringComparison.Ordinal))
            {
                RefreshSceneReferences(activeScene);
            }

            if (string.Equals(sceneName, CharSelectSceneName, StringComparison.Ordinal))
            {
                if (CharSelectModeController.IsAnyTransitioning)
                {
                    return false;
                }

                if (_charSelectCanvasMain == null && _charSelectCanvasChar == null)
                {
                    RefreshSceneReferences(activeScene);
                }

                bool onMain = _charSelectCanvasMain != null && _charSelectCanvasMain.activeInHierarchy;
                bool onChar = _charSelectCanvasChar != null && _charSelectCanvasChar.activeInHierarchy;
                return onMain || onChar;
            }

            if (SessionManager.IsMultiplayerLobbyScene(sceneName))
            {
                if (_multiplayerUI == null)
                {
                    _multiplayerUI = FindFirstObjectByType<MultiplayerUIManager>(FindObjectsInactive.Include);
                }

                return _multiplayerUI != null && _multiplayerUI.CanDisplayRoomInvitePopup();
            }

            // Home 1, TestUI, Level_0_Net, Level_29_Net, LiveOrDie 1, and all other scenes are forbidden.
            return false;
        }

        private bool ShouldHardClearInviteWhenDisallowed()
        {
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                return true;
            }

            string sceneName = SceneManager.GetActiveScene().name;
            if (string.Equals(sceneName, CharSelectSceneName, StringComparison.Ordinal))
            {
                // Entering Logout or transitioning out of CharSelect (e.g. Singleplayer) clears the invite;
                // merely toggling CanvasSelectMode hides visually without discarding an unexpired invite.
                return CharSelectModeController.IsAnyTransitioning;
            }

            if (SessionManager.IsMultiplayerLobbyScene(sceneName))
            {
                bool enteredRoom = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    || (SessionManager.Instance != null && SessionManager.Instance.HasActiveSession);
                return enteredRoom;
            }

            // Entered Home 1 or any Gameplay scene -> discard stale popup invite.
            return true;
        }

        private void EvaluateAndSyncVisibility(bool forceRetriggerAnimation)
        {
            RoomInviteManager mgr = RoomInviteManager.Instance;
            RoomInviteDto activeInvite = mgr != null ? mgr.ActivePopupInvite : null;

            if (activeInvite == null || activeInvite.IsExpired)
            {
                HidePopupVisual(clearDisplayedRef: true);
                _wasAllowedOnLastCheck = CanShowInvitePopupOnCurrentScreen();
                return;
            }

            bool canShow = CanShowInvitePopupOnCurrentScreen();
            if (!canShow)
            {
                bool shouldClear = _wasAllowedOnLastCheck && ShouldHardClearInviteWhenDisallowed();
                _wasAllowedOnLastCheck = false;
                HidePopupVisual(clearDisplayedRef: true);

                if (shouldClear && mgr != null && mgr.ActivePopupInvite != null)
                {
                    mgr.DismissActivePopupInvite(notifyServerDecline: false);
                }

                return;
            }

            _wasAllowedOnLastCheck = true;
            bool isDifferentInvite = !string.Equals(_displayedInviteId, activeInvite.InviteId, StringComparison.Ordinal)
                || !ReferenceEquals(_displayedInvite, activeInvite);
            bool isHidden = _popupRoot == null || !_popupRoot.activeSelf;

            if (isDifferentInvite || isHidden || forceRetriggerAnimation)
            {
                ShowPopupVisual(activeInvite, retriggerAnimation: isDifferentInvite || isHidden || forceRetriggerAnimation);
            }
        }

        private void ShowPopupVisual(RoomInviteDto invite, bool retriggerAnimation)
        {
            if (invite == null || invite.IsExpired)
            {
                return;
            }

            EnsurePopupVisualReady();
            if (_popupRoot == null)
            {
                return;
            }

            _displayedInvite = invite;
            _displayedInviteId = invite.InviteId;
            _isAccepting = false;

            if (_playerNameText != null)
            {
                _playerNameText.text = invite.InviterUsername;
            }

            if (_timeBarImage != null)
            {
                _timeBarImage.fillAmount = invite.NormalizedRemaining;
            }

            if (_acceptButton != null) _acceptButton.interactable = true;
            if (_declineButton != null) _declineButton.interactable = true;

            if (retriggerAnimation && _popupRoot.activeSelf)
            {
                _popupRoot.SetActive(false);
            }

            if (!_popupRoot.activeSelf)
            {
                _popupRoot.SetActive(true);
            }

            _popupRoot.transform.SetAsLastSibling();
        }

        private void HidePopupVisual(bool clearDisplayedRef)
        {
            if (clearDisplayedRef)
            {
                _displayedInvite = null;
                _displayedInviteId = null;
            }

            if (_popupRoot != null && _popupRoot.activeSelf)
            {
                _popupRoot.SetActive(false);
            }
        }

        // =====================================================================
        // SCENE & MANAGER EVENT HANDLERS
        // =====================================================================
        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _isAccepting = false;
            RefreshSceneReferences(scene);
            TryHookManagers();
            EvaluateAndSyncVisibility(forceRetriggerAnimation: false);
        }

        private void RefreshSceneReferences(Scene scene)
        {
            _cachedSceneName = scene.name ?? string.Empty;
            _charSelectCanvasMain = null;
            _charSelectCanvasChar = null;
            _multiplayerUI = null;

            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            if (string.Equals(_cachedSceneName, CharSelectSceneName, StringComparison.Ordinal))
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject root = roots[i];
                    if (root == null) continue;
                    if (string.Equals(root.name, "CanvasMain", StringComparison.Ordinal))
                    {
                        _charSelectCanvasMain = root;
                    }
                    else if (string.Equals(root.name, "CanvasChar", StringComparison.Ordinal))
                    {
                        _charSelectCanvasChar = root;
                    }
                }
            }
            else if (SessionManager.IsMultiplayerLobbyScene(_cachedSceneName))
            {
                _multiplayerUI = FindFirstObjectByType<MultiplayerUIManager>(FindObjectsInactive.Include);
            }
        }

        private void TryHookManagers()
        {
            if (!_inviteHooked && RoomInviteManager.Instance != null)
            {
                RoomInviteManager.Instance.OnInviteReceived -= HandleInviteReceived;
                RoomInviteManager.Instance.OnInviteReceived += HandleInviteReceived;
                RoomInviteManager.Instance.OnInviteCleared -= HandleInviteCleared;
                RoomInviteManager.Instance.OnInviteCleared += HandleInviteCleared;
                RoomInviteManager.Instance.SyncWebSocketWithAuthState();
                _inviteHooked = true;
            }

            if (!_authHooked && AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoggedOut -= HandleLoggedOut;
                AuthManager.Instance.OnLoggedOut += HandleLoggedOut;
                _authHooked = true;
            }
        }

        private void UnhookManagers()
        {
            if (_inviteHooked && RoomInviteManager.Instance != null)
            {
                RoomInviteManager.Instance.OnInviteReceived -= HandleInviteReceived;
                RoomInviteManager.Instance.OnInviteCleared -= HandleInviteCleared;
            }

            if (_authHooked && AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoggedOut -= HandleLoggedOut;
            }

            _inviteHooked = false;
            _authHooked = false;
        }

        private void HandleInviteReceived(RoomInviteDto invite)
        {
            if (this == null || _isAccepting || invite == null || invite.IsExpired)
            {
                return;
            }

            // If we are inside an active room or Gameplay, dismiss immediately rather than storing stale invites.
            if (!CanShowInvitePopupOnCurrentScreen() && ShouldHardClearInviteWhenDisallowed())
            {
                HidePopupVisual(clearDisplayedRef: true);
                RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);
                return;
            }

            EvaluateAndSyncVisibility(forceRetriggerAnimation: true);
        }

        private void HandleInviteCleared()
        {
            if (this == null)
            {
                return;
            }

            HidePopupVisual(clearDisplayedRef: true);
        }

        private void HandleLoggedOut()
        {
            _isAccepting = false;
            HidePopupVisual(clearDisplayedRef: true);
        }

        // =====================================================================
        // ACCEPT (GREEN CHECK) & DECLINE (RED X) ACTIONS
        // =====================================================================
        private void OnDeclineClicked()
        {
            if (_isAccepting)
            {
                return;
            }

            HidePopupVisual(clearDisplayedRef: true);
            RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: true);
        }

        private void OnAcceptClicked()
        {
            if (_isAccepting || _displayedInvite == null)
            {
                return;
            }

            RoomInviteDto acceptedInvite = _displayedInvite;
            if (acceptedInvite.IsExpired)
            {
                HidePopupVisual(clearDisplayedRef: true);
                RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);
                return;
            }

            string currentScene = SceneManager.GetActiveScene().name;

            // Case 1: Already on Multiplayer 1 (LobbyPanel or CreateRoomPanel) -> join directly in-place (NO scene reload!).
            if (SessionManager.IsMultiplayerLobbyScene(currentScene))
            {
                if (_multiplayerUI == null)
                {
                    _multiplayerUI = FindFirstObjectByType<MultiplayerUIManager>(FindObjectsInactive.Include);
                }

                if (_multiplayerUI == null || !_multiplayerUI.CanDisplayRoomInvitePopup())
                {
                    HidePopupVisual(clearDisplayedRef: true);
                    return;
                }

                _isAccepting = true;
                if (_acceptButton != null) _acceptButton.interactable = false;
                if (_declineButton != null) _declineButton.interactable = false;
                HidePopupVisual(clearDisplayedRef: true);

                bool started = _multiplayerUI.TryAcceptRoomInviteInPlace(acceptedInvite);
                _isAccepting = false;
                if (!started)
                {
                    if (_acceptButton != null) _acceptButton.interactable = true;
                    if (_declineButton != null) _declineButton.interactable = true;
                }
                return;
            }

            // Case 2: On CharSelect (CanvasMain or CanvasChar) -> load Multiplayer 1 behind opaque overlay & auto-join.
            string targetScene = string.IsNullOrWhiteSpace(_multiplayerSceneName)
                ? DefaultMultiplayerSceneName
                : _multiplayerSceneName.Trim();

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Debug.LogError($"[RoomInvitePopupUI] Scene '{targetScene}' is not enabled in Build Settings.");
                return;
            }

            _isAccepting = true;
            if (_acceptButton != null) _acceptButton.interactable = false;
            if (_declineButton != null) _declineButton.interactable = false;
            HidePopupVisual(clearDisplayedRef: true);

            MultiplayerLocalSaveSystem.ClearPendingLoad();
            RoomInviteManager.Instance?.AcceptInviteForAutoJoin(acceptedInvite);

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            CharSelectPreviewRenderer previewRenderer = FindFirstObjectByType<CharSelectPreviewRenderer>(FindObjectsInactive.Include);
            previewRenderer?.SuspendPreview();

            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.ForceLoadSceneKeepingOverlay(
                    targetScene,
                    $"Đang vào phòng của {acceptedInvite.InviterUsername}...");
            }
            else
            {
                SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
            }
        }
    }
}

