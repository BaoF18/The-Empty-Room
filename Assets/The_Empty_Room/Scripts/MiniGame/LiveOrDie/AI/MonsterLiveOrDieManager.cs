using System.Collections.Generic;
using UnityEngine;
using System.Linq;

/// <summary>
/// Tracks the abstract state and physical instance of a monster on the maze grid.
/// </summary>
[System.Serializable]
public class MonsterGridState
{
    public RoomNode currentRoom;
    public GameObject physicalInstance; // The spawned NavMesh Agent, null if off-screen
}

public class MonsterLiveOrDieManager : MonoBehaviour
{
    [Header("Core References")]
    public GameLiveOrDieManager gameManager;
    public GameObject monsterPrefab;

    [Header("Monster Settings")]
    public int initialMonsterCount = 3;
    public List<MonsterGridState> activeMonsters = new List<MonsterGridState>();

    [Header("Cycle Timers")]
    public float cycleTime = 30f;
    private int lastTriggeredCycle = 0;

    // Tracks if the player has been idle for more than one cycle (60+ seconds)
    private bool isPlayerLingering = false;

    private void Update()
    {
        if (gameManager == null || gameManager.currentRoom == null) return;
        if (gameManager != null && !gameManager.isGameActive) return;
        HandleMonsterCycle();
    }

    /// <summary>
    /// Initializes monsters into random rooms at the start of the game.
    /// Ensures they do not overlap and do not spawn in the player's starting room or Ring 2 (Exit Rooms).
    /// </summary>
    public void InitializeMonsters(List<RoomNode> allRooms, RoomNode playerStartRoom)
    {
        activeMonsters.Clear();
        lastTriggeredCycle = 0;
        isPlayerLingering = false;
        List<RoomNode> availableRooms = allRooms.Where(r => r != playerStartRoom && !r.isExitRoom).ToList();

        for (int i = 0; i < initialMonsterCount; i++)
        {
            if (availableRooms.Count == 0) break;

            int randomIndex = Random.Range(0, availableRooms.Count);
            RoomNode chosenRoom = availableRooms[randomIndex];
            availableRooms.RemoveAt(randomIndex);

            MonsterGridState newMonster = new MonsterGridState { currentRoom = chosenRoom };
            chosenRoom.hasMonster = true; // Modifies BFS distance calculation

            activeMonsters.Add(newMonster);
        }
    }

    /// <summary>
    /// Manages the 30-second logic cycles for monster movement, driven by GameLiveOrDieManager's
    /// DSP-synchronized stay timer so monster steps never drift from the HUD countdown or ticking OST.
    /// </summary>
    private void HandleMonsterCycle()
    {
        float safeCycle = Mathf.Max(1f, cycleTime);
        int completedCycles = Mathf.FloorToInt(gameManager.PlayerStayElapsed / safeCycle);

        if (completedCycles > lastTriggeredCycle)
        {
            lastTriggeredCycle = completedCycles;

            // Once the first 30s cycle elapses without room transition, the player is lingering.
            // Monsters are now permitted to enter the player's room.
            if (!isPlayerLingering)
            {
                isPlayerLingering = true;
            }

            ExecuteMonsterMovement();
        }
    }

    /// <summary>
    /// Resets the cycle timer and lingering state when the player successfully transitions to a new room.
    /// </summary>
    public void OnPlayerMovedRoom()
    {
        lastTriggeredCycle = 0;
        isPlayerLingering = false; // Reset to strict rule: Monsters cannot enter player's room

        ExecuteMonsterMovement();
    }

    /// <summary>
    /// Calculates the next valid room. Shifts from random roaming to aggressive pathfinding 
    /// if the player lingers. Includes an ambush check if the player steps into an occupied room.
    /// </summary>
    private void ExecuteMonsterMovement()
    {
        RoomNode playerRoom = gameManager.currentRoom;
        HashSet<RoomNode> occupiedRooms = new HashSet<RoomNode>();

        foreach (var monster in activeMonsters)
        {
            // AMBUSH LOGIC
            // If the player walks into a room where a monster is currently waiting,
            // the monster SKIPS its movement turn and instantly materializes to attack.
            if (monster.currentRoom == playerRoom)
            {
                monster.currentRoom.hasMonster = true;
                occupiedRooms.Add(monster.currentRoom);
                UpdatePhysicalMonsterInstance(monster, playerRoom);
                continue; // Skip the rest of the movement logic for this monster
            }

            // Normal movement initialization
            if (monster.currentRoom != null) monster.currentRoom.hasMonster = false;

            List<RoomNode> potentialTargets = new List<RoomNode>();

            // HUNTING MODE: Player has lingered for more than 60s
            if (isPlayerLingering)
            {
                RoomNode huntStep = GetNextStepTowardsPlayer(monster.currentRoom, playerRoom, occupiedRooms);
                if (huntStep != null)
                {
                    potentialTargets.Add(huntStep);
                }
            }

            // ROAMING MODE: Randomly wander to adjacent rooms
            if (potentialTargets.Count == 0)
            {
                foreach (var conn in monster.currentRoom.connections)
                {
                    RoomNode neighbor = conn.connectedRoom;
                    if (neighbor == null) continue;

                    // Restriction 1: Do not enter the player's room unless lingering
                    if (!isPlayerLingering && neighbor == playerRoom) continue;

                    // Restriction 2: Prevent multiple monsters from occupying the same room
                    if (occupiedRooms.Contains(neighbor)) continue;

                    // Restriction 3: Strictly forbid entering Ring 2 (Exit/Dead-End rooms)
                    if (neighbor.isExitRoom) continue;

                    potentialTargets.Add(neighbor);
                }
            }

            // Finalize movement step
            if (potentialTargets.Count > 0)
            {
                monster.currentRoom = potentialTargets[Random.Range(0, potentialTargets.Count)];
            }

            monster.currentRoom.hasMonster = true;
            occupiedRooms.Add(monster.currentRoom);

            UpdatePhysicalMonsterInstance(monster, playerRoom);
        }

        // Refresh UI distances after monster state changes
        gameManager.UpdateBFSScreens();
    }

    /// <summary>
    /// Mini-BFS logic to calculate the absolute shortest path from a monster to the player's room.
    /// Restricted from pathfinding through Ring 2 rooms.
    /// </summary>
    private RoomNode GetNextStepTowardsPlayer(RoomNode startNode, RoomNode targetNode, HashSet<RoomNode> occupiedRooms)
    {
        if (startNode == targetNode) return startNode;

        Queue<RoomNode> queue = new Queue<RoomNode>();
        Dictionary<RoomNode, RoomNode> cameFrom = new Dictionary<RoomNode, RoomNode>();

        queue.Enqueue(startNode);
        cameFrom[startNode] = null;

        while (queue.Count > 0)
        {
            RoomNode current = queue.Dequeue();
            if (current == targetNode) break;

            foreach (var conn in current.connections)
            {
                RoomNode next = conn.connectedRoom;
                if (next != null && !cameFrom.ContainsKey(next))
                {
                    // Restriction 1: Prevent step overlap with other monsters on the very first move
                    if (current == startNode && occupiedRooms.Contains(next)) continue;

                    // Restriction 2: Strictly forbid pathfinding through Ring 2 (Exit/Dead-End rooms)
                    if (next.isExitRoom) continue;

                    cameFrom[next] = current;
                    queue.Enqueue(next);
                }
            }
        }

        if (!cameFrom.ContainsKey(targetNode)) return null; // Path blocked or unavailable

        // Backtrack from target to start to extract the immediate next step
        RoomNode step = targetNode;
        while (cameFrom[step] != startNode)
        {
            step = cameFrom[step];
        }

        return step;
    }

    /// <summary>
    /// Instantiates the monster inside the player's current room on a valid NavMesh point.
    /// Uses the room's per-room pivot when available so monsters spawn cleanly inside the room
    /// across from the player, falling back to a player-relative offset on legacy shared-origin maps.
    /// </summary>
    private void UpdatePhysicalMonsterInstance(MonsterGridState monster, RoomNode playerRoom)
    {
        if (monster.currentRoom == playerRoom)
        {
            if (monster.physicalInstance == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                Vector3 playerPos = player != null ? player.transform.position : Vector3.zero;
                Vector3 safePos = playerPos;

                bool spawnedFromRoomPivot = false;
                if (playerRoom != null)
                {
                    Vector3 roomPivot = playerRoom.transform.position;
                    Vector3 flatDelta = playerPos - roomPivot;
                    flatDelta.y = 0f;

                    // When the room has a real per-room pivot near the player, spawn on the opposite side inside the room.
                    if (flatDelta.sqrMagnitude <= 25f)
                    {
                        Vector3 awayFromPlayer = flatDelta.sqrMagnitude > 0.04f
                            ? -flatDelta.normalized
                            : (player != null ? -player.transform.forward : Vector3.forward);
                        awayFromPlayer.y = 0f;
                        awayFromPlayer.Normalize();

                        Vector3 desiredPos = roomPivot + awayFromPlayer * 1.6f;
                        if (UnityEngine.AI.NavMesh.SamplePosition(desiredPos, out UnityEngine.AI.NavMeshHit roomHit, 3f, UnityEngine.AI.NavMesh.AllAreas))
                        {
                            safePos = roomHit.position;
                            spawnedFromRoomPivot = true;
                        }
                    }
                }

                if (!spawnedFromRoomPivot)
                {
                    Vector3 spawnOffset = playerPos + new Vector3(4f, 0f, 4f);
                    if (UnityEngine.AI.NavMesh.SamplePosition(spawnOffset, out UnityEngine.AI.NavMeshHit hit, 10f, UnityEngine.AI.NavMesh.AllAreas))
                    {
                        safePos = hit.position;
                    }
                }

                monster.physicalInstance = Instantiate(monsterPrefab, safePos, Quaternion.identity);
            }
        }
        else
        {
            if (monster.physicalInstance != null)
            {
                Destroy(monster.physicalInstance);
                monster.physicalInstance = null;
            }
        }
    }

    /// <summary>
    /// Penalty trigger: Spawns a new monster directly into the player's room for choosing an incorrect exit.
    /// </summary>
    public void TriggerPenaltySpawn()
    {
        if (gameManager == null || gameManager.currentRoom == null) return;

        RoomNode playerRoom = gameManager.currentRoom;

        MonsterGridState penaltyMonster = new MonsterGridState
        {
            currentRoom = playerRoom
        };

        playerRoom.hasMonster = true;
        activeMonsters.Add(penaltyMonster);

        // Immediately instantiate the physical NavMesh agent since it spawns directly on the player
        UpdatePhysicalMonsterInstance(penaltyMonster, playerRoom);

        // Recalculate BFS distances to reflect the new monster's presence
        gameManager.UpdateBFSScreens();

        Debug.Log($"<color=red>PENALTY: Wrong door! Total active monsters increased to {activeMonsters.Count}.</color>");
    }
}