using TER.Interaction;
using TER.Items;
using TER.Story;
using Unity.Netcode;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// World interactable representing a dropped Gift Ticket.
    /// When picked up, the ticket vanishes without entering the player's inventory, claims a key via
    /// <see cref="ITicketGateway"/>, and plays a <see cref="SubtitleSequenceDefinition"/> dialogue
    /// instructing the player to redeem their reward on the Web Store (or grants a fallback item if out of stock).
    /// </summary>
    public class GiftTicketPickup : MonoBehaviour, IInteractable
    {
        [Header("Shared Ticket Settings (Recommended — Auto-Loads From Resources If Empty)")]
        [SerializeField] private TicketSystemSettings sharedSettings;

        [Header("Interaction Prompt")]
        [SerializeField] private string interactPrompt = "Ấn E – Nhặt vé quà tặng";

        [Header("Optional Local Text Override (Leave Blank To Use Shared Settings)")]
        [SerializeField] private string ticketTitleOverride = "";

        [TextArea(3, 5)]
        [SerializeField] private string staticHintOverride = "";

        [Header("Optional Pickup Dialog Overrides (Leave Blank To Use Shared Settings)")]
        [SerializeField] private SubtitleSequenceDefinition claimedSubtitleOverride;
        [SerializeField] private SubtitleSequenceDefinition alreadyHoldingSubtitleOverride;
        [SerializeField] private SubtitleSequenceDefinition outOfStockSubtitleOverride;

        [Header("Dependencies")]
        [SerializeField] private TicketFallbackRewardGranter fallbackRewardGranter;
        [SerializeField] private GiftTicketUI ticketUiOverride;

        private bool _hasBeenConsumed;
        private bool _isClaimInFlight;
        private Coroutine _activeClaimCoroutine;
        private TicketRequestHandle _activeRequestHandle;
        private ItemDropBeaconVfx _dropBeaconVfx;

        public string Prompt => _isClaimInFlight ? "Đang nhặt vé..." : interactPrompt;

        private void Awake()
        {
            if (fallbackRewardGranter == null)
            {
                fallbackRewardGranter = GetComponent<TicketFallbackRewardGranter>();
            }

            EnsureDropBeaconVfxConfigured();
        }

        private void EnsureDropBeaconVfxConfigured()
        {
            _dropBeaconVfx = GetComponent<ItemDropBeaconVfx>();
            if (_dropBeaconVfx == null)
            {
                _dropBeaconVfx = gameObject.AddComponent<ItemDropBeaconVfx>();
            }

            TicketSystemSettings settings = ResolveSettings();
            if (settings != null && settings.CustomDropVfxPrefab != null)
            {
                _dropBeaconVfx.SetFallbackCustomVfxPrefab(settings.CustomDropVfxPrefab);
            }
        }

        private void OnDisable()
        {
            CancelInFlightClaim();
        }

        private void OnDestroy()
        {
            CancelInFlightClaim();
        }

        public bool CanInteract(InteractionContext context)
        {
            return !_hasBeenConsumed && !_isClaimInFlight && context != null && context.Player != null;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            BeginTicketPickupFlow(context);
        }

        private void BeginTicketPickupFlow(InteractionContext context)
        {
            TicketSystemSettings settings = ResolveSettings();

            if (settings.UseMockApi || TicketAuthSessionResolver.IsAlreadySignedIn())
            {
                ExecuteSeamlessTicketClaim(context, settings);
                return;
            }

            EnsureAuthenticatedBeforeClaiming(context, settings);
        }

        private void EnsureAuthenticatedBeforeClaiming(
            InteractionContext context,
            TicketSystemSettings settings)
        {
            _isClaimInFlight = true;
            _activeRequestHandle = new TicketRequestHandle();
            TicketRequestHandle authHandle = _activeRequestHandle;

            TicketAuthSessionResolver.TryRestoreSavedSessionIfAvailable(
                settings.AutoRestoreSavedSession,
                authHandle,
                onReady: () => ExecuteSeamlessTicketClaim(context, settings),
                onSignInRequired: reasonMessage =>
                {
                    if (authHandle.IsCancelled)
                        return;

                    HandleUnauthenticatedPickupAttempt(context, settings, reasonMessage);
                });
        }

        private void HandleUnauthenticatedPickupAttempt(
            InteractionContext context,
            TicketSystemSettings settings,
            string reasonMessage)
        {
            _isClaimInFlight = false;
            _activeRequestHandle = null;

            if (!settings.AllowInlineLoginWhenUnauthenticated)
            {
                string signInNotice = string.IsNullOrWhiteSpace(reasonMessage)
                    ? "Vui lòng đăng nhập tài khoản trước khi nhặt vé quà tặng này."
                    : reasonMessage;
                StoryFeedback.Notify(context, signInNotice);
                return;
            }

            GiftTicketUI ticketUi = ResolveTicketUi(context.Player);
            if (ticketUi == null)
            {
                StoryFeedback.Notify(context, "Vui lòng đăng nhập tài khoản trước khi nhặt vé quà tặng này.");
                return;
            }

            string title = ResolveTicketTitle(settings);
            string hint = ResolveStaticHint(settings);
            string promptMessage = string.IsNullOrWhiteSpace(reasonMessage)
                ? "Đăng nhập tài khoản The Empty Room để nhận vé quà tặng vào tài khoản của bạn."
                : reasonMessage;

            ticketUi.ShowInlineLoginPrompt(
                title,
                hint,
                promptMessage,
                submitButtonLabel: "Đăng nhập & Nhận vé",
                onLoginSucceeded: () =>
                {
                    ticketUi.CloseSilently();
                    ExecuteSeamlessTicketClaim(context, settings);
                },
                onCancelled: CancelInFlightClaim);
        }

        private void ExecuteSeamlessTicketClaim(
            InteractionContext context,
            TicketSystemSettings settings)
        {
            if (_hasBeenConsumed)
                return;

            _isClaimInFlight = true;
            _activeRequestHandle = new TicketRequestHandle();
            TicketRequestHandle claimHandle = _activeRequestHandle;

            // Hide visuals and collider immediately so the ticket feels picked up instantaneously
            // while keeping the GameObject active until the HTTP claim finishes.
            SetTicketWorldPresentationVisible(false);

            ITicketGateway gateway = settings.CreateGateway(TicketAuthSessionResolver.GetCurrentUserId());
            string bearerToken = TicketAuthSessionResolver.GetBearerToken();

            _activeClaimCoroutine = StartCoroutine(
                gateway.ClaimTicketKey(
                    bearerToken,
                    claimHandle,
                    result => HandleClaimCompleted(result, claimHandle, context, settings)));
        }

        private void HandleClaimCompleted(
            TicketClaimResult result,
            TicketRequestHandle claimHandle,
            InteractionContext context,
            TicketSystemSettings settings)
        {
            if (claimHandle != _activeRequestHandle)
                return;

            _isClaimInFlight = false;
            _activeClaimCoroutine = null;
            _activeRequestHandle = null;

            if (result == null || result.Outcome == TicketClaimOutcome.Cancelled)
            {
                SetTicketWorldPresentationVisible(true);
                return;
            }

            switch (result.Outcome)
            {
                case TicketClaimOutcome.Claimed:
                    HandleClaimSucceeded(result, context, settings);
                    break;

                case TicketClaimOutcome.AlreadyHoldingUnusedKey:
                    HandleAlreadyHoldingUnusedKey(result, context, settings);
                    break;

                case TicketClaimOutcome.OutOfStock:
                    HandleOutOfStock(result, context, settings);
                    break;

                case TicketClaimOutcome.NotLoggedIn:
                case TicketClaimOutcome.Unauthorized:
                case TicketClaimOutcome.NetworkOffline:
                case TicketClaimOutcome.RequestTimedOut:
                case TicketClaimOutcome.ServerError:
                default:
                    // Restore world ticket on transient errors so the player can safely retry once reconnected.
                    SetTicketWorldPresentationVisible(true);
                    StoryFeedback.Notify(
                        context,
                        string.IsNullOrWhiteSpace(result.Message)
                            ? "Không thể kết nối máy chủ. Tờ vé vẫn còn nguyên — hãy thử lại nhé."
                            : result.Message);
                    break;
            }
        }

        private void HandleClaimSucceeded(
            TicketClaimResult result,
            InteractionContext context,
            TicketSystemSettings settings)
        {
            string userId = TicketAuthSessionResolver.GetCurrentUserId();
            TicketStorage.SaveClaimedCodeForUser(userId, result.ResolveCacheMarker());
            TicketAmountBadgeView.NotifyTicketCountChanged(
                userId,
                Mathf.Max(1, result.TotalOwnedTickets),
                settings.UseMockApi);

            PlayPickupDialogOrNotice(
                context,
                ResolveClaimedSubtitle(settings),
                "Bạn vừa nhặt được Vé Quà Tặng! Hãy truy cập Web Store để đổi phần thưởng.");

            ConsumeWorldTicket();
        }

        private void HandleAlreadyHoldingUnusedKey(
            TicketClaimResult result,
            InteractionContext context,
            TicketSystemSettings settings)
        {
            string userId = TicketAuthSessionResolver.GetCurrentUserId();
            TicketStorage.SaveClaimedCodeForUser(userId, result.ResolveCacheMarker());
            TicketAmountBadgeView.NotifyTicketCountChanged(
                userId,
                Mathf.Max(1, result.TotalOwnedTickets),
                settings.UseMockApi);

            // Keep the world ticket intact so the player does not waste an extra drop while holding an unused key.
            SetTicketWorldPresentationVisible(true);

            PlayPickupDialogOrNotice(
                context,
                ResolveAlreadyHoldingSubtitle(settings),
                "Bạn đang có sẵn 1 mã quà tặng chưa dùng. Hãy truy cập Web Store để đổi trước khi nhặt thêm.");
        }

        private void HandleOutOfStock(
            TicketClaimResult result,
            InteractionContext context,
            TicketSystemSettings settings)
        {
            FallbackRewardGrantResult rewardResult = fallbackRewardGranter != null
                ? fallbackRewardGranter.GrantRandomFallbackReward(context, transform.position)
                : FallbackRewardGrantResult.None;

            SubtitleSequenceDefinition outOfStockDialog = ResolveOutOfStockSubtitle(settings);
            if (outOfStockDialog != null)
            {
                StoryFeedback.Play(context, outOfStockDialog);
            }
            else
            {
                string fallbackNotice = rewardResult.WasGranted
                    ? $"Kho mã quà tặng đã hết — bạn nhận được {rewardResult.DisplayName} thay thế!"
                    : (string.IsNullOrWhiteSpace(result.Message) ? "Kho mã quà tặng hiện đã hết." : result.Message);
                StoryFeedback.Notify(context, fallbackNotice);
            }

            ConsumeWorldTicket();
        }

        private static void PlayPickupDialogOrNotice(
            InteractionContext context,
            SubtitleSequenceDefinition subtitleSequence,
            string fallbackNotice)
        {
            if (subtitleSequence != null)
            {
                StoryFeedback.Play(context, subtitleSequence);
                return;
            }

            StoryFeedback.Notify(context, fallbackNotice);
        }

        private void SetTicketWorldPresentationVisible(bool visible)
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].enabled = visible;
                }
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                {
                    colliders[i].enabled = visible;
                }
            }

            if (_dropBeaconVfx != null)
            {
                _dropBeaconVfx.enabled = visible;
            }
        }

        private void CancelInFlightClaim()
        {
            if (!_isClaimInFlight)
                return;

            _activeRequestHandle?.Cancel();
            _activeRequestHandle = null;

            if (_activeClaimCoroutine != null)
            {
                StopCoroutine(_activeClaimCoroutine);
                _activeClaimCoroutine = null;
            }

            _isClaimInFlight = false;

            if (!_hasBeenConsumed)
            {
                SetTicketWorldPresentationVisible(true);
            }
        }

        private void ConsumeWorldTicket()
        {
            _hasBeenConsumed = true;

            NetworkObject networkObject = GetComponent<NetworkObject>();
            if (networkObject != null && networkObject.IsSpawned)
            {
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                {
                    networkObject.Despawn(true);
                }
                else
                {
                    gameObject.SetActive(false);
                }
                return;
            }

            Destroy(gameObject);
        }

        private TicketSystemSettings ResolveSettings()
        {
            return sharedSettings != null ? sharedSettings : TicketSystemSettings.LoadDefault();
        }

        private SubtitleSequenceDefinition ResolveClaimedSubtitle(TicketSystemSettings settings)
        {
            return claimedSubtitleOverride != null ? claimedSubtitleOverride : settings.ClaimedSubtitle;
        }

        private SubtitleSequenceDefinition ResolveAlreadyHoldingSubtitle(TicketSystemSettings settings)
        {
            return alreadyHoldingSubtitleOverride != null
                ? alreadyHoldingSubtitleOverride
                : settings.AlreadyHoldingSubtitle;
        }

        private SubtitleSequenceDefinition ResolveOutOfStockSubtitle(TicketSystemSettings settings)
        {
            return outOfStockSubtitleOverride != null ? outOfStockSubtitleOverride : settings.OutOfStockSubtitle;
        }

        private string ResolveTicketTitle(TicketSystemSettings settings)
        {
            return !string.IsNullOrWhiteSpace(ticketTitleOverride)
                ? ticketTitleOverride
                : settings.DefaultTicketTitle;
        }

        private string ResolveStaticHint(TicketSystemSettings settings)
        {
            return !string.IsNullOrWhiteSpace(staticHintOverride)
                ? staticHintOverride
                : settings.DefaultStaticHint;
        }

        private GiftTicketUI ResolveTicketUi(GameObject player)
        {
            if (ticketUiOverride != null)
                return ticketUiOverride;

            if (GiftTicketUI.Instance != null)
                return GiftTicketUI.Instance;

            return GiftTicketUI.GetOrCreateForPlayer(player);
        }
    }
}
