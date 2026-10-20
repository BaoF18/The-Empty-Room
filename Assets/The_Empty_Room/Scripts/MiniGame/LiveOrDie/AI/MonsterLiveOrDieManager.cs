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
    /// Calculates the next valid room for each monster based on the current behavioral rules.
    /// </summary>
    private void ExecuteMonsterMovement()
    {
        RoomNode playerRoom = gameManager.currentRoom;
        HashSet<RoomNode> occupiedRooms = new HashSet<RoomNode>();

        foreach (var monster in activeMonsters)
        {
            if (monster.currentRoom != null) monster.currentRoom.hasMonster = false;

            List<RoomNode> potentialTargets = new List<RoomNode>();

            foreach (var conn in monster.currentRoom.connections)
            {
                RoomNode neighbor = conn.connectedRoom;
                if (neighbor == null) continue;

                // Rule 1: Cannot enter player room during the first 30s cycle
                if (!isPlayerLingering && neighbor == playerRoom) continue;

                // Rule 2: Monsters cannot occupy the same room
                if (occupiedRooms.Contains(neighbor)) continue;

                potentialTargets.Add(neighbor);
            }

            if (potentialTargets.Count > 0)
            {
                monster.currentRoom = potentialTargets[Random.Range(0, potentialTargets.Count)];
            }

            monster.currentRoom.hasMonster = true;
            occupiedRooms.Add(monster.currentRoom);

            UpdatePhysicalMonsterInstance(monster, playerRoom);
        }

        // Notify GameManager to recalculate BFS because monster positions changed
        gameManager.UpdateBFSScreens();
    }

    /// <summary>
    /// Instantiates or destroys the physical NavMesh agent based on room proximity.
    /// </summary>
    private void UpdatePhysicalMonsterInstance(MonsterGridState monster, RoomNode playerRoom)
    {
        // Materialize the monster if it enters the player's current room
        if (monster.currentRoom == playerRoom)
        {
            if (monster.physicalInstance == null)
            {
                // Spawns at the room's designated Empty Object center
                Transform spawnPoint = monster.currentRoom.GetRoomCenterTransform();
                monster.physicalInstance = Instantiate(monsterPrefab, spawnPoint.position, Quaternion.identity);
            }
        }
        else
        {
            // Despawn to save rendering and NavMesh processing resources
            if (monster.physicalInstance != null)
            {
                Destroy(monster.physicalInstance);
                monster.physicalInstance = null;
            }
        }
    }
}
