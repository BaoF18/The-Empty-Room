using UnityEngine;
using TER.Items;
using TER.Flags;
using UnityEngine.SceneManagement;

public class SinkholeController : MonoBehaviour
{
    [Header("Key Requirements")]
    public ItemDefinition requiredKey1;
    public ItemDefinition requiredKey2;

    [Header("Sinkhole Visuals")]
    public MeshRenderer floorRenderer;
    public Material blackHoleMaterial;
    public BoxCollider floorCollider;

    [Header("Story Interaction")]
    [Tooltip("Assign the SubtitleTriggerZone script here.")]
    public MonoBehaviour subtitleTriggerZone;
    [Tooltip("Secondary trigger used to display the warning subtitle.")]
    public BoxCollider warningTriggerArea;

    [Header("Scene Transition")]
    public string minigameSceneName = "LiveOrDie 1";

    private bool isHoleActive = false;
    private Inventory playerInventory;
    private GameFlagStore flagStore;

    private void Start()
    {
        playerInventory = Object.FindFirstObjectByType<Inventory>();

        // Retrieve the active flag store instance dynamically
        flagStore = GameFlagStore.FindActiveStore();

        // Disable subtitle triggers by default
        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = false;
        if (warningTriggerArea != null) warningTriggerArea.enabled = false;

        // Verify if the sinkhole challenge has already been completed globally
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

        if (floorRenderer != null && blackHoleMaterial != null) floorRenderer.material = blackHoleMaterial;
        if (floorCollider != null) floorCollider.isTrigger = true;

        Debug.Log("<color=red>SINKHOLE OPENED!</color>");
    }

    private void LockSinkhole()
    {
        isHoleActive = true;

        if (floorRenderer != null && blackHoleMaterial != null) floorRenderer.material = blackHoleMaterial;
        if (floorCollider != null) floorCollider.isTrigger = false;

        // Enable the subtitle interaction components
        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = true;
        if (warningTriggerArea != null) warningTriggerArea.enabled = true;

        Debug.Log("<color=cyan>SINKHOLE LOCKED: Converted to solid floor and enabled subtitles.</color>");
    }

    private void OnTriggerEnter(Collider other)
    {
        bool isCleared = flagStore != null && flagStore.Has("Sinkhole_Cleared");

        // Proceed only if the hole is active, not yet cleared, and the colliding object is the Player
        if (isHoleActive && !isCleared && other.CompareTag("Player"))
        {
            Debug.Log("<color=magenta>PLAYER FELL: Transitioning to minigame...</color>");

            // PlayerPrefs is retained explicitly for float coordinates and string scene names 
            // since GameFlagStore only handles boolean state validations.
            PlayerPrefs.SetFloat("ReturnPosX", other.transform.position.x);
            PlayerPrefs.SetFloat("ReturnPosY", other.transform.position.y + 4f);
            PlayerPrefs.SetFloat("ReturnPosZ", other.transform.position.z);
            PlayerPrefs.SetString("ReturnScene", SceneManager.GetActiveScene().name);
            PlayerPrefs.Save();

            SceneManager.LoadScene(minigameSceneName);
        }
    }
}