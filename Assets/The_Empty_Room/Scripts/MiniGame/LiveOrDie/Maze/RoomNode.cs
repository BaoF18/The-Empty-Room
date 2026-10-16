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

    // Cache the resolved room for lightning-fast BFS traversal O(1)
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
    // Stores the mathematical axial coordinate (Q, R)
    public Vector2Int gridCoordinate;
    public bool isExitRoom = false;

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
    /// Editor utility: Automatically scans and assigns physical doors within a 30m radius to this room.
    /// Eliminates the need for manual drag-and-drop configuration in the Inspector.
    /// </summary>
    [ContextMenu("Auto Setup Doors")]
    public void AutoSetupDoors()
    {
        // 1. Clear existing configurations to prevent duplication
        connections.Clear();

        // 2. Fetch all door controllers across the entire scene hierarchy
        DoorController[] allDoors = FindObjectsByType<DoorController>(FindObjectsSortMode.None);

        // Adjust this radius based on the actual scale of your 3D models
        float searchRadius = 30f;

        foreach (DoorController door in allDoors)
        {
            // 3. Register the door if it falls within the spatial radius of this room's center
            if (Vector3.Distance(door.transform.position, this.transform.position) <= searchRadius)
            {
                RoomConnection newConn = new RoomConnection();
                newConn.connectionName = "Auto-Scanned Door";

                newConn.localDoor = new DoorInfo();
                newConn.localDoor.doorObject = door.gameObject;

                // Automatically extract the TextMeshPro component from the door's children
                newConn.localDoor.doorDistanceText = door.GetComponentInChildren<TextMeshPro>();

                // Assign this room as the parent context for the door
                newConn.localDoor.roomInDoor = this.gameObject;

                connections.Add(newConn);
            }
        }

        Debug.Log($"<color=green>SUCCESS: Auto-assigned {connections.Count} doors to {gameObject.name}.</color>");
    }
}
