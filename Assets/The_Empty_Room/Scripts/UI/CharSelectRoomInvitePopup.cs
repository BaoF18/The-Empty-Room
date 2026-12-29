using TER.Auth;
using TER.Player.Character;
using TER.SaveSystem;
using TER.Social;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Attached to CanvasMain/PanelBottomCenter in CharSelect.
    /// Displays the existing Popup banner when a real-time room invitation arrives via RoomInviteManager,
    /// animates TimeBar over the 60s invite TTL, handles Decline (X), and routes Accept (Check)
    /// into Multiplayer 1 for automatic Unity Lobby & Relay room join.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharSelectRoomInvitePopup : MonoBehaviour
    {
        [Header("Scene Navigation")]
        [SerializeField] private string multiplayerSceneName = "Multiplayer 1";

        [Header("Optional Explicit References (Auto-Resolved From Child Popup)")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private Image timeBarImage;

        private Button _acceptButton;
        private Button _declineButton;
        private RoomInviteDto _displayedInvite;
        private bool _isAccepting;

        private void Awake()
        {
            ResolvePopupHierarchy();
            BindButtons();

            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            RoomInviteManager mgr = RoomInviteManager.Instance;
            if (mgr != null)
            {
                mgr.OnInviteReceived -= HandleInviteReceived;
                mgr.OnInviteReceived += HandleInviteReceived;
                mgr.OnInviteCleared -= HandleInviteCleared;
                mgr.OnInviteCleared += HandleInviteCleared;
                mgr.SyncWebSocketWithAuthState();
            }

            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoggedOut -= HandleLoggedOut;
                AuthManager.Instance.OnLoggedOut += HandleLoggedOut;
            }
        }

        private void Start()
        {
            // Display an already-active invite if it arrived right during scene load.
            RoomInviteManager mgr = RoomInviteManager.Instance;
            if (mgr != null && mgr.ActivePopupInvite != null && !mgr.ActivePopupInvite.IsExpired)
            {
                ShowInvite(mgr.ActivePopupInvite);
            }
            else if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (_displayedInvite == null || popupRoot == null || !popupRoot.activeSelf)
            {
                return;
            }

            if (_displayedInvite.IsExpired)
            {
                HidePopup();
                return;
            }

            if (timeBarImage != null)
            {
                timeBarImage.fillAmount = _displayedInvite.NormalizedRemaining;
            }
        }

        private void OnDisable()
        {
            if (RoomInviteManager.Instance != null)
            {
                RoomInviteManager.Instance.OnInviteReceived -= HandleInviteReceived;
                RoomInviteManager.Instance.OnInviteCleared -= HandleInviteCleared;
            }

            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoggedOut -= HandleLoggedOut;
            }
        }

        private void OnDestroy()
        {
            if (_acceptButton != null)
            {
                _acceptButton.onClick.RemoveListener(OnAcceptClicked);
            }

            if (_declineButton != null)
            {
                _declineButton.onClick.RemoveListener(OnDeclineClicked);
            }
        }

        private void ResolvePopupHierarchy()
        {
            if (popupRoot == null)
            {
                Transform popupTf = transform.Find("Popup");
                if (popupTf != null)
                {
                    popupRoot = popupTf.gameObject;
                }
            }

            if (popupRoot == null)
            {
                return;
            }

            Transform root = popupRoot.transform;
            if (playerNameText == null)
            {
                Transform nameTf = root.Find("PlayerName");
                if (nameTf != null)
                {
                    playerNameText = nameTf.GetComponent<TMP_Text>();
                }
            }

            if (timeBarImage == null)
            {
                Transform barTf = root.Find("TimeBar");
                if (barTf != null)
                {
                    timeBarImage = barTf.GetComponent<Image>();
                }
            }

            _acceptButton = EnsureButton(root.Find("Yes"));
            _declineButton = EnsureButton(root.Find("No"));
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
                btn.transition = Selectable.Transition.None; // Preserves existing UIButtonEffects press animation.
            }

            return btn;
        }

        private void BindButtons()
        {
            if (_acceptButton != null)
            {
                _acceptButton.onClick.RemoveListener(OnAcceptClicked);
                _acceptButton.onClick.AddListener(OnAcceptClicked);
            }

            if (_declineButton != null)
            {
                _declineButton.onClick.RemoveListener(OnDeclineClicked);
                _declineButton.onClick.AddListener(OnDeclineClicked);
            }
        }

        private void HandleInviteReceived(RoomInviteDto invite)
        {
            if (this == null || _isAccepting || invite == null || invite.IsExpired)
            {
                return;
            }

            ShowInvite(invite);
        }

        private void HandleInviteCleared()
        {
            if (this == null)
            {
                return;
            }

            HidePopup();
        }

        private void HandleLoggedOut()
        {
            _isAccepting = false;
            HidePopup();
        }

        private void ShowInvite(RoomInviteDto invite)
        {
            if (popupRoot == null)
            {
                return;
            }

            _displayedInvite = invite;
            _isAccepting = false;

            if (playerNameText != null)
            {
                playerNameText.text = invite.InviterUsername;
            }

            if (timeBarImage != null)
            {
                timeBarImage.fillAmount = invite.NormalizedRemaining;
            }

            if (_acceptButton != null) _acceptButton.interactable = true;
            if (_declineButton != null) _declineButton.interactable = true;

            // Retrigger SlideInFromBottomEffect cleanly if a newer invite arrives while popup is already open.
            if (popupRoot.activeSelf)
            {
                popupRoot.SetActive(false);
            }

            popupRoot.SetActive(true);
            popupRoot.transform.SetAsLastSibling();
        }

        private void HidePopup()
        {
            _displayedInvite = null;
            if (popupRoot != null && popupRoot.activeSelf)
            {
                popupRoot.SetActive(false);
            }
        }

        private void OnDeclineClicked()
        {
            if (_isAccepting)
            {
                return;
            }

            HidePopup();
            RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: true);
        }

        private void OnAcceptClicked()
        {
            if (_isAccepting || _displayedInvite == null)
            {
                return;
            }

            if (_displayedInvite.IsExpired)
            {
                HidePopup();
                RoomInviteManager.Instance?.DismissActivePopupInvite(notifyServerDecline: false);
                return;
            }

            string targetScene = string.IsNullOrWhiteSpace(multiplayerSceneName)
                ? "Multiplayer 1"
                : multiplayerSceneName.Trim();

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Debug.LogError($"[CharSelectRoomInvitePopup] Scene '{targetScene}' is not enabled in Build Settings.");
                return;
            }

            RoomInviteDto acceptedInvite = _displayedInvite;
            _isAccepting = true;
            if (_acceptButton != null) _acceptButton.interactable = false;
            if (_declineButton != null) _declineButton.interactable = false;
            HidePopup();

            // Clear any stale saved multiplayer room so the invited player joins the inviter's room cleanly.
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

