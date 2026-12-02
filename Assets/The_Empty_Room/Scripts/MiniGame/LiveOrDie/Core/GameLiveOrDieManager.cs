using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class GameLiveOrDieManager : MonoBehaviour
{
    [Header("Rules & Triggers")]
    public AudioClip audioRuleIntro;
    public GameObject triggerRuleObject;
    public float maxConnectionDistance = 15f;
    [Header("Game State")]
    public bool isGameActive = false;

    [Header("Lighting System")]
    public List<Light> lightsToTurnOn = new List<Light>();

    public AudioSource audioSource;

    [Header("Victory & Timer Audio")]
    public AudioClip audioVictory;
    public AudioClip audioTenSecondsLeft;

    [Header("Dynamic Audio Stitching")]
    public AudioClip audioMonsterCountBase;
    public AudioClip[] numberAudios;
    public AudioClip audioRemainingDoorsBase;

    [Header("References")]
    public AudioLiveOrDieManager audioSystem;
    public MonsterLiveOrDieManager monsterManager;

    [Header("Player State")]
    public RoomNode currentRoom;
    private float playerStayTimer = 0f;
    private bool hasWarned10Sec = false;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>();
    [Min(1)]
    [Tooltip("Number of steps to advance before locking the next remaining exit door on each room transition (1 = sequential).")]
    public int josephusStepK = 1;
    private readonly List<DoorController> remainingExitDoors = new List<DoorController>();
    private int josephusCursor = 0;
    private bool josephusPoolInitialized = false;

    [Header("UI System")]
    private TextMeshProUGUI countdownTextUI;

    // Using a raw list instead of a Dictionary to prevent mathematical coordinate overlapping issues
    [HideInInspector]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        LocateCountdownUI();
        InitializeMazeGrid();
        InitializeMonstersManager();

        if (currentRoom != null)
        {
            UpdateBFSScreens();
        }
    }

    private void Update()
    {
        HandleIntroSkip(); // TÍNH NĂNG SKIP ĐƯỢC THÊM VÀO ĐÂY
        HandlePlayerIdleTimer();
    }

    /// <summary>
    /// Listens for player input to skip the introductory rules and force-start the game.
    /// </summary>
    private void HandleIntroSkip()
    {
        if (!isGameActive)
        {
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return))
            {
                Debug.Log("<color=yellow>INTRO SKIPPED by player! Forcing game start.</color>");

                if (audioSource != null && audioSource.isPlaying)
                {
                    audioSource.Stop();
                }

                if (audioSystem != null && audioSystem.TryGetComponent<AudioSource>(out AudioSource sysAudio))
                {
                    sysAudio.Stop();
                }

                if (triggerRuleObject != null)
                {
                    AudioSource[] triggerAudios = triggerRuleObject.GetComponentsInChildren<AudioSource>();
                    foreach (var audio in triggerAudios)
                    {
                        audio.Stop();
                    }
                }
                StartGameAfterIntro();
            }
        }
    }

    /// <summary>
    /// Dynamically locates the TextMeshPro UI component for the countdown timer.
    /// Scans the scene hierarchy for the designated Canvas and extracts its "Countdown" child.
    /// </summary>
    private void LocateCountdownUI()
    {
        // Find the parent Canvas globally by its exact name
        GameObject minigameScreen = GameObject.Find("LiveOrDieMinigameScreen");

        if (minigameScreen != null)
        {
            // Scan through all children (including inactive ones) to find the text element
            Transform[] allChildren = minigameScreen.GetComponentsInChildren<Transform>(true);
            foreach (Transform child in allChildren)
            {
                if (child.name == "Countdown")
                {
                    countdownTextUI = child.GetComponent<TextMeshProUGUI>();
                    Debug.Log("<color=cyan>UI SUCCESS: Countdown TMP successfully located.</color>");
                    break;
                }
            }
        }
        else
        {
            Debug.LogWarning("<color=yellow>UI WARNING: 'LiveOrDieMinigameScreen' canvas not found in the scene!</color>");
        }
    }

    /// <summary>
    /// Scans the map, initializes hex coordinates for AI, and automatically links rooms 
    /// using strict physical 3D bounding boxes to prevent false links to adjacent rooms.
    /// </summary>
    private void InitializeMazeGrid()
    {
        RoomNode[] rooms = FindObjectsByType<RoomNode>(FindObjectsSortMode.None);
        allRoomsInMaze = new List<RoomNode>(rooms);

        // Update hex grid coordinates utilizing the exact physical mesh bounds
        foreach (var room in rooms)
        {
            Renderer render = room.GetComponent<Renderer>();
            Vector3 realCenter = render != null ? render.bounds.center : room.transform.position;
            room.gridCoordinate = HexGridMath.WorldToHex(realCenter);
        }

        // Radar logic: Scan for neighboring rooms with a strict distance threshold
        foreach (var room in rooms)
        {
            foreach (var conn in room.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    RoomNode closestNeighbor = null;
                    float minDistance = float.MaxValue;

                    Renderer doorRender = conn.localDoor.doorObject.GetComponent<Renderer>();
                    Vector3 doorCenter = doorRender != null ? doorRender.bounds.center : conn.localDoor.doorObject.transform.position;

                    foreach (var otherRoom in rooms)
                    {
                        if (otherRoom == room) continue;

                        // Bypass inaccurate virtual pivot coordinates by extracting the exact center of the mesh bounds
                        Renderer roomRender = otherRoom.GetComponent<Renderer>();
                        Vector3 roomCenter = roomRender != null ? roomRender.bounds.center : otherRoom.transform.position;

                        float dist = Vector3.Distance(doorCenter, roomCenter);

                        if (dist < minDistance)
                        {
                            minDistance = dist;
                            closestNeighbor = otherRoom;
                        }
                    }

                    DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();

                    // Secure link ONLY if the closest room is within the strict corridor distance
                    if (closestNeighbor != null && minDistance <= maxConnectionDistance)
                    {
                        conn.connectedRoom = closestNeighbor;
                        if (dc != null) dc.targetRoom = closestNeighbor;
                    }
                    else
                    {
                        // EXPLICIT NULLIFICATION: Forces the door to face the void
                        conn.connectedRoom = null;
                        if (dc != null)
                        {
                            dc.targetRoom = null;
                            dc.isDoorExit = true;

                            // TỰ ĐỘNG GOM VÀO DANH SÁCH JOSEPHUS ĐỂ CHỜ KHÓA
                            if (!allExitDoors.Contains(dc))
                            {
                                allExitDoors.Add(dc);
                            }
                        }
                    }
                }
            }
        }

        InitializeJosephusPool();

        Debug.Log($"<color=cyan>Live Or Die: Grid initialized with {allRoomsInMaze.Count} rooms. Auto-linking completed!</color>");

        if (currentRoom == null && rooms.Length > 0)
        {
            currentRoom = rooms[0];
        }
    }

    public void InitializeMonstersManager()
    {
        if (monsterManager != null && currentRoom != null)
        {
            monsterManager.InitializeMonsters(allRoomsInMaze, currentRoom);
        }
    }

    /// <summary>
    /// Tracks player idle time. If the game hasn't officially started (during intro), 
    /// pauses the timer and displays a waiting message with a skip prompt.
    /// </summary>
    private void HandlePlayerIdleTimer()
    {
        if (countdownTextUI != null && !countdownTextUI.gameObject.activeSelf)
        {
            countdownTextUI.gameObject.SetActive(true);
        }

        // PAUSE TIMER DURING INTRO & SHOW SKIP PROMPT
        if (!isGameActive)
        {
            if (countdownTextUI != null)
            {
                countdownTextUI.text = "LISTEN TO THE RULES...\n<size=50%>[PRESS Z TO SKIP]</size>";
                countdownTextUI.color = Color.yellow;
            }
            return;
        }

        playerStayTimer += Time.deltaTime;
        float remainingTime = 30f - playerStayTimer;

        if (countdownTextUI != null)
        {
            if (remainingTime > 0)
            {
                countdownTextUI.text = $"TIME REMAINING: {Mathf.CeilToInt(remainingTime)}s";
                countdownTextUI.color = Color.white;
            }
            else
            {
                countdownTextUI.text = "HUNTED!";
                countdownTextUI.color = Color.red;
            }
        }

        if (playerStayTimer >= 20f && playerStayTimer < 30f && !hasWarned10Sec)
        {
            hasWarned10Sec = true;
            if (audioSystem != null && audioTenSecondsLeft != null)
            {
                AudioSource.PlayClipAtPoint(audioTenSecondsLeft, transform.position);
            }
        }
    }

    /// <summary>
    /// Temporarily locks or unlocks all doors in the current room. 
    /// Used to trap the player during the introductory rules audio.
    /// </summary>
    public void SetCurrentRoomDoorsLocked(bool lockState)
    {
        if (currentRoom == null) return;

        foreach (var conn in currentRoom.connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorObject != null)
            {
                DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
                if (dc != null)
                {
                    dc.isLocked = lockState;

                    // Sync with physical interactable script to update UI prompts ("Cửa đang khóa")
                    var interactable = dc.GetComponent<TER.Doors.DoorInteractable>();
                    if (interactable != null) interactable.Locked = lockState;
                }
            }
        }
    }

    /// <summary>
    /// Officially starts the game loop, unlocking the starting room and starting the 30s timer.
    /// </summary>
    public void StartGameAfterIntro()
    {
        isGameActive = true;
        SetCurrentRoomDoorsLocked(false);
        Debug.Log("<color=green>GAME STARTED: Starting doors unlocked, timer is now ticking!</color>");
    }

    /// <summary>
    /// Initializes the active Josephus elimination pool from all discovered outer exit doors.
    /// </summary>
    private void InitializeJosephusPool()
    {
        remainingExitDoors.Clear();
        josephusCursor = 0;
        josephusPoolInitialized = true;

        if (allExitDoors == null) return;

        foreach (var door in allExitDoors)
        {
            if (door != null && !door.isLocked && !remainingExitDoors.Contains(door))
            {
                remainingExitDoors.Add(door);
            }
        }
    }

    /// <summary>
    /// Locks one remaining exit door per call using the Josephus elimination step
    /// and disables BFS exit status on rooms whose outer exit doors are all sealed.
    /// </summary>
    public void ApplyJosephusLockRule(int stepK)
    {
        TryLockNextExitDoor(stepK);
    }

    private bool TryLockNextExitDoor(int stepK)
    {
        if (!josephusPoolInitialized)
        {
            InitializeJosephusPool();
        }

        if (remainingExitDoors.Count == 0)
        {
            return false;
        }

        int safeStep = Mathf.Max(1, stepK);
        josephusCursor = (josephusCursor + safeStep - 1) % remainingExitDoors.Count;

        DoorController lockedDoor = remainingExitDoors[josephusCursor];
        remainingExitDoors.RemoveAt(josephusCursor);

        if (lockedDoor != null)
        {
            lockedDoor.LockByJosephus();
            RefreshRoomExitStatus(lockedDoor);
        }

        if (remainingExitDoors.Count > 0)
        {
            josephusCursor %= remainingExitDoors.Count;
            return false;
        }

        josephusCursor = 0;
        return true;
    }

    /// <summary>
    /// Clears isExitRoom on a room once none of its outer exit doors remain unlocked,
    /// preventing BFS door displays from directing the player toward dead-end exit rooms.
    /// </summary>
    private void RefreshRoomExitStatus(DoorController lockedDoor)
    {
        if (lockedDoor == null) return;

        RoomNode ownerRoom = lockedDoor.currentRoom;
        if (ownerRoom == null && allRoomsInMaze != null)
        {
            foreach (var room in allRoomsInMaze)
            {
                if (room == null) continue;
                foreach (var conn in room.connections)
                {
                    if (conn.localDoor != null && conn.localDoor.doorObject == lockedDoor.gameObject)
                    {
                        ownerRoom = room;
                        break;
                    }
                }
                if (ownerRoom != null) break;
            }
        }

        if (ownerRoom == null || !ownerRoom.isExitRoom) return;

        foreach (var conn in ownerRoom.connections)
        {
            if (conn.localDoor == null || conn.localDoor.doorObject == null) continue;

            DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
            if (dc != null && dc.isDoorExit && !dc.isLocked)
            {
                return;
            }
        }

        ownerRoom.isExitRoom = false;
    }

    /// <summary>
    /// Triggers when the player fully transitions into a new room (opens the second corridor door).
    /// Seals all doors in the previous room, updates player location, and resets survival rules.
    /// </summary>
    public void OnPlayerEnterNewRoom(RoomNode newRoom)
    {
        // 1. SEAL THE PREVIOUS ROOM: Close all doors in the old room to prevent backtracking
        if (currentRoom != null && currentRoom != newRoom)
        {
            foreach (var conn in currentRoom.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    DoorController oldDoor = conn.localDoor.doorObject.GetComponent<DoorController>();
                    if (oldDoor != null)
                    {
                        oldDoor.CloseDoorLogic();
                    }
                }
            }
        }

        // 2. UPDATE PLAYER LOCATION
        currentRoom = newRoom;
        playerStayTimer = 0f;
        hasWarned10Sec = false;

        // 3. LOCK ONE EXIT DOOR BEFORE UPDATING BFS SCREENS SO DEAD ENDS DISPLAY IMMEDIATELY
        bool sealedFinalExit = TryLockNextExitDoor(josephusStepK);

        // 4. ADVANCE MONSTERS & REFRESH BFS SCREENS
        if (monsterManager != null)
        {
            monsterManager.OnPlayerMovedRoom();

            // If the final exit door was just sealed, summon a hunter immediately unless one is already here.
            if (sealedFinalExit && !HasActiveMonsterInRoom(currentRoom))
            {
                monsterManager.TriggerPenaltySpawn();
            }
        }
        else
        {
            UpdateBFSScreens();
        }
    }

    private bool HasActiveMonsterInRoom(RoomNode room)
    {
        if (monsterManager == null || room == null) return false;

        foreach (var monster in monsterManager.activeMonsters)
        {
            if (monster != null && monster.currentRoom == room)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Recalculates shortest paths to exits globally and updates UI text on all doors.
    /// Follows the strict hexagonal maze design rules.
    /// </summary>
    public void UpdateBFSScreens()
    {
        if (allRoomsInMaze == null || allRoomsInMaze.Count == 0) return;

        Dictionary<RoomNode, int> distances = PathfinderLiveOrDie.CalculateDistancesFromExits(allRoomsInMaze);

        foreach (var room in allRoomsInMaze)
        {
            foreach (var conn in room.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorDistanceText != null)
                {
                    RoomNode targetRoom = conn.connectedRoom;

                    // RULE 1: Outermost doors leading to the void OR manually flagged exits
                    if (targetRoom == null || conn.localDoor.isDoorExit)
                    {
                        DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();

                        // Đổi chữ EXIT thành X nếu thuật toán Josephus đã khóa cánh cửa này
                        if (dc != null && dc.isLocked)
                        {
                            conn.localDoor.doorDistanceText.text = "DEAD END";
                        }
                        else
                        {
                            conn.localDoor.doorDistanceText.text = "EXIT";
                        }

                        conn.localDoor.isDoorExit = true;
                        continue;
                    }

                    // RULE 2: Standard corridor doors leading to another room
                    if (distances.TryGetValue(targetRoom, out int displayDist) && displayDist >= 0)
                    {
                        // RULE 3: Apply the monster penalty modifier
                        if (targetRoom.hasMonster)
                        {
                            displayDist -= 1;
                        }

                        displayDist = Mathf.Max(0, displayDist);
                        conn.localDoor.doorDistanceText.text = displayDist.ToString();
                    }
                    else
                    {
                        conn.localDoor.doorDistanceText.text = "X";
                    }
                }
            }
        }
    }

    /// <summary>
    /// Plays the victory audio and loads the target scene after the audio finishes.
    /// </summary>
    public void PlayVictoryAudio()
    {
        if (audioVictory != null && audioSource != null)
        {
            audioSource.clip = audioVictory;
            audioSource.Play();
            Debug.Log("<color=green>VICTORY AUDIO PLAYING: Awaiting player to jump into the void...</color>");
        }
    }

    private IEnumerator LoadSceneAfterAudioRoutine(float delay)
    {
        yield return new WaitForSeconds(delay);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        GameSceneManager.Load("TestUI");
    }
}