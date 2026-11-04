using UnityEngine;
using TER.Items;
using TER.Flags;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(AudioSource))]
public class SinkholeController : MonoBehaviour
{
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

    private bool isHoleActive = false;
    private Inventory playerInventory;
    private GameFlagStore flagStore;

    // === EVENT LISTENER FOR GLOBAL FLAGS ===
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
    // =======================================

    private void Start()
    {
        playerInventory = Object.FindFirstObjectByType<Inventory>();
        flagStore = GameFlagStore.FindActiveStore();
        audioSource = GetComponent<AudioSource>();

        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = false;
        if (warningTriggerArea != null) warningTriggerArea.enabled = false;

        if (rewardKey3Object != null) rewardKey3Object.SetActive(false);

        if (PlayerPrefs.GetInt("DTH_RemoveStartingKeys", 0) == 1)
        {
            RemoveStartingKeyPickups();
            PlayerPrefs.DeleteKey("DTH_RemoveStartingKeys");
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

    private void Update()
    {
        if (!isHoleActive)
        {
            if (CheckPlayerHasKeys() || Input.GetKeyDown(KeyCode.K))
            {
                ActivateSinkhole();
            }
        }
    }

    private bool CheckPlayerHasKeys()
    {
        if (playerInventory == null || requiredKey1 == null || requiredKey2 == null)
            return false;

        return playerInventory.Has(requiredKey1) && playerInventory.Has(requiredKey2);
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

        // Enable the warning subtitles to prevent the player from attempting to jump in again
        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = true;
        if (warningTriggerArea != null) warningTriggerArea.enabled = true;

        // Reveal the reward key to the player
        if (rewardKey3Object != null) rewardKey3Object.SetActive(true);

        Debug.Log("<color=cyan>SINKHOLE LOCKED: Maintained void material, collider solidified, subtitles enabled, and reward key spawned.</color>");
    }

    private void OnTriggerEnter(Collider other)
    {
        bool isCleared = flagStore != null && flagStore.Has("Sinkhole_Cleared");

        if (isHoleActive && !isCleared && other.CompareTag("Player"))
        {
            Debug.Log("<color=magenta>PLAYER FELL: Transitioning to minigame...</color>");

            if (CheckPlayerHasKeys())
            {
                MissionManager missionManager =
                    Object.FindFirstObjectByType<MissionManager>();
                missionManager?.SaveProgressForSceneReturn();
            }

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

            GameSceneManager.Load(minigameSceneName);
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
        TER.Items.ItemPickup[] pickups = Object.FindObjectsByType<TER.Items.ItemPickup>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (TER.Items.ItemPickup pickup in pickups)
        {
            if (pickup == null || pickup.Item == null)
                continue;

            string itemId = pickup.Item.Id;
            if (itemId != "key_1" && itemId != "key_2")
                continue;

            pickup.gameObject.SetActive(false);
            Destroy(pickup.gameObject);
        }
    }
}
