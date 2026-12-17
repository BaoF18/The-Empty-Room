using TER.Interaction;
using TER.Items;
using Unity.Netcode;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// World interactable representing a dropped Gift Ticket.
    /// Reads shared API settings from <see cref="TicketSystemSettings"/> (one checkbox switches
    /// the entire project from Mock to Live API), handles all claim outcomes, and grants fallback items when out of stock.
    /// </summary>
    public class GiftTicketPickup : MonoBehaviour, IInteractable
    {
        [Header("Shared Ticket Settings (Recommended — Auto-Loads From Resources If Empty)")]
        [SerializeField] private TicketSystemSettings sharedSettings;

        [Header("Interaction Prompt")]
        [SerializeField] private string interactPrompt = "Nhấn E — Kiểm tra Vé Quà Tặng";

        [Header("Optional Local Text Override (Leave Blank To Use Shared Settings)")]
        [SerializeField] private string ticketTitleOverride = "";

        [TextArea(3, 5)]
        [SerializeField] private string staticHintOverride = "";

        [Header("Dependencies")]
        [SerializeField] private TicketFallbackRewardGranter fallbackRewardGranter;
        [SerializeField] private GiftTicketUI ticketUiOverride;

        private bool _hasBeenConsumed;
        private bool _isClaimInFlight;
        private Coroutine _activeClaimCoroutine;
        private TicketRequestHandle _activeRequestHandle;

        public string Prompt => _isClaimInFlight ? "Đang xác thực vé..." : interactPrompt;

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
            ItemDropBeaconVfx dropVfx = GetComponent<ItemDropBeaconVfx>();
            if (dropVfx == null)
            {
                dropVfx = gameObject.AddComponent<ItemDropBeaconVfx>();
            }

            TicketSystemSettings settings = ResolveSettings();
            if (settings != null && settings.CustomDropVfxPrefab != null)
            {
                dropVfx.SetFallbackCustomVfxPrefab(settings.CustomDropVfxPrefab);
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

            BeginTicketClaimFlow(context);
        }

        private void BeginTicketClaimFlow(InteractionContext context)
        {
            GiftTicketUI ticketUi = ResolveTicketUi(context.Player);
            if (ticketUi == null)
            {
                Debug.LogWarning("[GiftTicketPickup] Could not locate or create GiftTicketUI on player.");
                return;
            }

            TicketSystemSettings settings = ResolveSettings();
            string title = ResolveTicketTitle(settings);
            string hint = ResolveStaticHint(settings);

            if (settings.UseMockApi || TicketAuthSessionResolver.IsAlreadySignedIn())
            {
                ExecuteTicketClaimRequest(context, ticketUi, settings, title, hint);
                return;
            }

            EnsureAuthenticatedBeforeClaiming(context, ticketUi, settings, title, hint);
        }

        private void EnsureAuthenticatedBeforeClaiming(
            InteractionContext context,
            GiftTicketUI ticketUi,
            TicketSystemSettings settings,
            string title,
            string hint)
        {
            _isClaimInFlight = true;
            _activeRequestHandle = new TicketRequestHandle();
            TicketRequestHandle authHandle = _activeRequestHandle;

            ticketUi.ShowLoadingState(
                title,
                hint,
                CancelInFlightClaim,
                "Đang kiểm tra phiên đăng nhập của bạn...");

            TicketAuthSessionResolver.TryRestoreSavedSessionIfAvailable(
                settings.AutoRestoreSavedSession,
                authHandle,
                onReady: () => ExecuteTicketClaimRequest(context, ticketUi, settings, title, hint),
                onSignInRequired: reasonMessage =>
                {
                    if (authHandle.IsCancelled)
                        return;

                    HandleUnauthenticatedClaimAttempt(context, ticketUi, settings, title, hint, reasonMessage);
                });
        }

        private void HandleUnauthenticatedClaimAttempt(
            InteractionContext context,
            GiftTicketUI ticketUi,
            TicketSystemSettings settings,
            string title,
            string hint,
            string reasonMessage)
        {
            _isClaimInFlight = false;
            _activeRequestHandle = null;

            if (!settings.AllowInlineLoginWhenUnauthenticated)
            {
                string signInRequiredNotice = string.IsNullOrWhiteSpace(reasonMessage)
                    ? "Vui lòng đăng nhập tài khoản trước khi nhận vé quà tặng này."
                    : reasonMessage;
                ticketUi.ShowRecoverableError(title, hint, signInRequiredNotice);
                return;
            }

            string promptMessage = string.IsNullOrWhiteSpace(reasonMessage)
                ? "Đăng nhập tài khoản The Empty Room để nhận mã quà tặng vào tài khoản của bạn."
                : reasonMessage;

            ticketUi.ShowInlineLoginPrompt(
                title,
                hint,
                promptMessage,
                submitButtonLabel: "Đăng nhập & Nhận vé",
                onLoginSucceeded: () => ExecuteTicketClaimRequest(context, ticketUi, settings, title, hint),
                onCancelled: CancelInFlightClaim);
        }

        private void ExecuteTicketClaimRequest(
            InteractionContext context,
            GiftTicketUI ticketUi,
            TicketSystemSettings settings,
            string title,
            string hint)
        {
            if (_hasBeenConsumed)
                return;

            _isClaimInFlight = true;
            _activeRequestHandle = new TicketRequestHandle();

            ticketUi.ShowLoadingState(title, hint, CancelInFlightClaim);

            ITicketGateway gateway = settings.CreateGateway(TicketAuthSessionResolver.GetCurrentUserId());
            string bearerToken = TicketAuthSessionResolver.GetBearerToken();

            _activeClaimCoroutine = StartCoroutine(
                gateway.ClaimTicketKey(
                    bearerToken,
                    _activeRequestHandle,
                    result => HandleClaimCompleted(result, context, ticketUi, title, hint)));
        }

        private void HandleClaimCompleted(
            TicketClaimResult result,
            InteractionContext context,
            GiftTicketUI ticketUi,
            string title,
            string hint)
        {
            _isClaimInFlight = false;
            _activeClaimCoroutine = null;
            _activeRequestHandle = null;

            if (result == null || result.Outcome == TicketClaimOutcome.Cancelled)
                return;

            switch (result.Outcome)
            {
                case TicketClaimOutcome.Claimed:
                    HandleClaimSucceeded(result, ticketUi, title, hint);
                    break;

                case TicketClaimOutcome.AlreadyHoldingUnusedKey:
                    HandleAlreadyHoldingUnusedKey(result, ticketUi, title, hint);
                    break;

                case TicketClaimOutcome.OutOfStock:
                    HandleOutOfStock(result, context, ticketUi, title, hint);
                    break;

                case TicketClaimOutcome.NotLoggedIn:
                case TicketClaimOutcome.Unauthorized:
                case TicketClaimOutcome.NetworkOffline:
                case TicketClaimOutcome.RequestTimedOut:
                case TicketClaimOutcome.ServerError:
                default:
                    // Keep the world ticket intact so the player can safely retry once reconnected.
                    ticketUi.ShowRecoverableError(title, hint, result.Message);
                    break;
            }
        }

        private void HandleClaimSucceeded(
            TicketClaimResult result,
            GiftTicketUI ticketUi,
            string title,
            string hint)
        {
            TicketStorage.SaveClaimedCodeForUser(TicketAuthSessionResolver.GetCurrentUserId(), result.Code);
            ticketUi.ShowClaimedCode(title, hint, result.Code, result.Message);
            ConsumeWorldTicket();
        }

        private void HandleAlreadyHoldingUnusedKey(
            TicketClaimResult result,
            GiftTicketUI ticketUi,
            string title,
            string hint)
        {
            string userId = TicketAuthSessionResolver.GetCurrentUserId();
            string codeToDisplay = result.Code;

            // Recover code if a previous claim succeeded on the server right as Wi-Fi dropped.
            if (!string.IsNullOrWhiteSpace(codeToDisplay))
            {
                TicketStorage.SaveClaimedCodeForUser(userId, codeToDisplay);
            }
            else if (TicketStorage.TryLoadSavedCodeForUser(userId, out string cachedCode))
            {
                codeToDisplay = cachedCode;
            }

            // Do not consume the world ticket so the player cannot waste or hoard extra keys.
            ticketUi.ShowAlreadyHoldingUnusedKey(title, hint, codeToDisplay, result.Message);
        }

        private void HandleOutOfStock(
            TicketClaimResult result,
            InteractionContext context,
            GiftTicketUI ticketUi,
            string title,
            string hint)
        {
            FallbackRewardGrantResult rewardResult = fallbackRewardGranter != null
                ? fallbackRewardGranter.GrantRandomFallbackReward(context, transform.position)
                : FallbackRewardGrantResult.None;

            ticketUi.ShowOutOfStockWithFallbackReward(title, hint, result.Message, rewardResult);
            ConsumeWorldTicket();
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
