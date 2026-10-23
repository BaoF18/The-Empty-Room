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
    private float idleTimer = 0f;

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
    /// Ensures they do not overlap and do not spawn in the player's starting room.
    /// </summary>
    public void InitializeMonsters(List<RoomNode> allRooms, RoomNode playerStartRoom)
    {
        activeMonsters.Clear();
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
    /// Manages the 30-second logic cycles for monster movement.
    /// </summary>
    private void HandleMonsterCycle()
    {
        idleTimer += Time.deltaTime;

        if (idleTimer >= cycleTime)
        {
            idleTimer = 0f;

            // If the timer hits 30s again without player movement, they are lingering.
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
        idleTimer = 0f;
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
            // NEW: AMBUSH LOGIC
            // If the player walks into a room where a monster is currently waiting,
            // the monster SKIPS its movement turn and instantly materializes to attack.
            if (monster.currentRoom == playerRoom)
            {
                monster.currentRoom.hasMonster = true;
                occupiedRooms.Add(monster.currentRoom);
                UpdatePhysicalMonsterInstance(monster, playerRoom);
                continue; // Skip the rest of the movement logic for this monster
            }

            // Normal movement logic
            if (monster.currentRoom != null) monster.currentRoom.hasMonster = false;

            List<RoomNode> potentialTargets = new List<RoomNode>();

            // CHẾ ĐỘ TRUY SÁT: Người chơi chần chừ quá 60s
            if (isPlayerLingering)
            {
                RoomNode huntStep = GetNextStepTowardsPlayer(monster.currentRoom, playerRoom, occupiedRooms);
                if (huntStep != null)
                {
                    potentialTargets.Add(huntStep);
                }
            }

            // CHẾ ĐỘ ĐI DẠO: Đi ngẫu nhiên sang phòng bên cạnh
            if (potentialTargets.Count == 0)
            {
                foreach (var conn in monster.currentRoom.connections)
                {
                    RoomNode neighbor = conn.connectedRoom;
                    if (neighbor == null) continue;

                    // Luật cấm: Không được bước vào phòng người chơi nếu chưa hết 60s
                    if (!isPlayerLingering && neighbor == playerRoom) continue;

                    // Luật cấm: Không dẫm chân lên phòng có quái khác
                    if (occupiedRooms.Contains(neighbor)) continue;

                    potentialTargets.Add(neighbor);
                }
            }

            // Chốt hạ bước di chuyển
            if (potentialTargets.Count > 0)
            {
                monster.currentRoom = potentialTargets[Random.Range(0, potentialTargets.Count)];
            }

            monster.currentRoom.hasMonster = true;
            occupiedRooms.Add(monster.currentRoom);

            UpdatePhysicalMonsterInstance(monster, playerRoom);
        }

        // Cập nhật lại các con số BFS trên cửa
        gameManager.UpdateBFSScreens();
    }

    /// <summary>
    /// Mini-BFS logic to calculate the absolute shortest path from a monster to the player's room.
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
                    // Không cho phép bước đầu tiên dẫm lên phòng đã có quái khác đang đứng
                    if (current == startNode && occupiedRooms.Contains(next)) continue;

                    cameFrom[next] = current;
                    queue.Enqueue(next);
                }
            }
        }

        if (!cameFrom.ContainsKey(targetNode)) return null; // Không tìm thấy đường

        // Truy ngược lại (Backtrack) từ target về start để lấy bước đi đầu tiên
        RoomNode step = targetNode;
        while (cameFrom[step] != startNode)
        {
            step = cameFrom[step];
        }

        return step;
    }

    /// <summary>
    /// Instantiates the monster near the player's guaranteed NavMesh position.
    /// Completely bypasses the need for room pivots or manual SpawnPoints.
    /// </summary>
    private void UpdatePhysicalMonsterInstance(MonsterGridState monster, RoomNode playerRoom)
    {
        if (monster.currentRoom == playerRoom)
        {
            if (monster.physicalInstance == null)
            {
                // Lấy tọa độ của người chơi làm mốc an toàn tuyệt đối
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                Vector3 safePos = player != null ? player.transform.position : Vector3.zero;

                // Tản ra cách người chơi 4 đơn vị (ví dụ: rớt xuống từ phía sau lưng)
                Vector3 spawnOffset = safePos + new Vector3(4f, 0, 4f);

                // Hút chặt xuống thảm xanh NavMesh
                if (UnityEngine.AI.NavMesh.SamplePosition(spawnOffset, out UnityEngine.AI.NavMeshHit hit, 10f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    safePos = hit.position;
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
