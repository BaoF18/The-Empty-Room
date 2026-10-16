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

    [Header("Player State")]
    public RoomNode currentRoom;
    private float playerStayTimer = 0f;
    private bool hasWarned10Sec = false;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>();

    // Using a raw list instead of Dictionary to prevent coordinate overlapping issues
    [HideInInspector]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        InitializeMazeGrid();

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
    /// using 3D spatial distance (Radar logic), bypassing manual setup entirely.
    /// </summary>
    private void InitializeMazeGrid()
    {
        RoomNode[] rooms = FindObjectsByType<RoomNode>(FindObjectsSortMode.None);
        allRoomsInMaze = new List<RoomNode>(rooms);

        // 1. Assign math coordinates (Q, R) for future AI/Monster logic
        foreach (var room in rooms)
        {
            room.gridCoordinate = HexGridMath.WorldToHex(room.transform.position);
        }

        // 2. Automatically link doors to neighboring rooms using spatial radar
        foreach (var room in rooms)
        {
            foreach (var conn in room.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    RoomNode closestNeighbor = null;
                    float minDistance = float.MaxValue;

                    // Measure which room is closest to this specific physical door
                    foreach (var otherRoom in rooms)
                    {
                        if (otherRoom == room) continue;

                        float dist = Vector3.Distance(conn.localDoor.doorObject.transform.position, otherRoom.transform.position);
                        if (dist < minDistance)
                        {
                            minDistance = dist;
                            closestNeighbor = otherRoom;
                        }
                    }

                    // If a valid neighbor is found within a 30-meter radius, lock the connection
                    if (closestNeighbor != null && minDistance < 30f)
                    {
                        conn.connectedRoom = closestNeighbor; // For BFS O(1) traversal

                        // Inject the destination room directly into the door controller
                        DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
                        if (dc != null) dc.targetRoom = closestNeighbor;
                    }
                }
            }
        }

        Debug.Log($"<color=cyan>Live Or Die: Maze initialized with {allRoomsInMaze.Count} rooms. Auto-linking completed!</color>");

        if (currentRoom == null && rooms.Length > 0)
        {
            currentRoom = rooms[0];
        }
    }

    private void HandlePlayerIdleTimer()
    {
        playerStayTimer += Time.deltaTime;

        // Trigger 10-second warning if player idles between 20-30 seconds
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
            // Subtract 1 to account for 0-indexed list shifting after removals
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

        UpdateBFSScreens();
    }

    /// <summary>
    /// Recalculates shortest paths using BFS and updates UI text on all active doors in the current room.
    /// </summary>
    private void UpdateBFSScreens()
    {
        if (currentRoom == null || allRoomsInMaze == null || allRoomsInMaze.Count == 0) return;

        Dictionary<RoomNode, int> distances = PathfinderLiveOrDie.CalculateDistances(currentRoom, allRoomsInMaze);

        foreach (var conn in currentRoom.connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorDistanceText != null)
            {
                // Display 'EXIT' if the physical door is explicitly marked as an exit
                if (conn.localDoor.isDoorExit)
                {
                    conn.localDoor.doorDistanceText.text = "EXIT";
                    continue;
                }

                RoomNode targetRoom = conn.connectedRoom;

                if (targetRoom != null && distances.ContainsKey(targetRoom))
                {
                    int dist = distances[targetRoom];
                    // -1 represents an unreachable node (e.g., path blocked by Josephus protocol)
                    conn.localDoor.doorDistanceText.text = (dist == -1) ? "X" : dist.ToString();
                }
                else
                {
                    conn.localDoor.doorDistanceText.text = "-";
                }
            }
        }
    }
}
