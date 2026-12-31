using System;
using System.Threading.Tasks;
using TER.Auth;
using TER.Player.Character;
using TER.Player.Core;
using TER.SaveSystem;
using TER.Services;
using TER.Voice;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace TER.UI
{
    /// <summary>
    /// Handles mode selection transitions inside CharSelect (CanvasSelectMode left -> TestUI, right -> Multiplayer 1)
    /// and keeps CanvasMain's player username and equipped character preview synced with AuthManager.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharSelectModeController : MonoBehaviour
    {
        [Header("Mode Selection Scene Targets")]
        [Tooltip("Target scene loaded when clicking the large LEFT black panel (Select1).")]
        [SerializeField] private string leftModeSceneName = "TestUI";

        [Tooltip("Target scene loaded when clicking the large RIGHT black panel (Select2).")]
        [SerializeField] private string rightModeSceneName = "Multiplayer 1";

        [Header("Mode Selection Buttons (CanvasSelectMode)")]
        [SerializeField] private Button selectLeftButton;
        [SerializeField] private Button selectRightButton;

        [Header("Account Logout (CanvasMain)")]
        [Tooltip("Logout icon button on CanvasMain (top-right) that signs out and returns to the Login scene.")]
        [SerializeField] private Button logoutButton;

        [Tooltip("Login scene loaded after signing out.")]
        [SerializeField] private string loginSceneName = "Home 1";

        [Header("CanvasMain Player Info & Equipped Preview")]
        [SerializeField] private TMP_Text playerNamePrimary;
        [SerializeField] private TMP_Text playerNameSecondary;
        [SerializeField] private CharacterCatalog catalog;
        [SerializeField] private CharSelectPreviewRenderer previewRenderer;
        [SerializeField] private RawImage mainPreviewImage;
        [SerializeField] private VideoPlayer mainPreviewVideo;

        private bool _isTransitioning;

        /// <summary>
        /// True while CharSelectModeController is actively signing out or transitioning to another scene.
        /// </summary>
        public static bool IsAnyTransitioning { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticTransitionFlag()
        {
            IsAnyTransitioning = false;
        }

        private void Awake()
        {
            IsAnyTransitioning = false;
            AutoResolveReferences();
        }

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BindModeButtons();
            SubscribeAuthEvents();
            RefreshPlayerNameUI();
            RefreshEquippedMainPreview();
        }

        private void OnDestroy()
        {
            if (_isTransitioning)
            {
                IsAnyTransitioning = false;
            }

            if (selectLeftButton != null)
            {
                selectLeftButton.onClick.RemoveListener(OnSelectLeftModeClicked);
            }

            if (selectRightButton != null)
            {
                selectRightButton.onClick.RemoveListener(OnSelectRightModeClicked);
            }

            if (logoutButton != null)
            {
                logoutButton.onClick.RemoveListener(OnLogoutButtonClicked);
            }

            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoginSuccess -= HandleAuthChanged;
                AuthManager.Instance.OnOwnedCharactersUpdated -= RefreshEquippedMainPreview;
            }
        }

        /// <summary>
        /// Loads the left mode scene (TestUI — Singleplayer / Story menu).
        /// </summary>
        public void OnSelectLeftModeClicked()
        {
            LoadTargetScene(leftModeSceneName);
        }

        /// <summary>
        /// Loads the right mode scene (Multiplayer 1 — Co-op Lobby).
        /// </summary>
        public void OnSelectRightModeClicked()
        {
            MultiplayerLocalSaveSystem.ClearPendingLoad();
            LoadTargetScene(rightModeSceneName);
        }

        /// <summary>
        /// Fully signs out of Vivox, UGS Session/Relay, Netcode, Unity Auth, and AuthManager
        /// (including clearing the persisted 7-day session), then returns to Home 1 for re-login.
        /// </summary>
        public async void OnLogoutButtonClicked()
        {
            if (_isTransitioning)
            {
                return;
            }

            string targetScene = string.IsNullOrWhiteSpace(loginSceneName)
                ? "Home 1"
                : loginSceneName.Trim();

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Debug.LogError($"[CharSelectModeController] Login scene '{targetScene}' is not enabled in Build Settings.", this);
                return;
            }

            _isTransitioning = true;
            IsAnyTransitioning = true;
            SetModeButtonsInteractable(false);
            TER.Social.RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);

            if (previewRenderer != null)
            {
                previewRenderer.SuspendPreview();
            }

            try
            {
                // 1. Leave any active Vivox voice channel and disconnect cleanly.
                if (VivoxManager.Instance != null)
                {
                    await VivoxManager.Instance.LogoutAndDisconnectAsync();
                }

                // 2. Leave any active Unity Cloud Session (Lobby/Relay) without forcing a Multiplayer reload.
                if (SessionManager.Instance != null)
                {
                    await SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: false);
                    SessionManager.ConsumePendingDisconnectNotice();
                }

                // 3. Shut down and remove any lingering Netcode NetworkManager before returning to Login.
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.ConnectionApprovalCallback = null;
                    if (NetworkManager.Singleton.IsListening ||
                        NetworkManager.Singleton.IsClient ||
                        NetworkManager.Singleton.IsServer)
                    {
                        NetworkManager.Singleton.Shutdown();
                    }

                    await Task.Yield();
                    if (NetworkManager.Singleton != null)
                    {
                        Destroy(NetworkManager.Singleton.gameObject);
                    }
                }

                // 4. Sign out of Unity Authentication so the next account receives a clean PlayerId.
                UnityServicesManager.Instance?.SignOutCleanly();

                // 5. Clear local + persisted 7-day backend auth session and await the server logout request briefly.
                if (AuthManager.Instance != null)
                {
                    var logoutDone = new TaskCompletionSource<bool>();
                    AuthManager.Instance.Logout(() => logoutDone.TrySetResult(true));
                    await Task.WhenAny(logoutDone.Task, Task.Delay(3000));
                }

                // 6. Reset local selected character & clear any pending multiplayer save load.
                MultiplayerLocalSaveSystem.ClearPendingLoad();
                CharacterSelection.SelectedId = catalog != null
                    ? catalog.DefaultId
                    : CharacterSelection.DefaultId;

                // 7. Reset timeScale, input locks, and cursor visibility before loading Home 1.
                Time.timeScale = 1f;
                PlayerInteractionLock.ForceInterruptAll();
                PlayerCameraController.LookLocked = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                if (GameSceneManager.Instance != null)
                {
                    GameSceneManager.Instance.ForceLoadScene(targetScene);
                }
                else
                {
                    SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CharSelectModeController] Failed during logout: {ex.Message}", this);
                if (this == null)
                {
                    return;
                }

                _isTransitioning = false;
                IsAnyTransitioning = false;
                SetModeButtonsInteractable(true);
            }
        }

        private void LoadTargetScene(string targetScene)
        {
            if (_isTransitioning)
            {
                return;
            }

            string sceneName = targetScene != null ? targetScene.Trim() : string.Empty;
            if (string.IsNullOrEmpty(sceneName))
            {
                Debug.LogError("[CharSelectModeController] Target scene name is empty.", this);
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[CharSelectModeController] Scene '{sceneName}' is not enabled in Build Settings.", this);
                return;
            }

            _isTransitioning = true;
            IsAnyTransitioning = true;
            SetModeButtonsInteractable(false);
            TER.Social.RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (previewRenderer != null)
            {
                previewRenderer.SuspendPreview();
            }

            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.ForceLoadScene(sceneName);
            }
            else
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
        }

        private void BindModeButtons()
        {
            if (selectLeftButton != null)
            {
                selectLeftButton.onClick.RemoveListener(OnSelectLeftModeClicked);
                selectLeftButton.onClick.AddListener(OnSelectLeftModeClicked);
            }

            if (selectRightButton != null)
            {
                selectRightButton.onClick.RemoveListener(OnSelectRightModeClicked);
                selectRightButton.onClick.AddListener(OnSelectRightModeClicked);
            }

            if (logoutButton != null)
            {
                logoutButton.onClick.RemoveListener(OnLogoutButtonClicked);
                logoutButton.onClick.AddListener(OnLogoutButtonClicked);
            }
        }

        private void SetModeButtonsInteractable(bool interactable)
        {
            if (selectLeftButton != null) selectLeftButton.interactable = interactable;
            if (selectRightButton != null) selectRightButton.interactable = interactable;
            if (logoutButton != null) logoutButton.interactable = interactable;
        }

        private void SubscribeAuthEvents()
        {
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoginSuccess -= HandleAuthChanged;
                AuthManager.Instance.OnLoginSuccess += HandleAuthChanged;
                AuthManager.Instance.OnOwnedCharactersUpdated -= RefreshEquippedMainPreview;
                AuthManager.Instance.OnOwnedCharactersUpdated += RefreshEquippedMainPreview;
            }
        }

        private void HandleAuthChanged(AuthResponse _)
        {
            RefreshPlayerNameUI();
            RefreshEquippedMainPreview();
        }

        private void RefreshPlayerNameUI()
        {
            if (AuthManager.Instance == null || string.IsNullOrWhiteSpace(AuthManager.Instance.Username))
            {
                return;
            }

            string upperName = AuthManager.Instance.Username.Trim().ToUpperInvariant();
            if (playerNamePrimary != null) playerNamePrimary.text = upperName;
            if (playerNameSecondary != null) playerNameSecondary.text = upperName;
        }

        private void RefreshEquippedMainPreview()
        {
            if (mainPreviewImage == null || previewRenderer == null)
            {
                return;
            }

            if (catalog == null)
            {
                catalog = Resources.Load<CharacterCatalog>("Character/CharacterCatalog")
                    ?? Resources.Load<CharacterCatalog>("CharacterCatalog");
            }

            if (catalog == null)
            {
                return;
            }

            string defaultId = catalog.DefaultId;
            string savedId = CharacterSelection.SelectedId;
            bool owned = string.Equals(savedId, defaultId, StringComparison.OrdinalIgnoreCase)
                || (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn && AuthManager.Instance.IsCharacterOwned(savedId, defaultId));

            string effectiveId = owned ? savedId : defaultId;
            CharacterDefinition def = catalog.GetOrDefault(effectiveId);
            if (def != null)
            {
                previewRenderer.ApplyToExternalPreview(mainPreviewImage, mainPreviewVideo, def);
            }
        }

        private void AutoResolveReferences()
        {
            if (!gameObject.scene.IsValid())
            {
                return;
            }

            GameObject[] roots = gameObject.scene.GetRootGameObjects();
            GameObject canvasSelectMode = null;
            GameObject canvasMain = null;
            GameObject canvasChar = null;

            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null) continue;
                if (roots[i].name == "CanvasSelectMode") canvasSelectMode = roots[i];
                else if (roots[i].name == "CanvasMain") canvasMain = roots[i];
                else if (roots[i].name == "CanvasChar") canvasChar = roots[i];
            }

            if (canvasSelectMode != null)
            {
                if (selectLeftButton == null)
                {
                    Transform leftTf = canvasSelectMode.transform.Find("PanelBottomCenter/Select1");
                    if (leftTf != null)
                    {
                        selectLeftButton = leftTf.GetComponent<Button>();
                        if (selectLeftButton == null)
                        {
                            selectLeftButton = leftTf.gameObject.AddComponent<Button>();
                            selectLeftButton.transition = Selectable.Transition.None;
                        }
                    }
                }

                if (selectRightButton == null)
                {
                    Transform rightTf = canvasSelectMode.transform.Find("PanelTopCenter/Select2");
                    if (rightTf != null)
                    {
                        selectRightButton = rightTf.GetComponent<Button>();
                    }
                }
            }

            if (canvasMain != null)
            {
                if (logoutButton == null)
                {
                    Transform logoutTf = canvasMain.transform.Find("PanelRight/Logout");
                    if (logoutTf != null)
                    {
                        logoutButton = logoutTf.GetComponent<Button>();
                        if (logoutButton == null)
                        {
                            logoutButton = logoutTf.gameObject.AddComponent<Button>();
                            logoutButton.targetGraphic = logoutTf.GetComponent<Graphic>();
                        }
                    }
                }

                if (playerNamePrimary == null)
                {
                    Transform tf = canvasMain.transform.Find("PanelRight/NamePlayer");
                    if (tf != null) playerNamePrimary = tf.GetComponent<TMP_Text>();
                }

                if (playerNameSecondary == null)
                {
                    Transform tf = canvasMain.transform.Find("PanelRight/NamePlayer (1)");
                    if (tf != null) playerNameSecondary = tf.GetComponent<TMP_Text>();
                }

                if (mainPreviewImage == null)
                {
                    Transform tf = canvasMain.transform.Find("PanelMiddleCenter/CharacterPreview");
                    if (tf != null)
                    {
                        mainPreviewImage = tf.GetComponent<RawImage>();
                        mainPreviewVideo = tf.GetComponent<VideoPlayer>();
                    }
                }
            }

            if (previewRenderer == null && canvasChar != null)
            {
                previewRenderer = canvasChar.GetComponent<CharSelectPreviewRenderer>();
            }
        }
    }
}

