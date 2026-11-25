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

    [Header("Video Reward Setup")]
    public VideoPlayer rewardVideo;
    [Tooltip("HDR emission brightness for the monitor screen while playing the reward video so it remains clearly visible during blackouts.")]
    [Min(0f)]
    [SerializeField] private float videoEmissionIntensity = 3f;

    [Header("Flags")]
    [Tooltip("Set once when the hack succeeds. Match the door's Required Flag After Close.")]
    [SerializeField] private string unlockFlag = "terminal_cleared";
    [Tooltip("Set when a hack attempt locks out. Leave empty to skip.")]
    [SerializeField] private string failFlag = "terminal_failed";

    private Material[] originalMaterials;
    private RenderTexture videoRenderTexture;
    private Material videoMaterial;

    private string skipMinigameCode = "skipmini";
    private string currentInput = "";

    private TerminalNode[,] nodes;
    private List<TerminalNode> currentPath = new List<TerminalNode>();
    private TerminalNode startNode;
    private TerminalNode endNode;

    private bool isGameActive = false;
    private int safeNodeCount;
    private bool isBoardGenerated = false;

    private Camera mainCam;
    private Camera minigameCam;
    private bool isCameraMoving = false;

    // System Lockout & Permanent Hack State
    private bool isLockedOut = false;
    private float lockoutEndTime = 0f;
    private const float LOCKOUT_DURATION = 8f;

    private bool isHacked = false;
    private bool hasCompletedVideo = false;
    private GameFlagStore flags;

    /// <summary>
    /// Raised once when the terminal hack is fully completed (after the reward video finishes and the completion screen is shown).
    /// </summary>
    public event System.Action OnTerminalCompleted;

    /// <summary>
    /// True once the reward video has finished playing and the completion screen has been shown.
    /// </summary>
    public bool IsTerminalCompleted => hasCompletedVideo;

    private CancellationTokenSource cancellationTokenSource;
    private Dictionary<Renderer, bool> originalRendererStates = new Dictionary<Renderer, bool>();


    private void Awake()
    {
        mainCam = Camera.main;

        if (rewardVideo != null)
        {
            // FORCE SETTINGS: Override Inspector settings to prevent accidental bugs
            rewardVideo.playOnAwake = false;
            rewardVideo.isLooping = false;

            // DYNAMIC RENDER TEXTURE: Bulletproof method for multi-material screens
            videoRenderTexture = new RenderTexture(1280, 720, 0);
            rewardVideo.renderMode = VideoRenderMode.RenderTexture;
            rewardVideo.targetTexture = videoRenderTexture;

            rewardVideo.loopPointReached += OnVideoPlaybackComplete;
        }
    }

    private void OnDestroy()
    {
        if (rewardVideo != null)
        {
            rewardVideo.loopPointReached -= OnVideoPlaybackComplete;
        }
        if (videoRenderTexture != null)
        {
            videoRenderTexture.Release();
        }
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

        // FORCE STOP: Ensure the video doesn't accidentally play from Unity's activation cycle
        if (rewardVideo != null) rewardVideo.Stop();

        gameObject.SetActive(true);
        SwapScreenToBlack();

        PlayerInteractionLock.SetBusy(true);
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
                StartNewPuzzleProcess();
            }
            else if (isHacked && rewardVideo != null && !rewardVideo.isPlaying)
            {
                // Re-apply video material and play if interacting with a hacked terminal
                ApplyVideoMaterialToScreen();
                rewardVideo.Play();
            }
        }));
    }

    public void CloseTerminal()
    {
        if (isCameraMoving || !gameObject.activeInHierarchy) return;

        if (cancellationTokenSource != null)
        {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
            cancellationTokenSource = null;
        }

        isGameActive = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (rewardVideo != null && rewardVideo.isPlaying)
        {
            rewardVideo.Stop();
        }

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

        if (token.IsCancellationRequested) return;

        ApplyBoardDataToUI(generatedData);

        StartCoroutine(MemorizePhaseRoutine());
    }

    private IEnumerator MemorizePhaseRoutine()
    {
        isGameActive = false;

        if (statusText != null) statusText.gameObject.SetActive(false);
        if (hackGridPanel != null) hackGridPanel.SetActive(true);

        float flashInterval = 0.25f;
        for (int i = 0; i < 8; i++)
        {
            bool isRed = (i % 2 == 0);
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
        currentPath.Add(node);
        node.MarkVisited();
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

    private void TriggerWin()
    {
        if (!isHacked)
            RaiseFlag(unlockFlag);

        isGameActive = false;
        isHacked = true;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (statusText != null) statusText.gameObject.SetActive(false);

        if (floatingIndicator != null)
        {
            floatingIndicator.SetActive(false);
        }

        if (rewardVideo != null)
        {
            ApplyVideoMaterialToScreen();
            rewardVideo.Play();
            Debug.Log("<color=green>HACK SUCCESSFUL: Playing reward video dynamically.</color>");
        }
        else
        {
            NotifyTerminalCompleted();
        }
    }

    private void NotifyTerminalCompleted()
    {
        if (hasCompletedVideo)
            return;

        hasCompletedVideo = true;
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

    /// <summary>
    /// Dynamically creates a temporary material mapped to the video render texture
    /// and injects it securely into the specified screen material index.
    /// </summary>
    private void ApplyVideoMaterialToScreen()
    {
        if (monitorRenderer == null || videoRenderTexture == null) return;

        // FIX: Clone the ORIGINAL screen material instead of the black one, 
        // to inherit the correct shader and emission properties.
        if (videoMaterial == null)
        {
            if (originalMaterials != null && screenMaterialIndex >= 0 && screenMaterialIndex < originalMaterials.Length)
            {
                videoMaterial = new Material(originalMaterials[screenMaterialIndex]);
            }
            else
            {
                videoMaterial = new Material(Shader.Find("Standard"));
            }
        }

        // CRITICAL FIX: Reset the base tint to pure white. 
        // If the base color remains black, the video texture multiplied by black equals a black screen.
        videoMaterial.color = Color.white;
        if (videoMaterial.HasProperty("_BaseColor"))
        {
            videoMaterial.SetColor("_BaseColor", Color.white);
        }

        // Broadly assign the video texture to cover HDRP, URP, and Standard shader pipelines
        if (videoMaterial.HasProperty("_BaseColorMap"))
            videoMaterial.SetTexture("_BaseColorMap", videoRenderTexture); // HDRP Lit
        if (videoMaterial.HasProperty("_UnlitColorMap"))
            videoMaterial.SetTexture("_UnlitColorMap", videoRenderTexture); // HDRP Unlit
        if (videoMaterial.HasProperty("_BaseMap"))
            videoMaterial.SetTexture("_BaseMap", videoRenderTexture);      // URP
        if (videoMaterial.HasProperty("_MainTex"))
            videoMaterial.SetTexture("_MainTex", videoRenderTexture);      // Standard
        videoMaterial.mainTexture = videoRenderTexture;

        // Drive self-illumination from the video texture so the monitor stays clearly visible during blackouts
        Color hdrEmission = new Color(videoEmissionIntensity, videoEmissionIntensity, videoEmissionIntensity, 1f);

        // HDRP (Lit / Unlit)
        if (videoMaterial.HasProperty("_EmissiveColorMap"))
        {
            videoMaterial.SetTexture("_EmissiveColorMap", videoRenderTexture);
            if (videoMaterial.HasProperty("_BaseColorMap"))
            {
                videoMaterial.SetTextureScale("_EmissiveColorMap", videoMaterial.GetTextureScale("_BaseColorMap"));
                videoMaterial.SetTextureOffset("_EmissiveColorMap", videoMaterial.GetTextureOffset("_BaseColorMap"));
            }
            videoMaterial.EnableKeyword("_EMISSIVE_COLOR_MAP");
        }
        if (videoMaterial.HasProperty("_UseEmissiveIntensity"))
            videoMaterial.SetFloat("_UseEmissiveIntensity", 1f);
        if (videoMaterial.HasProperty("_EmissiveColorLDR"))
            videoMaterial.SetColor("_EmissiveColorLDR", Color.white);
        if (videoMaterial.HasProperty("_EmissiveIntensity"))
            videoMaterial.SetFloat("_EmissiveIntensity", videoEmissionIntensity);
        if (videoMaterial.HasProperty("_EmissiveColor"))
            videoMaterial.SetColor("_EmissiveColor", hdrEmission);

        // Standard / URP fallback
        if (videoMaterial.HasProperty("_EmissionMap"))
            videoMaterial.SetTexture("_EmissionMap", videoRenderTexture);
        if (videoMaterial.HasProperty("_EmissionColor"))
        {
            videoMaterial.EnableKeyword("_EMISSION");
            videoMaterial.SetColor("_EmissionColor", hdrEmission);
        }

        // Apply the newly generated video material to the specified slot
        Material[] mats = monitorRenderer.materials;
        if (screenMaterialIndex >= 0 && screenMaterialIndex < mats.Length)
        {
            mats[screenMaterialIndex] = videoMaterial;
            monitorRenderer.materials = mats;
        }
    }

    /// <summary>
    /// Event callback triggered automatically when the VideoPlayer reaches the end of the clip.
    /// Swaps the screen back to black and displays an exit prompt.
    /// The original material will be restored when the player physically closes the terminal.
    /// </summary>
    private void OnVideoPlaybackComplete(VideoPlayer vp)
    {
        // Strict guard: Only execute if the terminal is actually hacked
        if (isHacked)
        {
            Debug.Log("<color=cyan>VIDEO FINISHED: Swapping to black screen and showing exit prompt.</color>");

            SwapScreenToBlack();

            if (statusText != null)
            {
                statusText.text = "MINIGAME COMPLETE\n\nYou can now exit this room :)\n\n<size=40>[Right Click] or [T] to disconnect</size>";
                statusText.gameObject.SetActive(true);
            }

            NotifyTerminalCompleted();
        }
    }

    private void HandleCheatCode()
    {
        if (Input.GetKey(KeyCode.LeftControl) && Input.GetKey(KeyCode.LeftShift) && Input.GetKeyDown(KeyCode.F10))
        {
            TriggerWin();
        }

        foreach (char c in Input.inputString)
        {
            if (c == '\b' || c == '\n' || c == '\r') continue;
            currentInput += c;
            if (currentInput.Length > skipMinigameCode.Length)
                currentInput = currentInput.Substring(currentInput.Length - skipMinigameCode.Length);

            if (currentInput == skipMinigameCode)
            {
                TriggerWin();
                currentInput = "";
            }
        }
    }
}