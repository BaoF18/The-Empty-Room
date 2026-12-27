using TER.Auth;
using TER.Story;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Single source of truth for Gift Ticket API endpoints, mock testing mode, and shared UI copy.
    /// Stored at "Assets/The_Empty_Room/ScriptableObjects/Item/TicketSystemSettings.asset" and registered
    /// as a Unity Preloaded Asset so every Ticket Pickup and Settings "My Ticket" button shares one config
    /// in both the Editor and standalone builds via a single checkbox.
    /// </summary>
    [CreateAssetMenu(
        fileName = "TicketSystemSettings",
        menuName = "The Empty Room/Ticket System Settings")]
    public class TicketSystemSettings : ScriptableObject
    {
        public const string DefaultAssetPath = "Assets/The_Empty_Room/ScriptableObjects/Item/TicketSystemSettings.asset";
        public const string DefaultResourcesPath = "TicketSystemSettings";

        [Header("API Mode (Uncheck Once Backend APIs Are Live)")]
        [Tooltip("When checked, uses MockTicketGateway offline. Uncheck to call the real backend APIs below.")]
        [SerializeField] private bool useMockApi = true;

        [Header("Live Backend Endpoints (Combined With AuthManager.ApiBaseUrl)")]
        [Tooltip("POST endpoint called when the player inspects a dropped Gift Ticket.")]
        [SerializeField] private string claimEndpointPath = "/api/tickets/claim";

        [Tooltip("GET endpoint called when the player opens 'My Ticket' in Settings to verify active unused key.")]
        [SerializeField] private string activeKeyEndpointPath = "/api/tickets/my-key";

        [Tooltip("Request timeout in seconds to prevent hanging when Wi-Fi drops.")]
        [Range(3, 30)]
        [SerializeField] private int requestTimeoutSeconds = 10;

        [Header("Single-Player Authentication (Toggleable In Inspector)")]
        [Tooltip("When checked, silently restores a saved 7-day Remember-Me session in Single Player before prompting for login.")]
        [SerializeField] private bool autoRestoreSavedSession = true;

        [Tooltip("When checked, displays an inline login form inside the Ticket popup when the player is not signed in. Uncheck this once a startup login screen is added to the main scene.")]
        [SerializeField] private bool allowInlineLoginWhenUnauthenticated = true;

        [Header("Web Store Handoff")]
        [Tooltip("Optional path appended to AuthConfig.WebsiteUrl (leave blank for SPA root '/' so Vercel serves index.html and handles ?code= SSO).")]
        [SerializeField] private string storeRedeemPath = "";

        [Header("Default Ticket Copy")]
        [SerializeField] private string defaultTicketTitle = "VÉ QUÀ TẶNG";

        [TextArea(3, 6)]
        [SerializeField] private string defaultStaticHint =
            "Vé quà tặng hiếm rơi ra từ thực thể dị thường. Hãy truy cập Web Store để đổi nhân vật đặc biệt cho tài khoản của bạn.";

        [Header("Pickup Dialog Subtitles (ScriptableObjects)")]
        [Tooltip("Subtitle sequence played when the player picks up a Gift Ticket and claims a new key.")]
        [SerializeField] private SubtitleSequenceDefinition claimedSubtitle;

        [Tooltip("Subtitle sequence played when the player already holds an unused key in their account.")]
        [SerializeField] private SubtitleSequenceDefinition alreadyHoldingSubtitle;

        [Tooltip("Subtitle sequence played when the backend key pool is out of stock and a fallback item is granted.")]
        [SerializeField] private SubtitleSequenceDefinition outOfStockSubtitle;

        [Header("UI Visual Theme (Matches Multiplayer Login UI)")]
        [Tooltip("Full-screen backdrop sprite (BackgroundRoomMulti.png).")]
        [SerializeField] private Sprite panelBackgroundSprite;

        [Tooltip("Top fading black header banner sprite (JoinRoomSprite -> file cover - 3_0).")]
        [SerializeField] private Sprite headerBannerSprite;

        [Tooltip("Folder-tab input/code field sprite (file cover - 4 -> file cover - 4_0).")]
        [SerializeField] private Sprite folderFieldSprite;

        [Tooltip("Primary solid black button sprite (file cover - 4 -> file cover - 4_2).")]
        [SerializeField] private Sprite primaryButtonSprite;

        [Tooltip("Secondary gray bar button sprite (JoinRoomSprite -> file cover - 3_1).")]
        [SerializeField] private Sprite secondaryButtonSprite;

        [Header("Demo Cheat Code (Uncheck Before Public Release)")]
        [Tooltip("When checked, typing the cheat code below while playing drops a Gift Ticket directly in front of the player.")]
        [SerializeField] private bool enableTicketCheatCode = true;

        [Tooltip("Alphanumeric cheat code typed during gameplay to spawn a Gift Ticket (case-insensitive).")]
        [SerializeField] private string cheatSpawnTicketCode = "ticket";

        [Tooltip("World ticket prefab spawned by the cheat code (CouponTicket.prefab).")]
        [SerializeField] private GameObject cheatTicketPrefab;

        [Header("Drop VFX Override (Optional)")]
        [Tooltip("Optional custom VFX prefab (ParticleSystem or VFX Graph) spawned upright at dropped tickets instead of the procedural golden beacon. Leave empty to use the built-in HDRP golden beacon.")]
        [SerializeField] private GameObject customDropVfxPrefab;

        [Header("Mock Testing Configuration (Used Only When Use Mock Api Is Checked)")]
        [SerializeField] private MockTicketScenario mockScenario = MockTicketScenario.ClaimNewKey;
        [SerializeField] private string mockGiftCode = "TER-GOLD-2026";
        [Range(0f, 5f)]
        [SerializeField] private float mockDelaySeconds = 0.6f;

        private static TicketSystemSettings _cachedDefault;

        public bool UseMockApi => useMockApi;
        public string ClaimEndpointPath => claimEndpointPath;
        public string ActiveKeyEndpointPath => activeKeyEndpointPath;
        public int RequestTimeoutSeconds => requestTimeoutSeconds;
        public bool AutoRestoreSavedSession => autoRestoreSavedSession;
        public bool AllowInlineLoginWhenUnauthenticated => allowInlineLoginWhenUnauthenticated;
        public string StoreRedeemPath => storeRedeemPath;
        public string DefaultTicketTitle => defaultTicketTitle;
        public string DefaultStaticHint => defaultStaticHint;
        public SubtitleSequenceDefinition ClaimedSubtitle => claimedSubtitle;
        public SubtitleSequenceDefinition AlreadyHoldingSubtitle => alreadyHoldingSubtitle;
        public SubtitleSequenceDefinition OutOfStockSubtitle => outOfStockSubtitle;
        public Sprite PanelBackgroundSprite => panelBackgroundSprite;
        public Sprite HeaderBannerSprite => headerBannerSprite;
        public Sprite FolderFieldSprite => folderFieldSprite;
        public Sprite PrimaryButtonSprite => primaryButtonSprite;
        public Sprite SecondaryButtonSprite => secondaryButtonSprite;
        public bool EnableTicketCheatCode => enableTicketCheatCode;
        public string CheatSpawnTicketCode => cheatSpawnTicketCode;
        public GameObject CheatTicketPrefab => cheatTicketPrefab;
        public GameObject CustomDropVfxPrefab => customDropVfxPrefab;
        public MockTicketScenario MockScenario => mockScenario;
        public string MockGiftCode => mockGiftCode;
        public float MockDelaySeconds => mockDelaySeconds;

        private void OnEnable()
        {
            // Automatically registers the asset when loaded via Preloaded Assets or scene serialization.
            if (!string.IsNullOrEmpty(name))
            {
                _cachedDefault = this;
            }
        }

        /// <summary>
        /// Loads the shared settings asset (Preloaded Asset, Editor path, or Resources fallback),
        /// or creates an in-memory default if no asset exists yet.
        /// </summary>
        public static TicketSystemSettings LoadDefault()
        {
            if (_cachedDefault != null)
                return _cachedDefault;

#if UNITY_EDITOR
            _cachedDefault = UnityEditor.AssetDatabase.LoadAssetAtPath<TicketSystemSettings>(DefaultAssetPath);
            if (_cachedDefault != null)
                return _cachedDefault;
#endif

            _cachedDefault = Resources.Load<TicketSystemSettings>(DefaultResourcesPath);
            if (_cachedDefault != null)
                return _cachedDefault;

            _cachedDefault = CreateInstance<TicketSystemSettings>();
            return _cachedDefault;
        }

        /// <summary>
        /// Creates the appropriate <see cref="ITicketGateway"/> (Mock or Live HTTP) based on current settings.
        /// </summary>
        public ITicketGateway CreateGateway(string currentUserId = null)
        {
            if (useMockApi)
            {
                return new MockTicketGateway(mockScenario, mockGiftCode, mockDelaySeconds, currentUserId);
            }

            return new HttpTicketGateway(
                AuthManager.ApiBaseUrl,
                claimEndpointPath,
                activeKeyEndpointPath,
                requestTimeoutSeconds);
        }
    }
}
