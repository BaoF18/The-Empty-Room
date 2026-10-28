using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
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
    public TextMeshProUGUI passwordText;
    public Transform cameraTarget;

    [Header("Floating Arrow")]
    public GameObject floatingIndicator;

    [Header("Screen Material Swapper")]
    public MeshRenderer monitorRenderer;
    public int screenMaterialIndex = 3;
    public Material blackMaterial;

    private Material[] originalMaterials;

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
    private string savedPassword = "";

    private CancellationTokenSource cancellationTokenSource;

    private void Awake()
    {
        mainCam = Camera.main;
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
        // Nếu kẹt camera thì không cho bấm gì cả
        if (isCameraMoving) return;

        HandleCheatCode();

        // Right Click or Q to exit
        if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.T))
        {
            CloseTerminal();
        }

        // Handle Penalty Countdown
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
                if (passwordText != null && passwordText.gameObject.activeInHierarchy)
                {
                    passwordText.text = $"<color=red>SYSTEM LOCKOUT</color>\nSECURITY PROTOCOL ACTIVE\n\nRETRY IN: <color=yellow>{Mathf.CeilToInt(remaining)}s</color>\n\n<size=30>[Right Click] to exit</size>";
                }
            }
            return; // Block game input while locked out
        }

        if (isGameActive)
        {
            HandleMouseInput();
        }
    }

    // ==========================================
    // 3D PHYSICS MOUSE DETECTION & FAIL LOGIC
    // ==========================================
    private void HandleMouseInput()
    {
        if (minigameCam == null) return;

        Ray ray = minigameCam.ScreenPointToRay(Input.mousePosition);
        TerminalNode hoveredNode = null;

        // VÁ LỖI CHUỘT: Tăng độ dài tia Raycast và ép nó phải đụng chạm với Collider dạng Trigger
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
                TriggerFail("CONNECTION SEVERED"); // Released mouse early
            }
        }
    }

    // ==========================================
    // TERMINAL TOGGLE & SCREEN HANDLING
    // ==========================================
    public void OpenTerminal()
    {
        if (isCameraMoving) return;

        // Đảm bảo script luôn chạy (đề phòng inspector vô tình bị tắt)
        this.enabled = true;

        // TẮT MŨI TÊN KHI BẮT ĐẦU CHƠI
        if (floatingIndicator != null)
        {
            floatingIndicator.SetActive(false);
        }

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
                if (passwordText != null) passwordText.gameObject.SetActive(true);
            }
            else
            {
                isLockedOut = false;
                StartNewPuzzleProcess();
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

        Vector3 returnPos = mainCam.transform.position;
        Quaternion returnRot = mainCam.transform.rotation;

        StartCoroutine(MoveCamera(minigameCam.transform, returnPos, returnRot, () => {
            mainCam.enabled = true;
            SetPlayerVisibility(true);
            PlayerInteractionLock.SetBusy(false);

            if (minigameCam != null) Destroy(minigameCam.gameObject);

            if (isHacked)
            {
                if (passwordText != null)
                {
                    passwordText.text = $"ACCESS GRANTED\n\nPASSWORD:\n<size=80><color=green>{savedPassword}</color></size>";
                }
                this.enabled = false;
            }
            else
            {
                RestoreOriginalScreen();
                gameObject.SetActive(false);
                this.enabled = false;

                // BẬT LẠI MŨI TÊN VÌ CHƯA HACK XONG ĐÃ THOÁT NGANG
                if (floatingIndicator != null)
                {
                    floatingIndicator.SetActive(true);
                }
            }
        }));
    }

    private void SwapScreenToBlack()
    {
        if (monitorRenderer != null && blackMaterial != null)
        {
            originalMaterials = monitorRenderer.materials;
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
            if (camTransform != null) // Safety check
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

        // BẮT BUỘC PHẢI MỞ KHÓA BIẾN NÀY ĐỂ TRÁNH LIỆT BÀN PHÍM
        isCameraMoving = false;
        onComplete?.Invoke();
    }

    private void SetPlayerVisibility(bool isVisible)
    {
        if (mainCam != null && mainCam.transform.root != null)
        {
            Renderer[] playerRenderers = mainCam.transform.root.GetComponentsInChildren<Renderer>();
            foreach (var r in playerRenderers)
            {
                r.enabled = isVisible;
            }
        }
    }

    // ==========================================
    // PUZZLE GENERATION & MEMORY PHASE
    // ==========================================
    private void GenerateBoardUI()
    {
        RectTransform boardRect = hackGridPanel.GetComponent<RectTransform>();
        float finalSize = 100f; // Default fallback size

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
                box.center = new Vector3(0, 0, 5f); // Đẩy lùi về sau trục Z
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
        if (passwordText != null)
        {
            passwordText.text = "ESTABLISHING CONNECTION...\n<color=yellow>GENERATING DATA PATH</color>\nPLEASE WAIT.";
            passwordText.gameObject.SetActive(true);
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

        if (passwordText != null) passwordText.gameObject.SetActive(false);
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

    // ==========================================
    // WIN & FAIL PENALTY HANDLING
    // ==========================================
    private void TriggerFail(string reason)
    {
        isGameActive = false;
        isLockedOut = true;
        lockoutEndTime = Time.time + LOCKOUT_DURATION;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);
        if (passwordText != null)
        {
            passwordText.text = $"<color=red>SYSTEM LOCKOUT</color>\n{reason}\n\nRETRY IN: <color=yellow>20s</color>\n\n<size=30>[Right Click] to exit</size>";
            passwordText.gameObject.SetActive(true);
        }
    }

    private void TriggerWin()
    {
        isGameActive = false;
        isHacked = true;

        if (hackGridPanel != null) hackGridPanel.SetActive(false);

        // ĐÃ HACK XONG: Đảm bảo mũi tên bị giấu đi vĩnh viễn
        if (floatingIndicator != null)
        {
            floatingIndicator.SetActive(false);
        }

        savedPassword = UnityEngine.Random.Range(100000, 999999).ToString();

        if (passwordText != null)
        {
            passwordText.text = $"ACCESS GRANTED\n\nPASSWORD:\n<size=80><color=green>{savedPassword}</color></size>\n\n<size=30>[Right Click] to exit</size>";
            passwordText.gameObject.SetActive(true);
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