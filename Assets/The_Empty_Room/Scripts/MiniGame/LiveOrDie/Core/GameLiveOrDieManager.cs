using UnityEngine;
using System.Collections.Generic;

public class GameLiveOrDieManager : MonoBehaviour
{
    [Header("Rules & Triggers")]
    public AudioClip audioRuleIntro;
    public GameObject triggerRuleObject;

    [Header("Lighting System")]
    public List<Light> lightsToTurnOn = new List<Light>();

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

    // Using a raw list instead of a Dictionary to prevent mathematical coordinate overlapping issues
    [HideInInspector]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        InitializeMazeGrid();
        InitializeMonstersManager();

        if (currentRoom != null)
        {
            UpdateBFSScreens();
        }
    }

    private void Update()
    {
        HandlePlayerIdleTimer();
    }

    /// <summary>
    /// Scans the map, initializes hex coordinates for AI, and automatically links rooms 
    /// using physical 3D bounding boxes to bypass manual setup entirely.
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

        // Radar logic: Scan for neighboring rooms using physical Renderer bounds to avoid pivot point inaccuracies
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

                    // Secure link if a neighbor is found within a 40-unit safe radius
                    if (closestNeighbor != null && minDistance < 40f)
                    {
                        conn.connectedRoom = closestNeighbor;

                        DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
                        if (dc != null) dc.targetRoom = closestNeighbor;
                    }
                }
            }
        }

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

    private void HandlePlayerIdleTimer()
    {
        playerStayTimer += Time.deltaTime;

        // Trigger a 10-second warning if the player idles between 20-30 seconds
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
    /// Executes the Josephus algorithm to procedurally lock exit doors based on a step count.
    /// </summary>
    public void ApplyJosephusLockRule(int stepK)
    {
        if (allExitDoors == null || allExitDoors.Count <= 1) return;

        List<DoorController> tempExitList = new List<DoorController>(allExitDoors);
        int currentIndex = 0;

        while (tempExitList.Count > 1)
        {
            // Subtract 1 to account for 0-indexed list shifting after list removals
            currentIndex = (currentIndex + stepK - 1) % tempExitList.Count;

            DoorController lockedDoor = tempExitList[currentIndex];
            if (lockedDoor != null)
            {
                lockedDoor.isLocked = true;
            }

            tempExitList.RemoveAt(currentIndex);
        }
    }

    /// <summary>
    /// Triggers when the player fully transitions into a new room.
    /// </summary>
    public void OnPlayerEnterNewRoom(RoomNode newRoom)
    {
        currentRoom = newRoom;
        playerStayTimer = 0f;
        hasWarned10Sec = false;
        //Reset 30s timer and force the enemies to move
        if (monsterManager != null)
        {
            monsterManager.OnPlayerMovedRoom();
        }
        UpdateBFSScreens();
    }

    /// <summary>
    /// Recalculates shortest paths to exits globally and updates UI text on all doors across the maze.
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

                    if (targetRoom != null && distances.ContainsKey(targetRoom))
                    {
                        int dist = distances[targetRoom];

                        if (dist == 0 || targetRoom.isExitRoom)
                        {
                            conn.localDoor.doorDistanceText.text = "EXIT";
                        }
                        else if (dist == -1)
                        {
                            conn.localDoor.doorDistanceText.text = "X";
                        }
                        else
                        {
                            // Apply monster modifier: Subtract 1 if the target room currently houses a monster
                            int displayDist = targetRoom.hasMonster ? dist - 1 : dist;

                            // Prevent negative numbers on the UI if the distance was already 1
                            displayDist = Mathf.Max(0, displayDist);

                            conn.localDoor.doorDistanceText.text = displayDist.ToString();
                        }
                    }
                    else
                    {
                        conn.localDoor.doorDistanceText.text = "-";
                    }
                }
            }
        }
    }
}