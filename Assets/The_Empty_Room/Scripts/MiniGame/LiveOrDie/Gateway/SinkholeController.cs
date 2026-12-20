using System.Collections.Generic;
using UnityEngine;
using TER.Items;
using TER.Flags;
using TER.Radar;
using TER.TDKHOA.SaveSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(AudioSource))]
public class SinkholeController : MonoBehaviour
{
    public const string InventoryPersistenceKey = "TER.TDKHOA.Inventory.V1";
    public const string MinigameInventoryBackupKey = "LiveOrDie_SavedInventory";

    /// <summary>
    /// In-memory ScriptableObject cache of the player's inventory before entering LiveOrDie.
    /// Survives scene transitions and guarantees full restoration even for items missing from InventoryCatalog.
    /// </summary>
    public static readonly List<ItemDefinition> CachedPreMinigameItems = new List<ItemDefinition>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        CachedPreMinigameItems.Clear();
    }

    [System.Serializable]
    private class SavedInventoryPayload
    {
        public List<string> itemIds = new List<string>();
    }
    [Header("Key Requirements")]
    public ItemDefinition requiredKey1;
    public ItemDefinition requiredKey2;

    [Header("Sinkhole Visuals")]
    public MeshRenderer floorRenderer;
    public Material blackHoleMaterial;
    public BoxCollider floorCollider;

    [Header("Audio Setup")]
    public AudioClip holeOpenSound;
    private AudioSource audioSource;

    [Header("Story Interaction (Kiệt's Subtitle)")]
    public MonoBehaviour subtitleTriggerZone;
    public BoxCollider warningTriggerArea;

    [Header("Scene Transition & Rewards")]
    public string minigameSceneName = "LiveOrDie 1";
    public Transform returnSpawnPoint;

    [Tooltip("Assign the Key 3 GameObject (spawned inside this prefab) to activate upon clearing.")]
    public GameObject rewardKey3Object;

    [Header("Radar Marker")]
    [Tooltip("Optional RadarPing on this sinkhole. Disabled until the sinkhole opens, then shown as an important exclamation marker.")]
    [SerializeField] private RadarPing radarPing;
    [Tooltip("Exclamation mark icon displayed on the radar map once the sinkhole opens.")]
    [SerializeField] private Sprite sinkholeRadarIcon;
    [SerializeField] private string sinkholeRadarLabel = "Sinkhole";
    [SerializeField] private float sinkholeRadarIconSize = 20f;
    [SerializeField] private bool pinSinkholeWhenOffscreen = true;

    private bool isHoleActive = false;
    private bool hasStartedTransition = false;
    private Inventory playerInventory;
    private GameFlagStore flagStore;

    // === PERFORMANCE & SYNC OPTIMIZATION ===
    private float initializationTimer = 0f;
    private const float LOAD_GRACE_PERIOD = 1.5f;
    // =======================================

    private void Awake()
    {
        if (radarPing == null)
            radarPing = GetComponent<RadarPing>();

        // Keep the sinkhole hidden on the radar until both required buttons open it.
        if (radarPing != null)
            radarPing.enabled = false;
    }

    private void OnEnable()
    {
        GameFlagStore.FlagSet += HandleFlagSet;
    }

    private void OnDisable()
    {
        GameFlagStore.FlagSet -= HandleFlagSet;
    }

    /// <summary>
    /// Listens for the flag event broadcasted upon clearing the minigame.
    /// Locks the sinkhole and spawns the reward key immediately when the flag is set.
    /// </summary>
    private void HandleFlagSet(string flagName)
    {
        if (flagName == "Sinkhole_Cleared")
        {
            LockSinkhole();
        }
    }

    private void Start()
    {
        // PERFORMANCE FIX: Do NOT fetch the player's inventory here. On faster machines, 
        // the sinkhole might initialize before the player spawns, causing null references.
        // It is now dynamically fetched via Lazy Initialization in CheckPlayerHasKeys().

        flagStore = GameFlagStore.FindActiveStore();
        audioSource = GetComponent<AudioSource>();
        AudioManager.RegisterManagedSource(audioSource, AudioType.SFX);

        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = false;
        if (warningTriggerArea != null) warningTriggerArea.enabled = false;

        if (rewardKey3Object != null) rewardKey3Object.SetActive(false);

        if (TER.SaveSystem.SaveAccountScope.GetInt("DTH_RemoveStartingKeys", 0) == 1)
        {
            RemoveStartingKeyPickups();
            TER.SaveSystem.SaveAccountScope.DeleteKey("DTH_RemoveStartingKeys");
            PlayerPrefs.Save();
        }

        if (PlayerPrefs.GetInt("Sinkhole_Cleared", 0) == 1)
        {
            PlayerPrefs.DeleteKey("Sinkhole_Cleared");
            PlayerPrefs.Save();
            flagStore?.Set("Sinkhole_Cleared");
            LockSinkhole();
            return;
        }

        // Verify if the sinkhole challenge has already been completed globally (e.g., loading a save file)
        if (flagStore != null && flagStore.Has("Sinkhole_Cleared"))
        {
            LockSinkhole();
        }
    }

    private void FixedUpdate()
    {
        // Wait for the scene, network, and player entities to fully synchronize on varying hardware specs
        if (initializationTimer < LOAD_GRACE_PERIOD)
        {
            initializationTimer += Time.fixedDeltaTime;
            return;
        }

        if (!isHoleActive)
        {
            // OPTIMIZATION: Heavy polling logic is shifted to FixedUpdate for a consistent performance footprint.
            if (CheckPlayerHasKeys())
            {
                ActivateSinkhole();
            }
        }
    }

    private bool CheckPlayerHasKeys()
    {
        // Prefer the Player-tagged object's Inventory so stray Inventory components on other objects cannot shadow it.
        if (playerInventory == null)
        {
            playerInventory = FindPlayerInventory();
            if (playerInventory == null) return false;
        }

        if (requiredKey1 == null || requiredKey2 == null)
            return false;

        return playerInventory.Has(requiredKey1) && playerInventory.Has(requiredKey2);
    }

    private static Inventory FindPlayerInventory()
    {
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null)
        {
            Inventory taggedInventory = playerObject.GetComponent<Inventory>()
                ?? playerObject.GetComponentInChildren<Inventory>()
                ?? playerObject.GetComponentInParent<Inventory>();

            if (taggedInventory != null)
                return taggedInventory;
        }

        return Object.FindFirstObjectByType<Inventory>();
    }

    private void ActivateSinkhole()
    {
        isHoleActive = true;

        if (floorRenderer != null && blackHoleMaterial != null)
            floorRenderer.material = blackHoleMaterial;

        if (floorCollider != null)
            floorCollider.isTrigger = true;

        if (holeOpenSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(holeOpenSound);
        }

        SetSinkholeRadarPingActive(true);

        Debug.Log("<color=red>SINKHOLE OPENED!</color>");
    }

    /// <summary>
    /// Secures the sinkhole after completion. Keeps the visual void effect to indicate danger, 
    /// but solidifies the collider, enables story warnings, and provides the reward.
    /// </summary>
    private void LockSinkhole()
    {
        isHoleActive = true;

        // Maintain the black hole material to visually indicate the danger is still present,
        // but make the collider solid so the player can safely walk over it.
        if (floorRenderer != null && blackHoleMaterial != null)
            floorRenderer.material = blackHoleMaterial;

        if (floorCollider != null)
            floorCollider.isTrigger = false;

        // Hide the important radar ping once the sinkhole challenge has been cleared.
        SetSinkholeRadarPingActive(false);

        // Enable the warning subtitles to prevent the player from attempting to jump in again
        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = true;
        if (warningTriggerArea != null) warningTriggerArea.enabled = true;

        // Reveal the reward key to the player
        if (rewardKey3Object != null) rewardKey3Object.SetActive(true);

        Debug.Log("<color=cyan>SINKHOLE LOCKED: Maintained void material, collider solidified, subtitles enabled, and reward key spawned.</color>");
    }

    private void SetSinkholeRadarPingActive(bool active)
    {
        if (!active)
        {
            if (radarPing != null)
                radarPing.enabled = false;
            return;
        }

        if (radarPing == null)
        {
            radarPing = GetComponent<RadarPing>();
            if (radarPing == null)
                radarPing = gameObject.AddComponent<RadarPing>();
        }

        radarPing.Category = RadarCategory.Story;
        if (!string.IsNullOrWhiteSpace(sinkholeRadarLabel))
            radarPing.Label = sinkholeRadarLabel;
        if (sinkholeRadarIcon != null)
            radarPing.Icon = sinkholeRadarIcon;
        if (sinkholeRadarIconSize > 0f)
            radarPing.IconSize = sinkholeRadarIconSize;
        radarPing.PinWhenOffscreen = pinSinkholeWhenOffscreen;
        radarPing.enabled = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        // GUARD CLAUSE: Ignore physical triggers during the initial loading phase to prevent instant-death bugs.
        if (initializationTimer < LOAD_GRACE_PERIOD) return;

        bool isCleared = flagStore != null && flagStore.Has("Sinkhole_Cleared");

        if (isHoleActive && !isCleared && !hasStartedTransition && other.CompareTag("Player"))
        {
            hasStartedTransition = true;
            Debug.Log("<color=magenta>PLAYER FELL: Transitioning to minigame...</color>");

            if (CheckPlayerHasKeys())
            {
                MissionManager missionManager =
                    Object.FindFirstObjectByType<MissionManager>();
                missionManager?.SaveProgressForSceneReturn();
            }

            // Save current inventory to both LocalSaveSystem and a dedicated PlayerPrefs backup
            // so InventoryPresistence cannot overwrite it with an empty list during LiveOrDie.
            LocalSaveSystem localSaveSystem = Object.FindFirstObjectByType<LocalSaveSystem>();
            localSaveSystem?.UIButton_SaveGame();
            BackupInventoryBeforeMinigame();

            ClearInventoryBeforeMinigame();

            if (returnSpawnPoint != null)
            {
                PlayerPrefs.SetFloat("ReturnPosX", returnSpawnPoint.position.x);
                PlayerPrefs.SetFloat("ReturnPosY", returnSpawnPoint.position.y);
                PlayerPrefs.SetFloat("ReturnPosZ", returnSpawnPoint.position.z);
            }
            else
            {
                PlayerPrefs.SetFloat("ReturnPosX", other.transform.position.x);
                PlayerPrefs.SetFloat("ReturnPosY", other.transform.position.y + 4f);
                PlayerPrefs.SetFloat("ReturnPosZ", other.transform.position.z);
            }

            PlayerPrefs.SetString("ReturnScene", SceneManager.GetActiveScene().name);
            PlayerPrefs.Save();

            GameLiveOrDieManager.ClearRuleIntroSkipFlag();
            GameSceneManager.Load(minigameSceneName);
        }
    }

    private void BackupInventoryBeforeMinigame()
    {
        if (playerInventory == null)
        {
            playerInventory = FindPlayerInventory();
        }

        SavedInventoryPayload payload = new SavedInventoryPayload();
        CachedPreMinigameItems.Clear();

        if (playerInventory != null)
        {
            for (int i = 0; i < playerInventory.Items.Count; i++)
            {
                ItemDefinition item = playerInventory.Items[i];
                if (item != null)
                {
                    CachedPreMinigameItems.Add(item);

                    if (!string.IsNullOrWhiteSpace(item.Id))
                    {
                        payload.itemIds.Add(item.Id);
                    }
                }
            }
        }

        string json = payload.itemIds.Count > 0
            ? JsonUtility.ToJson(payload)
            : TER.SaveSystem.SaveAccountScope.GetString(InventoryPersistenceKey, string.Empty);

        if (!string.IsNullOrWhiteSpace(json))
        {
            TER.SaveSystem.SaveAccountScope.SetString(MinigameInventoryBackupKey, json);
            PlayerPrefs.Save();
        }
    }

    private void ClearInventoryBeforeMinigame()
    {
        if (playerInventory == null)
            return;

        InventoryPresistence persistence =
            playerInventory.GetComponent<InventoryPresistence>();
        if (persistence != null)
        {
            persistence.ClearSavedInventory();
            return;
        }

        while (playerInventory.Items.Count > 0)
            playerInventory.Remove(playerInventory.Items[0]);
    }

    private static void RemoveStartingKeyPickups()
    {
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        Transform playerTransform = playerObject != null ? playerObject.transform : null;
        TER.TDKHOA.Items.HeldItemController heldItemController = playerObject != null
            ? (playerObject.GetComponent<TER.TDKHOA.Items.HeldItemController>()
                ?? playerObject.GetComponentInChildren<TER.TDKHOA.Items.HeldItemController>(true))
            : Object.FindFirstObjectByType<TER.TDKHOA.Items.HeldItemController>();

        TER.Items.ItemPickup[] pickups = Object.FindObjectsByType<TER.Items.ItemPickup>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (TER.Items.ItemPickup pickup in pickups)
        {
            if (pickup == null || pickup.Item == null)
                continue;

            // Never destroy cached held-item templates or active held visuals attached to the player.
            if (playerTransform != null && pickup.transform.IsChildOf(playerTransform))
                continue;

            string itemId = pickup.Item.Id;
            if (itemId != "key_1" && itemId != "key_2")
                continue;

            // Cache the scene-scaled held visual template before removing the world pickup.
            heldItemController?.RegisterTemplate(pickup);

            pickup.gameObject.SetActive(false);
            Destroy(pickup.gameObject);
        }
    }
}