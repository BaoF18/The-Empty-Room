using TER.Flags;
using TER.Interaction;
using TER.Items;
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;
using UnityEngine.UI;

public class LockpickInteraction : MonoBehaviour, IInteractable
{
    [Header("Minigame")]
    [SerializeField] private GameObject minigameRoot;
    [SerializeField] private GameObject minigamePrefab;
    [SerializeField] private string unlockFlag = "team_lock_open";
    [SerializeField] private string prompt = "Nhấn E — Cạy khóa";

    [Header("Chest")]
    [SerializeField] private ItemDefinition loot;
    [SerializeField] private Animator animator;
    [SerializeField] private string openTrigger = "Open";
    [Tooltip("Item đặt sẵn trong hòm (tắt sẵn). Mở khóa sẽ bật và nhả ra.")]
    [SerializeField] private GameObject lootObject;
    [Tooltip("Nếu không có Loot Object thì spawn prefab này.")]
    [SerializeField] private GameObject lootPickupPrefab;
    [SerializeField] private Transform lootSpawnPoint;
    [SerializeField] private Vector3 lootSpawnOffset = new Vector3(0f, 0.35f, 0.25f);
    [SerializeField] private Vector3 lootPopVelocity = new Vector3(0f, 2.2f, 0.35f);
    [SerializeField] private float lootSpawnDelay = 2f;

    [Header("UI (optional)")]
    [SerializeField] private GameObject interactUiRoot;
    [SerializeField] private Button interactButton;
    [SerializeField] private bool showCursorWhenMinigameOpen = true;

    private LockPick lockPick;
    private Canvas minigameCanvas;
    private PlayerInputReader inputReader;
    private GameFlagStore flags;
    private bool isMinigameOpen;
    private bool solved;
    private bool lootGiven;
    private int openedFrame = -1;

    public string Prompt
    {
        get
        {
            if (solved)
                return "Đã mở khóa";

            return prompt;
        }
    }

    public void BindMinigame(GameObject prefab, string flag)
    {
        minigamePrefab = prefab;

        if (!string.IsNullOrEmpty(flag))
            unlockFlag = flag;

        EnsureMinigame();

        if (minigameRoot != null && !isMinigameOpen)
            minigameRoot.SetActive(false);
    }

    private void Awake()
    {
        EnsureWorldCollider();
        EnsureMinigame();

        if (interactUiRoot != null)
            interactUiRoot.SetActive(false);

        if (minigameRoot != null)
            minigameRoot.SetActive(false);

        if (interactButton != null)
            interactButton.onClick.AddListener(OpenFromUi);

        if (lootObject != null)
            lootObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (interactButton != null)
            interactButton.onClick.RemoveListener(OpenFromUi);

        UnsubscribeCancel();

        if (lockPick != null)
            lockPick.Unlocked -= HandleUnlocked;

        CancelInvoke(nameof(SpawnLoot));
    }

    public bool CanInteract(InteractionContext context)
    {
        return !solved && !isMinigameOpen && minigameRoot != null;
    }

    public void Interact(InteractionContext context)
    {
        if (!CanInteract(context))
            return;

        BindPlayer(context.Player);
        OpenMinigame(context.Player);
    }

    public void OpenMinigame(GameObject player = null)
    {
        if (solved || isMinigameOpen)
            return;

        EnsureMinigame();
        if (minigameRoot == null)
            return;

        isMinigameOpen = true;
        openedFrame = Time.frameCount;

        if (interactUiRoot != null)
            interactUiRoot.SetActive(false);

        PrepareCanvas();
        minigameRoot.SetActive(true);

        PlayerInteractionLock.SetBusy(true);
        SetCursor(showCursorWhenMinigameOpen);

        if (player != null)
        {
            BindPlayer(player);
            SubscribeCancel();
        }

        if (lockPick != null)
            lockPick.BeginPlay();
    }

    public void CloseMinigame()
    {
        if (!isMinigameOpen)
            return;

        isMinigameOpen = false;

        if (lockPick != null)
            lockPick.EndPlay();

        if (minigameRoot != null)
            minigameRoot.SetActive(false);

        UnsubscribeCancel();
        PlayerInteractionLock.SetBusy(false);
        SetCursor(false);
    }

    private void OpenFromUi()
    {
        PlayerMovementController player = FindFirstObjectByType<PlayerMovementController>();
        OpenMinigame(player != null ? player.gameObject : null);
    }

    private void HandleUnlocked()
    {
        solved = true;

        if (!string.IsNullOrEmpty(unlockFlag) && flags != null)
            flags.Set(unlockFlag);

        PlayOpenAnimation();
        CloseMinigame();

        if (lootSpawnDelay <= 0f)
            SpawnLoot();
        else
            Invoke(nameof(SpawnLoot), lootSpawnDelay);
    }

    private void BindPlayer(GameObject player)
    {
        if (player == null)
            return;

        inputReader = player.GetComponent<PlayerInputReader>();
        flags = player.GetComponent<GameFlagStore>();
    }

    private void PlayOpenAnimation()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator == null || string.IsNullOrEmpty(openTrigger))
            return;

        animator.SetTrigger(openTrigger);
    }

    private void SpawnLoot()
    {
        if (lootGiven)
            return;

        GetSpawnPose(out Vector3 position, out Quaternion rotation);

        GameObject spawned = null;
        if (lootObject != null)
        {
            spawned = lootObject;
            spawned.transform.SetParent(null, true);
            spawned.transform.SetPositionAndRotation(position, rotation);
            spawned.SetActive(true);
        }
        else if (lootPickupPrefab != null)
        {
            spawned = Instantiate(lootPickupPrefab, position, rotation);
        }
        else if (loot != null)
        {
            spawned = CreateFallbackPickup(position, rotation);
        }

        if (spawned == null)
            return;

        ItemPickup pickup = spawned.GetComponent<ItemPickup>();
        if (pickup == null)
            pickup = spawned.AddComponent<ItemPickup>();

        if (loot != null)
            pickup.Item = loot;

        EnsurePickupCollider(spawned);
        ApplyPop(spawned);
        lootGiven = true;
    }

    private void GetSpawnPose(out Vector3 position, out Quaternion rotation)
    {
        if (lootSpawnPoint != null)
        {
            position = lootSpawnPoint.position;
            rotation = lootSpawnPoint.rotation;
            return;
        }

        position = transform.position + transform.TransformVector(lootSpawnOffset);
        rotation = transform.rotation;
    }

    private GameObject CreateFallbackPickup(Vector3 position, Quaternion rotation)
    {
        GameObject spawned = GameObject.CreatePrimitive(PrimitiveType.Cube);
        spawned.name = loot != null ? loot.DisplayName : "Loot";
        spawned.transform.SetPositionAndRotation(position, rotation);
        spawned.transform.localScale = Vector3.one * 0.2f;
        return spawned;
    }

    private static void EnsurePickupCollider(GameObject spawned)
    {
        if (spawned.GetComponentInChildren<Collider>() != null)
            return;

        SphereCollider sphere = spawned.AddComponent<SphereCollider>();
        sphere.radius = 0.25f;
    }

    private void ApplyPop(GameObject spawned)
    {
        if (lootPopVelocity.sqrMagnitude < 0.0001f)
            return;

        Rigidbody body = spawned.GetComponent<Rigidbody>();
        if (body == null)
            return;

        body.AddForce(transform.TransformDirection(lootPopVelocity), ForceMode.VelocityChange);
    }

    private void HandleCancel()
    {
        if (!isMinigameOpen)
            return;

        if (Time.frameCount <= openedFrame)
            return;

        CloseMinigame();
    }

    private void EnsureMinigame()
    {
        if (minigameRoot == null && minigamePrefab != null)
            minigameRoot = Instantiate(minigamePrefab);

        if (minigameRoot == null)
            return;

        if (minigameCanvas == null)
            minigameCanvas = minigameRoot.GetComponent<Canvas>();

        if (lockPick == null)
        {
            lockPick = minigameRoot.GetComponentInChildren<LockPick>(true);
            if (lockPick != null)
                lockPick.Unlocked += HandleUnlocked;
        }
    }

    private void EnsureWorldCollider()
    {
        if (GetComponent<Collider>() != null)
            return;

        if (GetComponent<RectTransform>() != null)
            return;

        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        box.size = Vector3.one;
    }

    private void PrepareCanvas()
    {
        if (minigameCanvas == null)
            return;

        // minigameCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // minigameCanvas.sortingOrder = 100;

        if (lockPick != null && lockPick.cam == null)
            lockPick.cam = Camera.main;
    }

    private void SubscribeCancel()
    {
        if (inputReader == null)
            return;

        inputReader.OnCancelPressed -= HandleCancel;
        inputReader.OnCancelPressed += HandleCancel;
    }

    private void UnsubscribeCancel()
    {
        if (inputReader == null)
            return;

        inputReader.OnCancelPressed -= HandleCancel;
    }

    private static void SetCursor(bool visible)
    {
        Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = visible;
    }
}
