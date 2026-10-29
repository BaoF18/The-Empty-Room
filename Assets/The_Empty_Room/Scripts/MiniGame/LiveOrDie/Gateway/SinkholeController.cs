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

    private Material originalFloorMaterial;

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

    // === BẬT RADIO NGHE NGÓNG SỰ KIỆN CẮM CỜ CỦA KIỆT ===
    private void OnEnable()
    {
        GameFlagStore.FlagSet += HandleFlagSet;
    }

    private void OnDisable()
    {
        GameFlagStore.FlagSet -= HandleFlagSet;
    }

    private void HandleFlagSet(string flagName)
    {
        // Nếu nghe thấy ai đó cắm cờ phá đảo hố sụt, lập tức khóa hố và hiện chìa khóa!
        if (flagName == "Sinkhole_Cleared")
        {
            LockSinkhole();
        }
    }
    // ====================================================

    private void Start()
    {
        playerInventory = Object.FindFirstObjectByType<Inventory>();
        flagStore = GameFlagStore.FindActiveStore();
        audioSource = GetComponent<AudioSource>();

        if (floorRenderer != null)
        {
            originalFloorMaterial = floorRenderer.material;
        }

        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = false;
        if (warningTriggerArea != null) warningTriggerArea.enabled = false;

        if (rewardKey3Object != null) rewardKey3Object.SetActive(false);

        // Vẫn giữ kiểm tra lúc Start phòng trường hợp Load Game từ file save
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

    private void LockSinkhole()
    {
        isHoleActive = true;

        if (floorRenderer != null && originalFloorMaterial != null)
            floorRenderer.material = originalFloorMaterial;

        if (floorCollider != null)
            floorCollider.isTrigger = false;

        if (subtitleTriggerZone != null) subtitleTriggerZone.enabled = true;
        if (warningTriggerArea != null) warningTriggerArea.enabled = true;

        // Bật (Hiện) chìa khóa lên cho người chơi lụm
        if (rewardKey3Object != null) rewardKey3Object.SetActive(true);

        Debug.Log("<color=cyan>SINKHOLE LOCKED: Restored original material, enabled subtitles, and spawned reward key.</color>");
    }

    private void OnTriggerEnter(Collider other)
    {
        bool isCleared = flagStore != null && flagStore.Has("Sinkhole_Cleared");

        if (isHoleActive && !isCleared && other.CompareTag("Player"))
        {
            Debug.Log("<color=magenta>PLAYER FELL: Transitioning to minigame...</color>");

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

            SceneManager.LoadScene(minigameSceneName);
        }
    }
}