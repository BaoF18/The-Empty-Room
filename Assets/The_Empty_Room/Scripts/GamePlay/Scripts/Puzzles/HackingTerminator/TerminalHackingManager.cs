using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using System.Collections.Generic;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using TER.Flags;
using TER.Player.Core;

public class TerminalHackingManager : MonoBehaviour
{
    [Header("Grid Config")]
    public int rows = 4;
    public int cols = 4;
    public int virusCount = 3;

    [Header("UI & 3D References")]
    public Canvas terminalCanvas;
    public GridLayoutGroup gridLayout;
    public GameObject nodePrefab;
    public GameObject hackGridPanel;
    public TextMeshProUGUI statusText;
    public Transform cameraTarget;

    [Header("Floating Arrow")]
    public GameObject floatingIndicator;

    [Header("Screen Material Swapper")]
    public MeshRenderer monitorRenderer;
    public int screenMaterialIndex = 3;
    public Material blackMaterial;

    [Header("Terminal Screen Messages")]
    [TextArea(4, 10)]
    [SerializeField] private string instructionMessage =
        "<color=#00FF88><size=46>HƯỚNG DẪN KHÔI PHỤC NGUỒN ĐIỆN</size></color>\n\n" +
        "<color=white><size=34>1. Ghi nhớ vị trí các ô <color=#FF4444>ĐỎ (Lỗi mạch)</color> khi chúng nhấp nháy.\n" +
        "2. Giữ chuột trái từ ô <color=#00FF66>XANH LÁ (Bắt đầu)</color>, kéo qua\n" +
        "toàn bộ ô an toàn đến ô <color=#FFD700>VÀNG (Kết thúc)</color>.\n" +
        "3. Không chạm ô lỗi và không thả chuột giữa chừng.</size></color>\n\n" +
        "<color=#FFD700><size=36>[Click chuột trái] hoặc [Space] để bắt đầu</size></color>\n" +
        "<color=#AAAAAA><size=28>[Chuột phải] hoặc [T] để thoát</size></color>";

    [TextArea(3, 8)]
    [SerializeField] private string completionMessage =
        "<color=#00FF88><size=52>ĐIỆN ĐÃ ĐƯỢC SỬA XONG</size></color>\n\n" +
        "<color=white><size=36>Hệ thống điện đã được khôi phục ổn định.</size></color>\n\n" +
        "<color=#AAAAAA><size=34>[Chuột phải] hoặc [T] để rời khỏi</size></color>";

    [Header("Tutorial Video & Countdown")]
    [Tooltip("Tutorial MP4 played when opening the terminal before the round begins. Falls back to text instructions if empty.")]
    [SerializeField] private VideoClip tutorialVideoClip;
    [Tooltip("Optional RawImage override for displaying the tutorial video. Auto-created inside TerminalCanvas when unassigned.")]
    [SerializeField] private RawImage tutorialVideoDisplay;
    [Min(0f)]
    [SerializeField] private float preGameCountdownSeconds = 3f;
    [SerializeField] private bool allowSkipTutorial = true;
    [SerializeField] private bool playTutorialOnlyOnce = false;

    [Header("Terminal Audio (Managed By AudioManager)")]
    [Tooltip("AudioManager channel used for all minigame SFX and tutorial video audio. Defaults to SFX so the Settings SFX slider controls volume.")]
    [SerializeField] private AudioType audioChannel = AudioType.SFX;
    [Range(0f, 1f)]
    [SerializeField] private float sfxVolume = 1f;
    [Range(0f, 1f)]
    [SerializeField] private float tutorialVideoVolume = 0.85f;
    [SerializeField] private AudioClip redNodeFlashingClip;
    [SerializeField] private AudioClip nodeConnectingClip;
    [SerializeField] private AudioClip nodeWrongClip;
    [SerializeField] private AudioClip nodeCompleteClip;

    [Header("Audio Timing & Pitch")]
    [SerializeField] private float connectBasePitch = 1.0f;
    [SerializeField] private float connectPitchStep = 0.055f;
    [SerializeField] private float connectMaxPitch = 2.05f;
    [Tooltip("Delay after connecting the final node so the last NodeConnecting tone finishes before showing the completion screen.")]
    [Min(0f)]
    [SerializeField] private float completionScreenDelay = 0.4f;
    [Tooltip("Playback start offset (seconds) into NodeComplete to skip leading silence and align the chime with the completion screen.")]
    [Min(0f)]
    [SerializeField] private float completeClipStartOffset = 0.85f;

    [Header("Flags")]
    [Tooltip("Set once when the hack succeeds. Match the door's Required Flag After Close.")]
    [SerializeField] private string unlockFlag = "terminal_cleared";
    [Tooltip("Set when a hack attempt locks out. Leave empty to skip.")]
    [SerializeField] private string failFlag = "terminal_failed";

    private Material[] originalMaterials;

    private string skipMinigameCode = "skipmini";
    private string currentInput = "";

    private TerminalNode[,] nodes;
    private List<TerminalNode> currentPath = new List<TerminalNode>();
    private TerminalNode startNode;
    private TerminalNode endNode;

    private bool isGameActive = false;
    private bool isShowingInstructions = false;
    private bool isPlayingTutorial = false;
    private bool isCountingDown = false;
    private bool isCompletingWin = false;
    private bool hasPlayedTutorialOnce = false;
    private bool tutorialVideoFinished = false;
    private bool tutorialSkipRequested = false;
    private bool tutorialVideoErrored = false;
    private float tutorialStartTime = 0f;
    private int safeNodeCount;
    private bool isBoardGenerated = false;

    private Coroutine activeFlowCoroutine;

    // Tutorial video & AudioManager-managed audio runtime rig
    private const int ConnectVoicePoolSize = 4;
    private const float TutorialSkipInputGuardSeconds = 0.25f;
    private const float TutorialPrepareTimeoutSeconds = 3.0f;

    private VideoPlayer tutorialVideoPlayer;
    private RenderTexture tutorialRenderTexture;
    private GameObject runtimeTutorialOverlay;
    private RawImage activeTutorialDisplay;
    private AspectRatioFitter runtimeTutorialAspectFitter;
    private AudioSource tutorialVideoAudioSource;
    private AudioSource sfxAudioSource;
    private AudioSource completeAudioSource;
    private AudioSource[] connectAudioPool;
    private int nextConnectVoiceIndex = 0;

    private Camera mainCam;
    private Camera minigameCam;
    private bool isCameraMoving = false;

    // System Lockout & Permanent Hack State
    private bool isLockedOut = false;
    private float lockoutEndTime = 0f;
    private const float LOCKOUT_DURATION = 8f;

    private bool isHacked = false;
    private bool hasNotifiedCompletion = false;
    private GameFlagStore flags;

    /// <summary>
    /// Raised once immediately when the player wins the terminal hacking minigame.
    /// </summary>
    public event System.Action OnTerminalCompleted;

    /// <summary>
    /// True once the terminal hacking minigame has been won and completion has been notified.
    /// </summary>
    public bool IsTerminalCompleted => hasNotifiedCompletion;

    private CancellationTokenSource cancellationTokenSource;
    private Dictionary<Renderer, bool> originalRendererStates = new Dictionary<Renderer, bool>();


    private void Awake()
    {
        mainCam = Camera.main;
    }

    private void OnDestroy()
    {
        StopActiveFlowCoroutine();
        StopTutorialVideoAndHideOverlay();
        StopAllTerminalAudio();

        if (tutorialVideoPlayer != null)
        {
            tutorialVideoPlayer.loopPointReached -= HandleTutorialVideoLoopPointReached;
            tutorialVideoPlayer.errorReceived -= HandleTutorialVideoError;
        }

        ReleaseTutorialRenderTexture();

        if (cancellationTokenSource != null)
        {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
            cancellationTokenSource = null;
        }
    }

    private void OnDisable()
    {
        StopTutorialVideoAndHideOverlay();
        StopAllTerminalAudio();
        activeFlowCoroutine = null;
        isPlayingTutorial = false;
        isCountingDown = false;
        isCompletingWin = false;
        isShowingInstructions = false;
        isGameActive = false;
    }

    private void OnEnable()
    {
        if (!isBoardGenerated)
        {
            GenerateBoardUI();
            isBoardGenerated = true;
        }
    }

    private void Update()
    {
        if (isCameraMoving) return;

        HandleCheatCode();

        if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.T))
        {
            CloseTerminal();
            return;
        }

        if (isPlayingTutorial)
        {
            if (allowSkipTutorial &&
                !tutorialSkipRequested &&
                (Time.time - tutorialStartTime) >= TutorialSkipInputGuardSeconds &&
                HasAdvanceOrSkipInput())
            {
                tutorialSkipRequested = true;
            }
            return;
        }

        if (isCountingDown || isCompletingWin)
        {
            return;
        }

        if (isShowingInstructions)
        {
            // Wait for the player to finish reading instructions before generating the puzzle.
            if (HasAdvanceOrSkipInput())
            {
                isShowingInstructions = false;
                StartNewPuzzleProcess();
            }
            return;
        }

        if (isLockedOut)
        {
            float remaining = lockoutEndTime - Time.time;
            if (remaining <= 0)
            {
                isLockedOut = false;
                StartNewPuzzleProcess();
            }
            else
            {
                if (statusText != null && statusText.gameObject.activeInHierarchy)
                {
                    statusText.text = $"<color=red>SYSTEM LOCKOUT</color>\nSECURITY PROTOCOL ACTIVE\n\nRETRY IN: <color=yellow>{Mathf.CeilToInt(remaining)}s</color>\n\n<size=30>[Right Click] to exit</size>";
                }
            }
            return;
        }

        if (isGameActive)
        {
            HandleMouseInput();
        }
    }

    private void HandleMouseInput()
    {
        if (minigameCam == null) return;

        Ray ray = minigameCam.ScreenPointToRay(Input.mousePosition);
        TerminalNode hoveredNode = null;

        RaycastHit[] hits = Physics.RaycastAll(ray, 1000f, Physics.AllLayers, QueryTriggerInteraction.Collide);
        foreach (RaycastHit hit in hits)
        {
            TerminalNode node = hit.collider.GetComponent<TerminalNode>();
            if (node != null)
            {
                hoveredNode = node;
                break;
            }
        }

        if (Input.GetMouseButtonDown(0) && hoveredNode != null)
        {
            if (hoveredNode == startNode)
            {
                ResetPlayerPath();
                AddToPath(hoveredNode);
            }
        }
        else if (Input.GetMouseButton(0) && hoveredNode != null)
        {
            if (currentPath.Count > 0)
            {
                TerminalNode lastNode = currentPath[currentPath.Count - 1];

                if (!hoveredNode.isVisited)
                {
                    if (IsAdjacent(lastNode, hoveredNode))
                    {
                        if (hoveredNode.type == TerminalNode.NodeType.Virus)
                        {
                            TriggerFail("MALWARE DETECTED");
                            return;
                        }

                        AddToPath(hoveredNode);

                        if (hoveredNode == endNode)
                        {
                            if (currentPath.Count == safeNodeCount)
                            {
                                TriggerWin();
                            }
                            else
                            {
                                TriggerFail("INCOMPLETE DATA STREAM");
                            }
                        }
                    }
                }
            }
        }
        else if (Input.GetMouseButtonUp(0))
        {
            if (currentPath.Count > 0 && currentPath[currentPath.Count - 1] != endNode)
            {
                TriggerFail("CONNECTION SEVERED");
            }
        }
    }

    public void OpenTerminal(GameFlagStore flagStore = null)
    {
        if (flagStore != null)
            flags = flagStore;

        if (isCameraMoving) return;

        this.enabled = true;

        if (floatingIndicator != null) floatingIndicator.SetActive(false);

        gameObject.SetActive(true);
        EnsureTerminalAudioSources();
        HideTutorialOverlayImmediate();
        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null) statusText.gameObject.SetActive(false);
        SwapScreenToBlack();

        PlayerInteractionLock.SetBusy(true);
        PlayerInteractionLock.OnForceInterrupt -= ForceCloseImmediate;
        PlayerInteractionLock.OnForceInterrupt += ForceCloseImmediate;
        SetPlayerVisibility(false);

        GameObject camObj = new GameObject("MinigameCamera");
        minigameCam = camObj.AddComponent<Camera>();
        minigameCam.CopyFrom(mainCam);

        camObj.transform.position = mainCam.transform.position;
        camObj.transform.rotation = mainCam.transform.rotation;
        mainCam.enabled = false;

        if (terminalCanvas != null)
        {
            terminalCanvas.worldCamera = minigameCam;
        }

        StartCoroutine(MoveCamera(minigameCam.transform, cameraTarget.position, cameraTarget.rotation, () => {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (isLockedOut && Time.time < lockoutEndTime)
            {
                if (hackGridPanel != null) hackGridPanel.SetActive(false);
                if (statusText != null) statusText.gameObject.SetActive(true);
            }
            else if (!isHacked)
            {
                isLockedOut = false;
                BeginIntroOrFallbackInstructions();
            }
            else
            {
                ShowCompletionScreen();
            }
        }));
    }

    public void CloseTerminal()
    {
        if (isCameraMoving || !gameObject.activeInHierarchy) return;

        PlayerInteractionLock.OnForceInterrupt -= ForceCloseImmediate;

        if (cancellationTokenSource != null)
        {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
            cancellationTokenSource = null;
        }

        StopActiveFlowCoroutine();
        StopTutorialVideoAndHideOverlay();
        StopAllTerminalAudio();

        if (isHacked && !hasNotifiedCompletion)
        {
            NotifyTerminalCompleted();
        }

        isGameActive = false;
        isShowingInstructions = false;
        isPlayingTutorial = false;
        isCountingDown = false;
        isCompletingWin = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Vector3 returnPos = mainCam.transform.position;
        Quaternion returnRot = mainCam.transform.rotation;

        StartCoroutine(MoveCamera(minigameCam.transform, returnPos, returnRot, () => {
            mainCam.enabled = true;
            SetPlayerVisibility(true);
            PlayerInteractionLock.SetBusy(false);

            if (minigameCam != null) Destroy(minigameCam.gameObject);

            RestoreOriginalScreen();

            gameObject.SetActive(false);
            this.enabled = false;

            if (!isHacked && floatingIndicator != null)
            {
                floatingIndicator.SetActive(true);
            }
        }));
    }

    /// <summary>
    /// Immediately aborts the hacking terminal and restores main camera/player state when interrupted (e.g., enemy grab).
    /// </summary>
    public void ForceCloseImmediate()
    {
        PlayerInteractionLock.OnForceInterrupt -= ForceCloseImmediate;

        StopAllCoroutines();
        activeFlowCoroutine = null;
        StopTutorialVideoAndHideOverlay();
        StopAllTerminalAudio();

        if (isHacked && !hasNotifiedCompletion)
        {
            NotifyTerminalCompleted();
        }

        isCameraMoving = false;
        isGameActive = false;
        isShowingInstructions = false;
        isPlayingTutorial = false;
        isCountingDown = false;
        isCompletingWin = false;

        if (cancellationTokenSource != null)
        {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
            cancellationTokenSource = null;
        }

        if (mainCam != null) mainCam.enabled = true;
        if (minigameCam != null) Destroy(minigameCam.gameObject);

        SetPlayerVisibility(true);
        RestoreOriginalScreen();
        PlayerInteractionLock.SetBusy(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (!isHacked && floatingIndicator != null)
        {
            floatingIndicator.SetActive(true);
        }

        gameObject.SetActive(false);
        this.enabled = false;
    }

    private void SwapScreenToBlack()
    {
        if (monitorRenderer != null && blackMaterial != null)
        {
            if (originalMaterials == null)
            {
                originalMaterials = monitorRenderer.materials;
            }

            Material[] newMats = monitorRenderer.materials;
            if (screenMaterialIndex >= 0 && screenMaterialIndex < newMats.Length)
            {
                newMats[screenMaterialIndex] = blackMaterial;
                monitorRenderer.materials = newMats;
            }
        }
    }

    private void RestoreOriginalScreen()
    {
        if (monitorRenderer != null && originalMaterials != null)
        {
            monitorRenderer.materials = originalMaterials;
        }
    }

    private IEnumerator MoveCamera(Transform camTransform, Vector3 targetPos, Quaternion targetRot, System.Action onComplete)
    {
        isCameraMoving = true;
        float duration = 1.0f;
        float elapsed = 0f;
        Vector3 startPos = camTransform.position;
        Quaternion startRot = camTransform.rotation;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            if (camTransform != null)
            {
                camTransform.position = Vector3.Lerp(startPos, targetPos, t);
                camTransform.rotation = Quaternion.Slerp(startRot, targetRot, t);
            }
            yield return null;
        }

        if (camTransform != null)
        {
            camTransform.position = targetPos;
            camTransform.rotation = targetRot;
        }

        isCameraMoving = false;
        onComplete?.Invoke();
    }

    /// <summary>
    /// Safely toggles the player's visibility during the terminal minigame.
    /// Uses a caching mechanism to respect the network-synced visibility states 
    /// managed by the PlayerVisibilityController (e.g., keeping the local head mesh hidden).
    /// </summary>
    private void SetPlayerVisibility(bool isVisible)
    {
        if (mainCam != null && mainCam.transform.root != null)
        {
            Renderer[] playerRenderers = mainCam.transform.root.GetComponentsInChildren<Renderer>();

            if (!isVisible)
            {
                // PHASE 1: ENTERING MINIGAME
                // Cache the exact visibility state driven by PlayerVisibilityController, then turn everything off.
                originalRendererStates.Clear();
                foreach (var r in playerRenderers)
                {
                    originalRendererStates[r] = r.enabled;
                    r.enabled = false;
                }
            }
            else
            {
                // PHASE 2: EXITING MINIGAME
                // Safely restore each renderer to its explicitly cached state.
                foreach (var r in playerRenderers)
                {
                    if (originalRendererStates.TryGetValue(r, out bool wasEnabled))
                    {
                        r.enabled = wasEnabled;
                    }
                }
            }
        }
    }

    private void GenerateBoardUI()
    {
        RectTransform boardRect = hackGridPanel.GetComponent<RectTransform>();
        float finalSize = 100f;

        if (boardRect != null)
        {
            float w = boardRect.rect.width / cols;
            float h = boardRect.rect.height / rows;
            finalSize = Mathf.Min(w, h) * 0.9f;
            gridLayout.cellSize = new Vector2(finalSize, finalSize);
        }

        nodes = new TerminalNode[rows, cols];
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = cols;

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                GameObject obj = Instantiate(nodePrefab, gridLayout.transform);
                TerminalNode node = obj.GetComponent<TerminalNode>();
                node.Initialize(r, c);
                nodes[r, c] = node;

                BoxCollider box = obj.GetComponent<BoxCollider>();
                if (box == null) box = obj.AddComponent<BoxCollider>();
                box.size = new Vector3(finalSize, finalSize, 10f);
                box.center = new Vector3(0, 0, 5f);
                box.isTrigger = true;
            }
        }
    }

    private void StartNewPuzzleProcess()
    {
        cancellationTokenSource = new CancellationTokenSource();
        GenerateSolvablePuzzleAsync(cancellationTokenSource.Token);
    }

    private async void GenerateSolvablePuzzleAsync(CancellationToken token)
    {
        isGameActive = false;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null)
        {
            statusText.text = "ESTABLISHING CONNECTION...\n<color=yellow>GENERATING DATA PATH</color>\nPLEASE WAIT.";
            statusText.gameObject.SetActive(true);
        }

        safeNodeCount = (rows * cols) - virusCount;

        BoardData generatedData = await Task.Run(() => CalculateBoardDataOnBackgroundThread(rows, cols, virusCount, token));

        if (token.IsCancellationRequested || isHacked) return;

        ApplyBoardDataToUI(generatedData);

        StartManagedFlowCoroutine(MemorizePhaseRoutine());
    }

    private IEnumerator MemorizePhaseRoutine()
    {
        isGameActive = false;

        HideTutorialOverlayImmediate();
        if (statusText != null) statusText.gameObject.SetActive(false);
        if (hackGridPanel != null) hackGridPanel.SetActive(true);

        float flashInterval = 0.25f;
        for (int i = 0; i < 8; i++)
        {
            bool isRed = (i % 2 == 0);
            if (isRed)
            {
                PlayRedNodeFlashingSound();
            }

            foreach (var node in nodes)
            {
                if (node.type == TerminalNode.NodeType.Virus)
                {
                    node.nodeImage.color = isRed ? Color.red : Color.white;
                }
            }
            yield return new WaitForSeconds(flashInterval);
        }

        foreach (var node in nodes)
        {
            node.SetHidden(true);
        }

        isGameActive = true;
        activeFlowCoroutine = null;
    }

    private struct BoardData
    {
        public int[,] grid;
        public int startR, startC;
        public int endR, endC;
    }

    private BoardData CalculateBoardDataOnBackgroundThread(int rCount, int cCount, int vCount, CancellationToken token)
    {
        System.Random rnd = new System.Random();
        BoardData data = new BoardData();
        data.grid = new int[rCount, cCount];

        bool foundSolution = false;
        int safeCount = (rCount * cCount) - vCount;

        while (!foundSolution)
        {
            if (token.IsCancellationRequested) return data;

            for (int r = 0; r < rCount; r++)
                for (int c = 0; c < cCount; c++)
                    data.grid[r, c] = 0;

            int placed = 0;
            int attempts = 0;
            if (vCount < (rCount * cCount) - 2)
            {
                while (placed < vCount && attempts < 100)
                {
                    attempts++;
                    int r, c;
                    if (rCount >= 4 && cCount >= 4 && rnd.NextDouble() > 0.3)
                    {
                        r = rnd.Next(1, rCount - 1);
                        c = rnd.Next(1, cCount - 1);
                    }
                    else
                    {
                        r = rnd.Next(0, rCount);
                        c = rnd.Next(0, cCount);
                    }

                    if (data.grid[r, c] == 0)
                    {
                        data.grid[r, c] = 1;
                        placed++;
                    }
                }
            }

            int minDistance = Mathf.FloorToInt((rCount + cCount) / 2.5f);

            do { data.startR = rnd.Next(0, rCount); data.startC = rnd.Next(0, cCount); }
            while (data.grid[data.startR, data.startC] != 0);
            data.grid[data.startR, data.startC] = 2;

            attempts = 0;
            do
            {
                data.endR = rnd.Next(0, rCount);
                data.endC = rnd.Next(0, cCount);
                attempts++;

                int dist = Mathf.Abs(data.startR - data.endR) + Mathf.Abs(data.startC - data.endC);
                if (data.grid[data.endR, data.endC] == 0 && dist >= minDistance) break;

            } while (attempts < 50);
            data.grid[data.endR, data.endC] = 3;

            bool[,] visited = new bool[rCount, cCount];
            int checkCounter = 0;

            bool CheckPath(int r, int c, int remaining)
            {
                checkCounter++;
                if (checkCounter > 1000)
                {
                    checkCounter = 0;
                    if (token.IsCancellationRequested) return false;
                }

                if (r < 0 || r >= rCount || c < 0 || c >= cCount || visited[r, c] || data.grid[r, c] == 1)
                    return false;

                visited[r, c] = true;
                remaining--;

                if (r == data.endR && c == data.endC)
                {
                    if (remaining == 0) return true;
                    visited[r, c] = false;
                    return false;
                }

                if (CheckPath(r - 1, c, remaining)) return true;
                if (CheckPath(r + 1, c, remaining)) return true;
                if (CheckPath(r, c - 1, remaining)) return true;
                if (CheckPath(r, c + 1, remaining)) return true;

                visited[r, c] = false;
                return false;
            }

            if (CheckPath(data.startR, data.startC, safeCount))
            {
                foundSolution = true;
            }
        }

        return data;
    }

    private void ApplyBoardDataToUI(BoardData data)
    {
        currentPath.Clear();

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                nodes[r, c].ResetNode();

                if (data.grid[r, c] == 1)
                    nodes[r, c].SetType(TerminalNode.NodeType.Virus);
                else
                    nodes[r, c].SetType(TerminalNode.NodeType.Safe);
            }
        }

        startNode = nodes[data.startR, data.startC];
        startNode.SetType(TerminalNode.NodeType.Start);

        endNode = nodes[data.endR, data.endC];
        endNode.SetType(TerminalNode.NodeType.End);
    }

    private bool IsAdjacent(TerminalNode a, TerminalNode b)
    {
        return Mathf.Abs(a.row - b.row) + Mathf.Abs(a.col - b.col) == 1;
    }

    private void AddToPath(TerminalNode node)
    {
        int stepIndex = currentPath.Count;
        currentPath.Add(node);
        node.MarkVisited();
        PlayNodeConnectingSound(stepIndex);
    }

    private void ResetPlayerPath()
    {
        foreach (var node in currentPath) node.ResetNode();
        currentPath.Clear();
    }

    private void TriggerFail(string reason)
    {
        if (!isHacked)
            RaiseFlag(failFlag);

        PlayNodeWrongSound();

        isGameActive = false;
        isLockedOut = true;
        lockoutEndTime = Time.time + LOCKOUT_DURATION;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null)
        {
            statusText.text = $"<color=red>SYSTEM LOCKOUT</color>\n{reason}\n\nRETRY IN: <color=yellow>20s</color>\n\n<size=30>[Right Click] to exit</size>";
            statusText.gameObject.SetActive(true);
        }
    }

    private void TriggerWin(bool delayForFinalConnectSound = true)
    {
        if (isHacked)
            return;

        RaiseFlag(unlockFlag);

        if (cancellationTokenSource != null)
        {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
            cancellationTokenSource = null;
        }

        StopActiveFlowCoroutine();
        StopTutorialVideoAndHideOverlay();

        isGameActive = false;
        isShowingInstructions = false;
        isPlayingTutorial = false;
        isCountingDown = false;
        isHacked = true;

        if (floatingIndicator != null)
        {
            floatingIndicator.SetActive(false);
        }

        StartManagedFlowCoroutine(CompleteWinSequenceRoutine(delayForFinalConnectSound));
    }

    private IEnumerator CompleteWinSequenceRoutine(bool delayForFinalConnectSound)
    {
        isCompletingWin = true;

        if (delayForFinalConnectSound && completionScreenDelay > 0f)
        {
            yield return new WaitForSeconds(completionScreenDelay);
        }

        isCompletingWin = false;
        activeFlowCoroutine = null;

        ShowCompletionScreen();
        PlayNodeCompleteSound();
        NotifyTerminalCompleted();
    }

    private void BeginIntroOrFallbackInstructions()
    {
        if (tutorialVideoClip == null)
        {
            ShowInstructionScreen();
            return;
        }

        bool shouldPlayVideo = !playTutorialOnlyOnce || !hasPlayedTutorialOnce;
        StartManagedFlowCoroutine(TutorialAndCountdownRoutine(shouldPlayVideo));
    }

    private IEnumerator TutorialAndCountdownRoutine(bool playVideo)
    {
        isGameActive = false;
        isShowingInstructions = false;

        if (playVideo && tutorialVideoClip != null)
        {
            yield return PlayTutorialVideoRoutine();
            hasPlayedTutorialOnce = true;
        }

        yield return RunPreGameCountdownRoutine();

        activeFlowCoroutine = null;
        StartNewPuzzleProcess();
    }

    private IEnumerator PlayTutorialVideoRoutine()
    {
        EnsureTerminalAudioSources();
        EnsureTutorialVideoRig();

        if (tutorialVideoPlayer == null || activeTutorialDisplay == null)
            yield break;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null) statusText.gameObject.SetActive(false);

        isPlayingTutorial = true;
        tutorialVideoFinished = false;
        tutorialSkipRequested = false;
        tutorialVideoErrored = false;
        tutorialStartTime = Time.time;

        ClearTutorialRenderTextureToBlack();
        ShowTutorialOverlay();
        activeTutorialDisplay.color = Color.black;

        tutorialVideoPlayer.Stop();
        tutorialVideoPlayer.clip = tutorialVideoClip;
        tutorialVideoPlayer.targetTexture = tutorialRenderTexture;
        tutorialVideoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        tutorialVideoPlayer.controlledAudioTrackCount = 1;
        tutorialVideoPlayer.EnableAudioTrack(0, true);
        tutorialVideoPlayer.SetTargetAudioSource(0, tutorialVideoAudioSource);

        AudioManager.SetManagedSourceVolume(tutorialVideoAudioSource, tutorialVideoVolume, audioChannel);

        tutorialVideoPlayer.Prepare();

        float prepareElapsed = 0f;
        while (!tutorialVideoPlayer.isPrepared &&
               !tutorialVideoErrored &&
               !tutorialSkipRequested &&
               prepareElapsed < TutorialPrepareTimeoutSeconds)
        {
            prepareElapsed += Time.deltaTime;
            yield return null;
        }

        if (!tutorialVideoPlayer.isPrepared || tutorialVideoErrored || tutorialSkipRequested)
        {
            StopTutorialVideoAndHideOverlay();
            isPlayingTutorial = false;
            yield break;
        }

        tutorialVideoPlayer.Play();

        // Wait until the first decoded video frame arrives before unhiding the display texture.
        float firstFrameElapsed = 0f;
        while (tutorialVideoPlayer.frame < 0 &&
               !tutorialVideoFinished &&
               !tutorialSkipRequested &&
               !tutorialVideoErrored &&
               firstFrameElapsed < 1.0f)
        {
            firstFrameElapsed += Time.deltaTime;
            yield return null;
        }

        activeTutorialDisplay.color = Color.white;

        float expectedDuration = tutorialVideoClip.length > 0.1d
            ? (float)tutorialVideoClip.length
            : 12f;
        float maxPlaybackSeconds = expectedDuration + 0.75f;
        float playbackElapsed = 0f;
        bool hasEnteredPlayingState = false;

        while (!tutorialVideoFinished &&
               !tutorialSkipRequested &&
               !tutorialVideoErrored &&
               playbackElapsed < maxPlaybackSeconds)
        {
            if (tutorialVideoPlayer.isPlaying)
            {
                hasEnteredPlayingState = true;
            }
            else if (hasEnteredPlayingState && playbackElapsed > 0.25f)
            {
                break;
            }

            playbackElapsed += Time.deltaTime;
            yield return null;
        }

        StopTutorialVideoAndHideOverlay();
        isPlayingTutorial = false;
    }

    private IEnumerator RunPreGameCountdownRoutine()
    {
        int totalSeconds = Mathf.CeilToInt(preGameCountdownSeconds);
        if (totalSeconds <= 0)
            yield break;

        isCountingDown = true;
        HideTutorialOverlayImmediate();
        if (hackGridPanel != null) hackGridPanel.SetActive(false);

        if (statusText != null)
        {
            statusText.gameObject.SetActive(true);
        }

        for (int remaining = totalSeconds; remaining > 0; remaining--)
        {
            if (statusText != null)
            {
                statusText.text =
                    "<color=#00FF88><size=42>CHUẨN BỊ BẮT ĐẦU</size></color>\n\n" +
                    $"<color=#FFD700><size=110><b>{remaining}</b></size></color>\n\n" +
                    "<color=#AAAAAA><size=28>[Chuột phải] hoặc [T] để thoát</size></color>";
            }

            yield return new WaitForSeconds(1f);
        }

        isCountingDown = false;
    }

    private void EnsureTutorialVideoRig()
    {
        if (tutorialVideoPlayer == null)
        {
            tutorialVideoPlayer = GetComponent<VideoPlayer>();
            if (tutorialVideoPlayer == null)
            {
                tutorialVideoPlayer = gameObject.AddComponent<VideoPlayer>();
            }

            tutorialVideoPlayer.playOnAwake = false;
            tutorialVideoPlayer.isLooping = false;
            tutorialVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
            tutorialVideoPlayer.aspectRatio = VideoAspectRatio.Stretch;
            tutorialVideoPlayer.skipOnDrop = true;
            tutorialVideoPlayer.loopPointReached -= HandleTutorialVideoLoopPointReached;
            tutorialVideoPlayer.loopPointReached += HandleTutorialVideoLoopPointReached;
            tutorialVideoPlayer.errorReceived -= HandleTutorialVideoError;
            tutorialVideoPlayer.errorReceived += HandleTutorialVideoError;
        }

        int texWidth = tutorialVideoClip != null && tutorialVideoClip.width > 0
            ? Mathf.Min((int)tutorialVideoClip.width, 1920)
            : 1280;
        int texHeight = tutorialVideoClip != null && tutorialVideoClip.height > 0
            ? Mathf.Min((int)tutorialVideoClip.height, 1080)
            : 720;

        if (tutorialRenderTexture == null ||
            tutorialRenderTexture.width != texWidth ||
            tutorialRenderTexture.height != texHeight)
        {
            ReleaseTutorialRenderTexture();
            tutorialRenderTexture = new RenderTexture(
                texWidth,
                texHeight,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);
            tutorialRenderTexture.name = "TerminalTutorialRT";
            tutorialRenderTexture.useMipMap = false;
            tutorialRenderTexture.autoGenerateMips = false;
            tutorialRenderTexture.Create();
        }

        if (tutorialVideoDisplay != null)
        {
            activeTutorialDisplay = tutorialVideoDisplay;
            activeTutorialDisplay.texture = tutorialRenderTexture;
            activeTutorialDisplay.raycastTarget = false;
            return;
        }

        if (runtimeTutorialOverlay == null && terminalCanvas != null)
        {
            BuildRuntimeTutorialOverlay((float)texWidth / Mathf.Max(1, texHeight));
        }

        if (runtimeTutorialAspectFitter != null)
        {
            runtimeTutorialAspectFitter.aspectRatio = (float)texWidth / Mathf.Max(1, texHeight);
        }

        if (activeTutorialDisplay != null)
        {
            activeTutorialDisplay.texture = tutorialRenderTexture;
        }
    }

    private void BuildRuntimeTutorialOverlay(float videoAspectRatio)
    {
        runtimeTutorialOverlay = new GameObject("TutorialVideoOverlay", typeof(RectTransform));
        RectTransform overlayRect = runtimeTutorialOverlay.GetComponent<RectTransform>();
        overlayRect.SetParent(terminalCanvas.transform, false);
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;
        overlayRect.pivot = new Vector2(0.5f, 0.5f);
        overlayRect.localScale = Vector3.one;

        // Match statusText orientation so the monitor-mounted World Space canvas never renders the video mirrored.
        if (statusText != null)
        {
            overlayRect.localPosition = statusText.rectTransform.localPosition;
            overlayRect.localRotation = statusText.rectTransform.localRotation;
        }
        else
        {
            overlayRect.localPosition = new Vector3(0f, 0f, -3f);
            overlayRect.localRotation = Quaternion.Euler(0f, -180f, 0f);
        }

        GameObject videoFrameObj = new GameObject("VideoFrame", typeof(RectTransform));
        RectTransform frameRect = videoFrameObj.GetComponent<RectTransform>();
        frameRect.SetParent(overlayRect, false);
        frameRect.anchorMin = new Vector2(0.02f, 0.11f);
        frameRect.anchorMax = new Vector2(0.98f, 0.98f);
        frameRect.offsetMin = Vector2.zero;
        frameRect.offsetMax = Vector2.zero;
        frameRect.pivot = new Vector2(0.5f, 0.5f);

        GameObject rawImageObj = new GameObject("TutorialVideoDisplay", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
        RectTransform rawRect = rawImageObj.GetComponent<RectTransform>();
        rawRect.SetParent(frameRect, false);
        rawRect.anchorMin = Vector2.zero;
        rawRect.anchorMax = Vector2.one;
        rawRect.offsetMin = Vector2.zero;
        rawRect.offsetMax = Vector2.zero;
        rawRect.pivot = new Vector2(0.5f, 0.5f);

        activeTutorialDisplay = rawImageObj.GetComponent<RawImage>();
        activeTutorialDisplay.raycastTarget = false;
        activeTutorialDisplay.color = Color.black;

        runtimeTutorialAspectFitter = rawImageObj.GetComponent<AspectRatioFitter>();
        runtimeTutorialAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        runtimeTutorialAspectFitter.aspectRatio = videoAspectRatio;

        GameObject hintObj = new GameObject("TutorialSkipHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform hintRect = hintObj.GetComponent<RectTransform>();
        hintRect.SetParent(overlayRect, false);
        hintRect.anchorMin = new Vector2(0.02f, 0.01f);
        hintRect.anchorMax = new Vector2(0.98f, 0.10f);
        hintRect.offsetMin = Vector2.zero;
        hintRect.offsetMax = Vector2.zero;
        hintRect.pivot = new Vector2(0.5f, 0.5f);

        TextMeshProUGUI hintText = hintObj.GetComponent<TextMeshProUGUI>();
        if (statusText != null && statusText.font != null)
        {
            hintText.font = statusText.font;
        }

        hintText.fontSize = 24f;
        hintText.alignment = TextAlignmentOptions.Center;
        hintText.color = new Color(0.82f, 0.82f, 0.82f, 0.92f);
        hintText.raycastTarget = false;
        hintText.text = allowSkipTutorial
            ? "[Click chuột trái / Space] Bỏ qua hướng dẫn   •   [Chuột phải / T] Thoát"
            : "[Chuột phải / T] Thoát";

        runtimeTutorialOverlay.SetActive(false);
    }

    private void ShowTutorialOverlay()
    {
        if (runtimeTutorialOverlay != null)
        {
            runtimeTutorialOverlay.SetActive(true);
        }
        else if (tutorialVideoDisplay != null)
        {
            tutorialVideoDisplay.gameObject.SetActive(true);
        }
    }

    private void HideTutorialOverlayImmediate()
    {
        if (runtimeTutorialOverlay != null)
        {
            runtimeTutorialOverlay.SetActive(false);
        }

        if (tutorialVideoDisplay != null)
        {
            tutorialVideoDisplay.gameObject.SetActive(false);
        }
    }

    private void StopTutorialVideoAndHideOverlay()
    {
        if (tutorialVideoPlayer != null)
        {
            tutorialVideoPlayer.Stop();
        }

        if (tutorialVideoAudioSource != null && tutorialVideoAudioSource.isPlaying)
        {
            tutorialVideoAudioSource.Stop();
        }

        HideTutorialOverlayImmediate();
    }

    private void ClearTutorialRenderTextureToBlack()
    {
        if (tutorialRenderTexture == null)
            return;

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = tutorialRenderTexture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = previous;
    }

    private void ReleaseTutorialRenderTexture()
    {
        if (tutorialRenderTexture == null)
            return;

        if (tutorialVideoPlayer != null && tutorialVideoPlayer.targetTexture == tutorialRenderTexture)
        {
            tutorialVideoPlayer.targetTexture = null;
        }

        if (activeTutorialDisplay != null && activeTutorialDisplay.texture == tutorialRenderTexture)
        {
            activeTutorialDisplay.texture = null;
        }

        tutorialRenderTexture.Release();
        Destroy(tutorialRenderTexture);
        tutorialRenderTexture = null;
    }

    private void HandleTutorialVideoLoopPointReached(VideoPlayer source)
    {
        tutorialVideoFinished = true;
    }

    private void HandleTutorialVideoError(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[TerminalHackingManager] Tutorial video error: {message}");
        tutorialVideoErrored = true;
    }

    private void EnsureTerminalAudioSources()
    {
        AudioManager.EnsureInstance();

        if (tutorialVideoAudioSource == null)
        {
            tutorialVideoAudioSource = CreateManagedAudioSource("TerminalTutorialAudio", tutorialVideoVolume);
        }

        if (sfxAudioSource == null)
        {
            sfxAudioSource = CreateManagedAudioSource("TerminalSfxAudio", sfxVolume);
        }

        if (completeAudioSource == null)
        {
            completeAudioSource = CreateManagedAudioSource("TerminalCompleteAudio", sfxVolume);
        }

        if (connectAudioPool == null || connectAudioPool.Length != ConnectVoicePoolSize)
        {
            connectAudioPool = new AudioSource[ConnectVoicePoolSize];
            for (int i = 0; i < ConnectVoicePoolSize; i++)
            {
                connectAudioPool[i] = CreateManagedAudioSource($"TerminalConnectVoice_{i}", sfxVolume);
            }
        }

        PreloadAudioClip(redNodeFlashingClip);
        PreloadAudioClip(nodeConnectingClip);
        PreloadAudioClip(nodeWrongClip);
        PreloadAudioClip(nodeCompleteClip);
    }

    private AudioSource CreateManagedAudioSource(string childName, float baseVolume)
    {
        GameObject sourceObj = new GameObject(childName);
        sourceObj.transform.SetParent(transform, false);

        AudioSource source = sourceObj.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;

        AudioManager.RegisterManagedSource(source, audioChannel, baseVolume);
        return source;
    }

    private static void PreloadAudioClip(AudioClip clip)
    {
        if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
        }
    }

    private void PlayRedNodeFlashingSound()
    {
        if (redNodeFlashingClip == null)
            return;

        EnsureTerminalAudioSources();
        sfxAudioSource.Stop();
        sfxAudioSource.clip = redNodeFlashingClip;
        sfxAudioSource.pitch = 1f;
        sfxAudioSource.time = 0f;
        AudioManager.SetManagedSourceVolume(sfxAudioSource, sfxVolume, audioChannel);
        sfxAudioSource.Play();
    }

    private void PlayNodeConnectingSound(int stepIndex)
    {
        if (nodeConnectingClip == null)
            return;

        EnsureTerminalAudioSources();

        // Round-robin across managed voices so rapid drags overlap cleanly at distinct ascending pitches.
        AudioSource voice = connectAudioPool[nextConnectVoiceIndex];
        nextConnectVoiceIndex = (nextConnectVoiceIndex + 1) % connectAudioPool.Length;

        float pitch = Mathf.Clamp(connectBasePitch + (stepIndex * connectPitchStep), 0.5f, connectMaxPitch);
        voice.Stop();
        voice.clip = nodeConnectingClip;
        voice.pitch = pitch;
        voice.time = 0f;
        AudioManager.SetManagedSourceVolume(voice, sfxVolume, audioChannel);
        voice.Play();
    }

    private void PlayNodeWrongSound()
    {
        if (nodeWrongClip == null)
            return;

        EnsureTerminalAudioSources();
        sfxAudioSource.Stop();
        sfxAudioSource.clip = nodeWrongClip;
        sfxAudioSource.pitch = 1f;
        sfxAudioSource.time = 0f;
        AudioManager.SetManagedSourceVolume(sfxAudioSource, sfxVolume, audioChannel);
        sfxAudioSource.Play();
    }

    private void PlayNodeCompleteSound()
    {
        if (nodeCompleteClip == null)
            return;

        EnsureTerminalAudioSources();
        PreloadAudioClip(nodeCompleteClip);

        completeAudioSource.Stop();
        completeAudioSource.clip = nodeCompleteClip;
        completeAudioSource.pitch = 1f;
        AudioManager.SetManagedSourceVolume(completeAudioSource, sfxVolume, audioChannel);

        float clampedOffset = Mathf.Clamp(
            completeClipStartOffset,
            0f,
            Mathf.Max(0f, nodeCompleteClip.length - 0.1f));
        completeAudioSource.time = clampedOffset;
        completeAudioSource.Play();
    }

    private void StopAllTerminalAudio()
    {
        if (tutorialVideoAudioSource != null) tutorialVideoAudioSource.Stop();
        if (sfxAudioSource != null) sfxAudioSource.Stop();
        if (completeAudioSource != null) completeAudioSource.Stop();

        if (connectAudioPool != null)
        {
            for (int i = 0; i < connectAudioPool.Length; i++)
            {
                if (connectAudioPool[i] != null)
                    connectAudioPool[i].Stop();
            }
        }
    }

    private void StartManagedFlowCoroutine(IEnumerator routine)
    {
        StopActiveFlowCoroutine();
        activeFlowCoroutine = StartCoroutine(routine);
    }

    private void StopActiveFlowCoroutine()
    {
        if (activeFlowCoroutine != null)
        {
            StopCoroutine(activeFlowCoroutine);
            activeFlowCoroutine = null;
        }
    }

    private static bool HasAdvanceOrSkipInput()
    {
        return Input.GetMouseButtonDown(0) ||
               Input.GetKeyDown(KeyCode.Space) ||
               Input.GetKeyDown(KeyCode.Return) ||
               Input.GetKeyDown(KeyCode.KeypadEnter);
    }

    private void ShowInstructionScreen()
    {
        isGameActive = false;
        isShowingInstructions = true;

        HideTutorialOverlayImmediate();
        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null)
        {
            statusText.text = instructionMessage;
            statusText.gameObject.SetActive(true);
        }
    }

    private void ShowCompletionScreen()
    {
        HideTutorialOverlayImmediate();
        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null)
        {
            statusText.text = completionMessage;
            statusText.gameObject.SetActive(true);
        }
    }

    private void NotifyTerminalCompleted()
    {
        if (hasNotifiedCompletion)
            return;

        hasNotifiedCompletion = true;
        OnTerminalCompleted?.Invoke();
    }

    private void RaiseFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        if (flags == null)
            flags = GameFlagStore.FindActiveStore();

        flags?.Set(flag);
    }

    private void HandleCheatCode()
    {
        if (Input.GetKey(KeyCode.LeftControl) && Input.GetKey(KeyCode.LeftShift) && Input.GetKeyDown(KeyCode.F10))
        {
            TriggerWin(delayForFinalConnectSound: false);
        }

        foreach (char c in Input.inputString)
        {
            if (c == '\b' || c == '\n' || c == '\r') continue;
            currentInput += c;
            if (currentInput.Length > skipMinigameCode.Length)
                currentInput = currentInput.Substring(currentInput.Length - skipMinigameCode.Length);

            if (currentInput == skipMinigameCode)
            {
                TriggerWin(delayForFinalConnectSound: false);
                currentInput = "";
            }
        }
    }
}