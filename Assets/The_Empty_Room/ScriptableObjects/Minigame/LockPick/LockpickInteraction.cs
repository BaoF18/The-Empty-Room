using TER.Flags;
using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Networking;
using TER.Story;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class LockpickInteraction : MonoBehaviour, IInteractable
{
    [Header("Minigame")]
    [SerializeField] private GameObject minigameRoot;
    [SerializeField] private GameObject minigamePrefab;
    [SerializeField] private string unlockFlag = "team_lock_open";
    [SerializeField] private string prompt = "Nhấn E — Cạy khóa";
    [SerializeField] private InteractionGate requirement;

    [Header("UI (optional)")]
    [SerializeField] private GameObject interactUiRoot;
    [SerializeField] private Button interactButton;
    [SerializeField] private bool showCursorWhenMinigameOpen = true;
    [Tooltip("Shown while the lockpick minigame is open. Assign your own hint object. Empty text is set to Tab — thoát.")]
    [SerializeField] private GameObject tabExitHint;

    private LockPick lockPick;
    private Canvas minigameCanvas;
    private PlayerInputReader inputReader;
    private GameFlagStore flags;
    private bool isMinigameOpen;
    private bool solved;
    private int openedFrame = -1;

    // Keeps the screen-space canvas just beyond the near clip so room meshes do not cover it.
    private const float CanvasPlaneGap = 0.02f;

    public string Prompt
    {
        get
        {
            if (solved)
                return "Đã mở khóa";

            return prompt;
        }
    }

    public void SetUnlockFlag(string flag)
    {
        if (!string.IsNullOrEmpty(flag))
            unlockFlag = flag;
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

        if (tabExitHint != null && (minigameRoot == null || !tabExitHint.transform.IsChildOf(minigameRoot.transform)))
            tabExitHint.SetActive(false);
    }

    private void OnDestroy()
    {
        if (interactButton != null)
            interactButton.onClick.RemoveListener(OpenFromUi);

        PlayerInteractionLock.OnForceInterrupt -= CloseMinigame;
        UnsubscribeTabClose();

        if (lockPick != null)
            lockPick.Unlocked -= HandleUnlocked;
    }

    public bool CanInteract(InteractionContext context)
    {
        return !solved && !isMinigameOpen && minigameRoot != null;
    }

    public void Interact(InteractionContext context)
    {
        if (!CanInteract(context))
            return;

        if (requirement.HasAnyCondition && !requirement.IsSatisfied(context))
        {
            StoryFeedback.Notify(
                context,
                requirement.ResolveFailMessage("Chưa đủ điều kiện để cạy khóa."));
            return;
        }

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

        PrepareCanvas(player);
        SetTabHintVisible(true);
        minigameRoot.SetActive(true);

        PlayerInteractionLock.SetBusy(true);
        PlayerInteractionLock.OnForceInterrupt -= CloseMinigame;
        PlayerInteractionLock.OnForceInterrupt += CloseMinigame;
        SetCursor(showCursorWhenMinigameOpen);

        if (player != null)
        {
            BindPlayer(player);
            SubscribeTabClose();
        }

        if (lockPick != null)
            lockPick.BeginPlay();
    }

    public void CloseMinigame()
    {
        if (!isMinigameOpen)
            return;

        isMinigameOpen = false;
        PlayerInteractionLock.OnForceInterrupt -= CloseMinigame;

        if (lockPick != null)
            lockPick.EndPlay();

        if (minigameRoot != null)
            minigameRoot.SetActive(false);

        SetTabHintVisible(false);
        UnsubscribeTabClose();
        PlayerInteractionLock.SetBusy(false);
        SetCursor(false);
    }

    private void OpenFromUi()
    {
        PlayerMovementController player = FindFirstObjectByType<PlayerMovementController>();
        OpenMinigame(player != null ? player.gameObject : null);
    }

    public void MarkOpened()
    {
        solved = true;

        if (isMinigameOpen)
            CloseMinigame();
    }

    private void HandleUnlocked()
    {
        solved = true;
        CloseMinigame();

        if (string.IsNullOrEmpty(unlockFlag))
            return;

        if (TryNotifyChestOpened())
            return;

        if (flags == null)
            flags = FindFirstObjectByType<GameFlagStore>();

        flags?.Set(unlockFlag);
    }

    private bool TryNotifyChestOpened()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            return false;

        ChestNetworkSync sync = null;
        if (flags != null)
            sync = flags.GetComponent<ChestNetworkSync>();
        if (sync == null && inputReader != null)
            sync = inputReader.GetComponent<ChestNetworkSync>();

        if (sync == null || !sync.IsSpawned || !sync.IsOwner)
        {
            ChestNetworkSync[] players = FindObjectsByType<ChestNetworkSync>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].IsSpawned && players[i].IsOwner)
                {
                    sync = players[i];
                    break;
                }
            }
        }

        if (sync == null || !sync.IsSpawned)
            return false;

        sync.NotifyChestOpened(unlockFlag, transform.position);
        return true;
    }

    private void BindPlayer(GameObject player)
    {
        if (player == null)
            return;

        inputReader = player.GetComponent<PlayerInputReader>();
        flags = player.GetComponent<GameFlagStore>();
    }

    private void HandleTabClose()
    {
        if (!isMinigameOpen)
            return;

        if (Time.frameCount <= openedFrame)
            return;

        PlayerInteractionLock.ConsumeTab();
        CloseMinigame();
    }

    private void SetTabHintVisible(bool visible)
    {
        if (tabExitHint == null)
            return;

        if (visible)
            EnsureTabHintLabel();

        tabExitHint.SetActive(visible);
    }

    private void EnsureTabHintLabel()
    {
        const string hint = "Tab — thoát";

        TMP_Text tmp = tabExitHint.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            if (string.IsNullOrWhiteSpace(tmp.text))
                tmp.text = hint;
            return;
        }

        Text legacy = tabExitHint.GetComponentInChildren<Text>(true);
        if (legacy != null && string.IsNullOrWhiteSpace(legacy.text))
            legacy.text = hint;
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

    private void PrepareCanvas(GameObject player)
    {
        if (minigameCanvas == null)
            return;

        Camera playerCam = MinigameCanvas.Bind(minigameCanvas, player);
        if (playerCam == null)
            return;

        minigameCanvas.planeDistance = playerCam.nearClipPlane + CanvasPlaneGap;

        if (lockPick != null)
            lockPick.cam = playerCam;
    }

    private void SubscribeTabClose()
    {
        if (inputReader == null)
            return;

        inputReader.OnTabPressed -= HandleTabClose;
        inputReader.OnTabPressed += HandleTabClose;
    }

    private void UnsubscribeTabClose()
    {
        if (inputReader == null)
            return;

        inputReader.OnTabPressed -= HandleTabClose;
    }

    private static void SetCursor(bool visible)
    {
        Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = visible;
    }
}
