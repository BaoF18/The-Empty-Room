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

    [Header("Lingering Countdown Ambience OST")]
    [Tooltip("Ticking ambience OST played in sync with the lingering countdown clock.")]
    public AudioClip lingeringAmbienceOst;
    [Tooltip("Optional dedicated AudioSource for the lingering OST (auto-created if left empty so it never collides with intro/victory clips).")]
    public AudioSource lingeringAudioSource;
    public AudioType lingeringAudioType = AudioType.Ambient;
    [Range(0f, 1f)]
    public float lingeringOstVolume = 1f;
    [Tooltip("Restart OST from sample 0 on the DSP clock each time the player enters a new room so the ticking stays 1:1 with the 30s countdown.")]
    public bool restartOstOnRoomTransition = true;
    [Min(1f)]
    [Tooltip("Seconds allowed per room before the player enters HUNTED (lingering) state.")]
    public float roomStayDuration = 30f;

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
    private double lingeringTimerDspStart = 0d;
    private bool hasSyncedDspClock = false;
    private bool isLingeringPausedByTimeScale = false;
    private double pauseStartedDsp = 0d;

    /// <summary>
    /// Current elapsed seconds in the active room, locked to the audio DSP clock when the lingering OST is playing.
    /// </summary>
    public float PlayerStayElapsed => playerStayTimer;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>();
    [Min(1)]
    [Tooltip("Number of steps to advance before locking the next remaining exit door on each room transition (1 = sequential).")]
    public int josephusStepK = 1;
    private readonly List<DoorController> remainingExitDoors = new List<DoorController>();
    private int josephusCursor = 0;
    private bool josephusPoolInitialized = false;

    [Header("UI System")]
    [SerializeField] private TextMeshProUGUI countdownTextUI;

    // Using a raw list instead of a Dictionary to prevent mathematical coordinate overlapping issues
    [HideInInspector]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        PreloadLingeringOst();
        LocateCountdownUI();
        InitializeMazeGrid();
        InitializeMonstersManager();

        if (currentRoom != null)
        {
            UpdateBFSScreens();
        }
    }

    private void OnDisable()
    {
        StopLingeringOst();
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
    /// Scans the scene hierarchy for the designated Canvas and extracts its "Countdown" child,
    /// creating a fallback HUD automatically if the Canvas was removed (e.g. after swapping Player prefabs).
    /// </summary>
    private void LocateCountdownUI()
    {
        if (countdownTextUI != null)
            return;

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
                    return;
                }
            }
        }

        // Self-healing fallback: recreate the standard LiveOrDieMinigameScreen / Countdown HUD at runtime.
        countdownTextUI = CreateFallbackCountdownHud();
        Debug.LogWarning("<color=yellow>UI WARNING: 'LiveOrDieMinigameScreen' canvas was missing — created runtime fallback HUD.</color>");
    }

    private static TextMeshProUGUI CreateFallbackCountdownHud()
    {
        GameObject canvasGo = new GameObject("LiveOrDieMinigameScreen");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        UnityEngine.UI.CanvasScaler scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        GameObject textGo = new GameObject("Countdown");
        textGo.transform.SetParent(canvasGo.transform, false);

        TextMeshProUGUI tmp = textGo.AddComponent<TextMeshProUGUI>();
        RectTransform rect = tmp.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(506.13f, -58.68f);
        rect.sizeDelta = new Vector2(1012.26f, 117.36f);

        tmp.text = "Tik tak";
        tmp.fontSize = 60f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        return tmp;
    }

    /// <summary>
    /// Detects whether rooms have distinct per-room Transform pivots (new map)
    /// versus sharing a collapsed map-origin pivot (legacy map).
    /// </summary>
    private static bool HasDistinctRoomPivots(RoomNode[] rooms)
    {
        if (rooms == null || rooms.Length < 2)
            return false;

        Vector3 firstPivot = rooms[0].transform.position;
        for (int i = 1; i < rooms.Length; i++)
        {
            if (rooms[i] != null && (rooms[i].transform.position - firstPivot).sqrMagnitude > 1f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Scans the map, initializes hex coordinates for AI, and automatically links rooms.
    /// Uses exact per-room Transform pivots when available, falling back to mesh bounds center on legacy maps.
    /// </summary>
    private void InitializeMazeGrid()
    {
        RoomNode[] rooms = FindObjectsByType<RoomNode>(FindObjectsSortMode.None);
        allRoomsInMaze = new List<RoomNode>(rooms);
        allExitDoors.Clear();

        bool useRoomPivots = HasDistinctRoomPivots(rooms);

        // Update hex grid coordinates from each room's logical center.
        foreach (var room in rooms)
        {
            Vector3 realCenter = room.GetLogicalCenter(useRoomPivots);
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

                        Vector3 roomCenter = otherRoom.GetLogicalCenter(useRoomPivots);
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
                        if (dc != null)
                        {
                            dc.targetRoom = closestNeighbor;
                            dc.isDoorExit = false;
                        }
                        conn.localDoor.isDoorExit = false;
                    }
                    else
                    {
                        // EXPLICIT NULLIFICATION: Forces the door to face the void
                        conn.connectedRoom = null;
                        conn.localDoor.isDoorExit = true;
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

        Debug.Log($"<color=cyan>Live Or Die: Grid initialized with {allRoomsInMaze.Count} rooms (pivotMode={useRoomPivots}, exits={allExitDoors.Count}). Auto-linking completed!</color>");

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

        // Keep DSP-anchored timer and OST cleanly paused while Time.timeScale is 0 (e.g. Pause/Settings menu).
        if (Time.timeScale <= 0f)
        {
            if (!isLingeringPausedByTimeScale)
            {
                isLingeringPausedByTimeScale = true;
                pauseStartedDsp = AudioSettings.dspTime;
                if (lingeringAudioSource != null && lingeringAudioSource.isPlaying)
                    lingeringAudioSource.Pause();
            }
            return;
        }

        if (isLingeringPausedByTimeScale)
        {
            isLingeringPausedByTimeScale = false;
            double pauseDuration = AudioSettings.dspTime - pauseStartedDsp;
            lingeringTimerDspStart += pauseDuration;
            if (lingeringAudioSource != null)
                lingeringAudioSource.UnPause();
        }

        if (hasSyncedDspClock && lingeringAudioSource != null)
        {
            lingeringAudioSource.volume = ResolveLingeringVolume();
            playerStayTimer = Mathf.Max(0f, (float)(AudioSettings.dspTime - lingeringTimerDspStart));
        }
        else
        {
            playerStayTimer += Time.deltaTime;
        }

        float stayLimit = Mathf.Max(1f, roomStayDuration);
        float remainingTime = stayLimit - playerStayTimer;

        if (countdownTextUI != null)
        {
            if (remainingTime > 0f)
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

        float warnAt = stayLimit - 10f;
        if (warnAt > 0f && playerStayTimer >= warnAt && playerStayTimer < stayLimit && !hasWarned10Sec)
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
    /// Officially starts the game loop, unlocking the starting room and starting the 30s timer
    /// synchronized on the audio DSP clock with the lingering ambience OST.
    /// </summary>
    public void StartGameAfterIntro()
    {
        isGameActive = true;
        SetCurrentRoomDoorsLocked(false);
        ResetAndStartLingeringTimer(forceRestartAudio: true);
        Debug.Log("<color=green>GAME STARTED: Starting doors unlocked, timer & lingering OST are now ticking in sync!</color>");
    }

    private void PreloadLingeringOst()
    {
        if (lingeringAmbienceOst != null && lingeringAmbienceOst.loadState == AudioDataLoadState.Unloaded)
        {
            lingeringAmbienceOst.LoadAudioData();
        }
    }

    private void EnsureLingeringAudioSource()
    {
        if (lingeringAudioSource != null)
            return;

        GameObject ostChild = new GameObject("LingeringOstAudioSource");
        ostChild.transform.SetParent(transform, false);
        lingeringAudioSource = ostChild.AddComponent<AudioSource>();
        lingeringAudioSource.playOnAwake = false;
        lingeringAudioSource.loop = true;
        lingeringAudioSource.spatialBlend = 0f;
    }

    private float ResolveLingeringVolume()
    {
        float channelVolume = AudioManager.Instance != null
            ? AudioManager.Instance.GetFinalVolume(lingeringAudioType)
            : 1f;
        return Mathf.Clamp01(lingeringOstVolume) * channelVolume;
    }

    private void ResetAndStartLingeringTimer(bool forceRestartAudio)
    {
        playerStayTimer = 0f;
        hasWarned10Sec = false;
        isLingeringPausedByTimeScale = false;

        if (lingeringAmbienceOst == null)
        {
            hasSyncedDspClock = false;
            return;
        }

        EnsureLingeringAudioSource();
        if (lingeringAudioSource == null)
        {
            hasSyncedDspClock = false;
            return;
        }

        PreloadLingeringOst();
        lingeringAudioSource.volume = ResolveLingeringVolume();
        lingeringAudioSource.loop = true;

        if (forceRestartAudio || restartOstOnRoomTransition || !lingeringAudioSource.isPlaying || lingeringAudioSource.clip != lingeringAmbienceOst)
        {
            lingeringAudioSource.Stop();
            lingeringAudioSource.clip = lingeringAmbienceOst;
            lingeringAudioSource.time = 0f;

            // Schedule both playback and countdown origin on the same DSP timestamp so frame spikes never drift the tick.
            double scheduledStart = AudioSettings.dspTime + 0.02d;
            lingeringAudioSource.PlayScheduled(scheduledStart);
            lingeringTimerDspStart = scheduledStart;
        }
        else
        {
            // Keep audio playing continuously while re-anchoring the room timer to the current DSP timestamp.
            lingeringTimerDspStart = AudioSettings.dspTime;
        }

        hasSyncedDspClock = true;
    }

    /// <summary>
    /// Stops the lingering ambience OST cleanly (e.g. on victory, jumpscare, or scene exit).
    /// </summary>
    public void StopLingeringOst()
    {
        hasSyncedDspClock = false;
        isLingeringPausedByTimeScale = false;

        if (lingeringAudioSource != null && lingeringAudioSource.isPlaying)
        {
            lingeringAudioSource.Stop();
        }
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

        // 2. UPDATE PLAYER LOCATION & RESYNC LINGERING TIMER + OST ON THE DSP CLOCK
        currentRoom = newRoom;
        ResetAndStartLingeringTimer(forceRestartAudio: false);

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
        StopLingeringOst();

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