using TER.Auth;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TicketSystem
{
    /// <summary>
    /// Reusable UI button component that opens the player's saved/active Gift Ticket panel
    /// (syncing with GET /api/tickets/my-key or Mock via shared <see cref="TicketSystemSettings"/>).
    /// Attach to any Button in Settings, Main Menu, or Multiplayer Lobby.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class GiftTicketViewerButton : MonoBehaviour
    {
        [Header("Shared Settings (Auto-Loads From Resources If Empty)")]
        [SerializeField] private TicketSystemSettings sharedSettings;

        [Header("Behavior")]
        [Tooltip("If checked, hides this button when no locally saved ticket code exists.")]
        [SerializeField] private bool hideWhenNoSavedTicket = false;

        [Tooltip("Optional custom GiftTicketUI reference. Leaves empty to auto-resolve or auto-create.")]
        [SerializeField] private GiftTicketUI ticketUiOverride;

        private Button _button;

        private void Awake()
        {
            _button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClicked);
                _button.onClick.AddListener(HandleButtonClicked);
            }

            RefreshVisibility();
        }

        private void OnDisable()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClicked);
            }
        }

        public void RefreshVisibility()
        {
            if (!hideWhenNoSavedTicket)
                return;

            string userId = AuthManager.Instance != null ? AuthManager.Instance.UserId : string.Empty;
            bool hasSavedCode = TicketStorage.TryLoadSavedCodeForUser(userId, out _);
            gameObject.SetActive(hasSavedCode);
        }

        private void HandleButtonClicked()
        {
            GiftTicketUI ticketUi = ticketUiOverride != null
                ? ticketUiOverride
                : GiftTicketUI.GetOrCreateStandalone();

            if (ticketUi == null)
                return;

            ticketUi.OpenAndSyncMyTicket(sharedSettings);
        }
    }
}
