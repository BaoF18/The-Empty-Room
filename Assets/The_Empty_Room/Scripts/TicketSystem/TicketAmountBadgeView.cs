using System;
using TER.Auth;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TicketSystem
{
    /// <summary>
    /// Displays the player's current count of unredeemed gift tickets on a UI badge
    /// (e.g., CanvasChar and CanvasMain in CharSelect) without ever revealing the secret ticket code.
    /// Automatically syncs with the backend via <see cref="ITicketGateway"/>, caches recent results
    /// across canvases to avoid duplicate HTTP calls, and refreshes when returning from the Web Store.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TicketAmountBadgeView : MonoBehaviour
    {
        private struct SharedTicketCountCache
        {
            public string UserId;
            public int UnusedCount;
            public bool HasVerifiedValue;
            public bool WasMockMode;
            public float LastSyncedRealtime;
        }

        [Header("UI Binding")]
        [Tooltip("TextMeshPro label displaying the unredeemed ticket count. Auto-resolved from children if left empty.")]
        [SerializeField] private TMP_Text amountLabel;

        [Tooltip("Optional ticket icon Image tinted gold when unredeemed tickets are available.")]
        [SerializeField] private Image ticketIconImage;

        [SerializeField] private Color activeTicketIconColor = new Color(1f, 0.847f, 0.4f, 1f);
        [SerializeField] private Color defaultTicketIconColor = Color.white;

        [Header("Settings Override (Optional)")]
        [Tooltip("Optional settings override. Leave empty to use the shared TicketSystemSettings asset.")]
        [SerializeField] private TicketSystemSettings settingsOverride;

        [Header("Display Copy (Never Contains Secret Code)")]
        [Tooltip("Displayed while checking unredeemed ticket status with the backend.")]
        [SerializeField] private string loadingText = "...";

        [Tooltip("Format string used when the player holds at least one unredeemed ticket ({0} = count).")]
        [SerializeField] private string hasTicketsFormat =
            "<b>{0}</b>  <color=#666666>|</color>  <size=78%><color=#FFD866>Đổi trên Web</color></size>";

        [Tooltip("Displayed when the backend confirms the player has no unredeemed tickets.")]
        [SerializeField] private string noTicketsText = "<b>0</b>";

        [Tooltip("Displayed when no authenticated session is active.")]
        [SerializeField] private string unauthenticatedText = "--";

        [Tooltip("Displayed when offline and no locally cached ticket is known for this account.")]
        [SerializeField] private string offlineUnknownText = "--";

        [Header("Sync Policy")]
        [Tooltip("Minimum interval in seconds between automatic background refreshes for the same account.")]
        [Range(1f, 30f)]
        [SerializeField] private float refreshCooldownSeconds = 4f;

        private static SharedTicketCountCache _sharedCache;
        private static event Action OnSharedCountChanged;

        private Coroutine _refreshCoroutine;
        private TicketRequestHandle _activeRequestHandle;
        private AuthManager _subscribedAuthManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticStateOnDomainReload()
        {
            _sharedCache = default;
            OnSharedCountChanged = null;
        }

        /// <summary>
        /// Clears the shared ticket count cache so the next active badge queries the backend immediately.
        /// </summary>
        public static void InvalidateSharedCache()
        {
            _sharedCache = default;
        }

        /// <summary>
        /// Returns the last verified available ticket count for the current user (0 if none or not yet synced).
        /// </summary>
        public static int GetCachedAvailableCount(string userId)
        {
            if (!_sharedCache.HasVerifiedValue)
            {
                return 0;
            }

            return string.Equals(_sharedCache.UserId, userId ?? string.Empty, StringComparison.Ordinal)
                ? _sharedCache.UnusedCount
                : 0;
        }

        /// <summary>
        /// Returns true if the shared cache holds a verified count for the given user.
        /// </summary>
        public static bool HasVerifiedCountForUser(string userId)
        {
            return _sharedCache.HasVerifiedValue &&
                   string.Equals(_sharedCache.UserId, userId ?? string.Empty, StringComparison.Ordinal);
        }

        /// <summary>
        /// Updates the shared ticket count immediately (e.g. right after gifting a ticket) and refreshes all active badges.
        /// </summary>
        public static void NotifyTicketCountChanged(string userId, int newAvailableCount, bool isMockMode = false)
        {
            UpdateSharedCacheAndNotify(userId, Mathf.Max(0, newAvailableCount), isMockMode);
        }

        private void Awake()
        {
            ResolveLabelIfUnassigned();
        }

        private void OnEnable()
        {
            ResolveLabelIfUnassigned();
            SubscribeToLifecycleEvents();
            RefreshTicketAmount(forceRefresh: false);
        }

        private void OnDisable()
        {
            UnsubscribeFromLifecycleEvents();
            CancelInFlightRefresh();
        }

        private void OnDestroy()
        {
            UnsubscribeFromLifecycleEvents();
            CancelInFlightRefresh();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || !isActiveAndEnabled)
                return;

            TicketSystemSettings settings = ResolveSettings();
            if (!settings.UseMockApi && !TicketAuthSessionResolver.IsAlreadySignedIn())
                return;

            // Refresh when returning from the browser so a ticket redeemed on the Web Store updates promptly.
            if (HasRefreshCooldownElapsed())
            {
                RefreshTicketAmount(forceRefresh: true);
            }
        }

        /// <summary>
        /// Synchronizes the badge with the backend ticket count or renders a fresh cached result.
        /// </summary>
        public void RefreshTicketAmount(bool forceRefresh = true)
        {
            if (!isActiveAndEnabled || amountLabel == null)
                return;

            TicketSystemSettings settings = ResolveSettings();
            if (settings.UseMockApi)
            {
                RefreshUsingActiveSession(settings, forceRefresh);
                return;
            }

            if (TicketAuthSessionResolver.IsAlreadySignedIn())
            {
                RefreshUsingActiveSession(settings, forceRefresh);
                return;
            }

            TryRestoreSessionOrShowUnauthenticated(settings);
        }

        private void RefreshUsingActiveSession(TicketSystemSettings settings, bool forceRefresh)
        {
            string currentUserId = TicketAuthSessionResolver.GetCurrentUserId();

            if (!forceRefresh && TryDisplayFreshCachedCount(currentUserId, settings.UseMockApi))
                return;

            if (HasStaleCachedCountForUser(currentUserId, settings.UseMockApi))
            {
                DisplayUnusedTicketCount(_sharedCache.UnusedCount);
            }
            else
            {
                SetLabelText(loadingText);
            }

            FetchTicketStatusFromGateway(settings, currentUserId);
        }

        private void TryRestoreSessionOrShowUnauthenticated(TicketSystemSettings settings)
        {
            if (!settings.AutoRestoreSavedSession)
            {
                SetLabelText(unauthenticatedText);
                return;
            }

            AuthManager authManager = AuthManager.Instance;
            if (authManager == null || !authManager.HasPersistedSession())
            {
                SetLabelText(unauthenticatedText);
                return;
            }

            CancelInFlightRefresh();
            SetLabelText(loadingText);

            TicketRequestHandle restoreHandle = new TicketRequestHandle();
            _activeRequestHandle = restoreHandle;

            TicketAuthSessionResolver.TryRestoreSavedSessionIfAvailable(
                allowAutoRestore: true,
                requestHandle: restoreHandle,
                onReady: () =>
                {
                    if (restoreHandle.IsCancelled || !isActiveAndEnabled)
                        return;

                    SubscribeToAuthEvents();
                    RefreshUsingActiveSession(settings, forceRefresh: true);
                },
                onSignInRequired: _ =>
                {
                    if (restoreHandle.IsCancelled || !isActiveAndEnabled)
                        return;

                    SetLabelText(unauthenticatedText);
                });
        }

        private void FetchTicketStatusFromGateway(TicketSystemSettings settings, string currentUserId)
        {
            CancelInFlightRefresh();

            TicketRequestHandle requestHandle = new TicketRequestHandle();
            _activeRequestHandle = requestHandle;

            ITicketGateway gateway = settings.CreateGateway(currentUserId);
            string bearerToken = TicketAuthSessionResolver.GetBearerToken();

            _refreshCoroutine = StartCoroutine(
                gateway.FetchMyTickets(
                    bearerToken,
                    requestHandle,
                    status => HandleMyTicketsReceived(status, requestHandle, currentUserId, settings.UseMockApi)));
        }

        private void HandleMyTicketsReceived(
            MyTicketsStatus status,
            TicketRequestHandle requestHandle,
            string currentUserId,
            bool isMockMode)
        {
            if (requestHandle != _activeRequestHandle || requestHandle.IsCancelled || !isActiveAndEnabled)
                return;

            _refreshCoroutine = null;
            _activeRequestHandle = null;

            if (status != null && status.IsUnauthorized && !isMockMode)
            {
                AuthManager.Instance?.HandleUnauthorizedResponse(401, status.Message);
                return;
            }

            if (status == null || !status.RequestSucceeded)
            {
                ApplyOfflineFallbackOrUnknown(currentUserId);
                return;
            }

            int unusedCount = Mathf.Max(0, status.AvailableCount);
            if (unusedCount <= 0)
            {
                // Keep local storage aligned once the server confirms no unused key remains.
                TicketStorage.ClearSavedCodeForUser(currentUserId);
            }

            UpdateSharedCacheAndNotify(currentUserId, unusedCount, isMockMode);
            DisplayUnusedTicketCount(unusedCount);
        }

        private void ApplyOfflineFallbackOrUnknown(string currentUserId)
        {
            // Uses a discard out-parameter so the locally stored code is never read or exposed.
            bool hasCachedLocalTicket = TicketStorage.TryLoadSavedCodeForUser(currentUserId, out _);
            if (hasCachedLocalTicket)
            {
                DisplayUnusedTicketCount(1);
                return;
            }

            ApplyIconTint(hasUnusedTickets: false);
            SetLabelText(offlineUnknownText);
        }

        private void DisplayUnusedTicketCount(int unusedCount)
        {
            bool hasUnusedTickets = unusedCount > 0;
            ApplyIconTint(hasUnusedTickets);

            if (hasUnusedTickets)
            {
                string formatted = string.IsNullOrWhiteSpace(hasTicketsFormat)
                    ? $"<b>{unusedCount}</b>"
                    : string.Format(hasTicketsFormat, unusedCount);
                SetLabelText(formatted);
                return;
            }

            SetLabelText(noTicketsText);
        }

        private bool TryDisplayFreshCachedCount(string currentUserId, bool isMockMode)
        {
            if (!HasStaleCachedCountForUser(currentUserId, isMockMode))
                return false;

            if (HasRefreshCooldownElapsed())
                return false;

            DisplayUnusedTicketCount(_sharedCache.UnusedCount);
            return true;
        }

        private bool HasStaleCachedCountForUser(string currentUserId, bool isMockMode)
        {
            return _sharedCache.HasVerifiedValue &&
                   _sharedCache.WasMockMode == isMockMode &&
                   string.Equals(_sharedCache.UserId, currentUserId ?? string.Empty, StringComparison.Ordinal);
        }

        private bool HasRefreshCooldownElapsed()
        {
            return Time.realtimeSinceStartup - _sharedCache.LastSyncedRealtime >= refreshCooldownSeconds;
        }

        private static void UpdateSharedCacheAndNotify(string userId, int unusedCount, bool isMockMode)
        {
            _sharedCache = new SharedTicketCountCache
            {
                UserId = userId ?? string.Empty,
                UnusedCount = Mathf.Max(0, unusedCount),
                HasVerifiedValue = true,
                WasMockMode = isMockMode,
                LastSyncedRealtime = Time.realtimeSinceStartup
            };

            OnSharedCountChanged?.Invoke();
        }

        private void SubscribeToLifecycleEvents()
        {
            OnSharedCountChanged -= HandleSharedCountChanged;
            OnSharedCountChanged += HandleSharedCountChanged;
            SubscribeToAuthEvents();
        }

        private void SubscribeToAuthEvents()
        {
            AuthManager currentAuth = AuthManager.Instance;
            if (currentAuth == null || currentAuth == _subscribedAuthManager)
                return;

            UnsubscribeFromAuthEvents();

            _subscribedAuthManager = currentAuth;
            _subscribedAuthManager.OnLoginSuccess += HandleAuthSessionLoggedIn;
            _subscribedAuthManager.OnLoggedOut += HandleAuthSessionLoggedOut;
            _subscribedAuthManager.OnOwnedCharactersUpdated += HandleStoreOrOwnershipUpdated;
            _subscribedAuthManager.OnReturnFromStore += HandleReturnedFromWebStore;
        }

        private void UnsubscribeFromLifecycleEvents()
        {
            OnSharedCountChanged -= HandleSharedCountChanged;
            UnsubscribeFromAuthEvents();
        }

        private void UnsubscribeFromAuthEvents()
        {
            if (_subscribedAuthManager == null)
                return;

            _subscribedAuthManager.OnLoginSuccess -= HandleAuthSessionLoggedIn;
            _subscribedAuthManager.OnLoggedOut -= HandleAuthSessionLoggedOut;
            _subscribedAuthManager.OnOwnedCharactersUpdated -= HandleStoreOrOwnershipUpdated;
            _subscribedAuthManager.OnReturnFromStore -= HandleReturnedFromWebStore;
            _subscribedAuthManager = null;
        }

        private void HandleSharedCountChanged()
        {
            if (!isActiveAndEnabled)
                return;

            TicketSystemSettings settings = ResolveSettings();
            string currentUserId = TicketAuthSessionResolver.GetCurrentUserId();
            if (HasStaleCachedCountForUser(currentUserId, settings.UseMockApi))
            {
                DisplayUnusedTicketCount(_sharedCache.UnusedCount);
            }
        }

        private void HandleAuthSessionLoggedIn(AuthResponse _)
        {
            InvalidateSharedCache();
            if (isActiveAndEnabled)
            {
                RefreshTicketAmount(forceRefresh: true);
            }
        }

        private void HandleAuthSessionLoggedOut()
        {
            InvalidateSharedCache();
            CancelInFlightRefresh();
            if (isActiveAndEnabled)
            {
                ApplyIconTint(hasUnusedTickets: false);
                SetLabelText(unauthenticatedText);
            }
        }

        private void HandleStoreOrOwnershipUpdated()
        {
            if (isActiveAndEnabled && HasRefreshCooldownElapsed())
            {
                RefreshTicketAmount(forceRefresh: true);
            }
        }

        private void HandleReturnedFromWebStore(PendingGameActionData _)
        {
            InvalidateSharedCache();
            if (isActiveAndEnabled)
            {
                RefreshTicketAmount(forceRefresh: true);
            }
        }

        private void CancelInFlightRefresh()
        {
            if (_activeRequestHandle != null)
            {
                _activeRequestHandle.Cancel();
                _activeRequestHandle = null;
            }

            if (_refreshCoroutine != null)
            {
                StopCoroutine(_refreshCoroutine);
                _refreshCoroutine = null;
            }
        }

        private void ResolveLabelIfUnassigned()
        {
            if (amountLabel == null)
            {
                amountLabel = GetComponentInChildren<TMP_Text>(includeInactive: true);
            }
        }

        private TicketSystemSettings ResolveSettings()
        {
            return settingsOverride != null ? settingsOverride : TicketSystemSettings.LoadDefault();
        }

        private void ApplyIconTint(bool hasUnusedTickets)
        {
            if (ticketIconImage == null)
                return;

            ticketIconImage.color = hasUnusedTickets ? activeTicketIconColor : defaultTicketIconColor;
        }

        private void SetLabelText(string value)
        {
            if (amountLabel == null)
                return;

            string nextText = value ?? string.Empty;
            if (string.Equals(amountLabel.text, nextText, StringComparison.Ordinal))
                return;

            amountLabel.text = nextText;
        }
    }
}
