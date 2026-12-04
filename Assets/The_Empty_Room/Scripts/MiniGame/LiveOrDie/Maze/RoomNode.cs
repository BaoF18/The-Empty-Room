using UnityEngine;
using System.Collections.Generic;
using TMPro;

[System.Serializable]
public class DoorInfo
{
    public string doorName;
    public GameObject doorObject;
    public TextMeshPro doorDistanceText;
    public GameObject roomInDoor;
    public bool isExitRoom = false;
    public float openRotationAngle = 90f;
    public bool isDoorExit = false;
}

[System.Serializable]
public class RoomConnection
{
    [Header("Corridor Info")]
    public string connectionName;

    [Header("Symmetrical Doors")]
    public DoorInfo localDoor;
    public DoorInfo neighborDoor;

    // Cache the resolved destination room for lightning-fast BFS traversal O(1) lookup
    [HideInInspector]
    public RoomNode connectedRoom;

    [Header("Monster Settings (Optional)")]
    public GameObject monsterPrefab;
    public Transform monsterSpawnPoint;
}

public class RoomNode : MonoBehaviour
{
    [Header("Room Identifiers")]
    public int roomId;

    [Header("Hex Grid Data")]
    // Stores the mathematical axial coordinate (Q, R) for procedural generation logic
    public Vector2Int gridCoordinate;
    public bool isExitRoom = false;

    [Header("Runtime State")]
    [HideInInspector]
    public bool hasMonster = false; // Flag for BFS distance modifiers when a monster occupies this node

    [Header("Corridor Links")]
    public List<RoomConnection> connections = new List<RoomConnection>();

    private void Awake()
    {
        foreach (var conn in connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorObject != null)
            {
                DoorController doorCtrl = conn.localDoor.doorObject.GetComponent<DoorController>();
                if (doorCtrl != null)
                {
                    doorCtrl.currentRoom = this;
                    doorCtrl.isDoorExit = conn.localDoor.isDoorExit;
                }
            }
        }
    }

    /// <summary>
    /// Returns the room's logical center. Prefers the room's own Transform pivot on maps with
    /// per-room pivots, falling back to mesh bounds center for legacy shared-origin maps.
    /// </summary>
    public Vector3 GetLogicalCenter(bool preferTransformPivot)
    {
        if (preferTransformPivot)
            return transform.position;

        Renderer roomRenderer = GetComponent<Renderer>();
        return roomRenderer != null ? roomRenderer.bounds.center : transform.position;
    }

    /// <summary>
    /// Calculates the true physical center of the room based on its nested meshes, 
    /// completely bypassing any inaccurate transform origin values of the parent folder.
    /// </summary>
    public Vector3 GetRoomCenter()
    {
        Vector3 sum = Vector3.zero;
        int count = 0;

        // Calculate the spatial average of all interior structures (e.g., floors, ceilings)
        foreach (Transform child in transform)
        {
            sum += child.position;
            count++;
        }
        return count > 0 ? sum / count : transform.position;
    }

    /// <summary>
    /// Locates the designated physical spawn point for the NavMesh monster.
    /// Falls back to the room's root transform if a specific 'SpawnPoint' object is not found.
    /// </summary>
    public Transform GetRoomCenterTransform()
    {
        Transform explicitSpawnPoint = transform.Find("SpawnPoint");
        return explicitSpawnPoint != null ? explicitSpawnPoint : this.transform;
    }

    /// <summary>
    /// Editor Utility: Automatically establishes internal door configurations based on the scene hierarchy.
    /// Replaces tedious manual drag-and-drop assignments in the Unity Inspector.
    /// </summary>
    [ContextMenu("Auto Setup Doors")]
    public void AutoSetupDoors()
    {
        connections.Clear();

        // Ensure the room exists within a properly structured parent grouping
        if (transform.parent == null) return;

        // 1. Scan for all sibling DoorControllers nested within the same parent folder
        DoorController[] siblingDoors = transform.parent.GetComponentsInChildren<DoorController>();

        foreach (DoorController door in siblingDoors)
        {
            RoomConnection newConn = new RoomConnection();
            newConn.connectionName = door.gameObject.name;

            newConn.localDoor = new DoorInfo();
            newConn.localDoor.doorObject = door.gameObject;

            // 2. Extract the associated TextMeshPro component embedded within the door's children
            newConn.localDoor.doorDistanceText = door.GetComponentInChildren<TextMeshPro>();

            newConn.localDoor.roomInDoor = this.gameObject;

            connections.Add(newConn);
        }

        Debug.Log($"<color=green>SUCCESS: Auto-assigned {connections.Count} sibling doors to {gameObject.name}.</color>");
    }
}