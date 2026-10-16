using UnityEngine;
using System.Collections.Generic;
using TMPro;

[System.Serializable]
public class DoorInfo
{
    public string doorName;
    public GameObject doorObject;
    public TextMeshPro doorDistanceText;
    public GameObject roomInDoor;        // GameObject đại diện cho phòng chứa cửa này
    public bool isExitRoom = false;      // Đánh dấu phòng này có phải là phòng Exit không
    public float openRotationAngle = 90f;
    public bool isDoorExit = false;
}

[System.Serializable]
public class RoomConnection
{
    [Header("Thông tin hành lang")]
    public string connectionName;

    [Header("Cửa đôi đối xứng qua hành lang")]
    public DoorInfo localDoor;
    public DoorInfo neighborDoor;

    [Header("Quái vật tại nhánh này (Tùy chọn)")]
    public GameObject monsterPrefab;
    public Transform monsterSpawnPoint;
}

public class RoomNode : MonoBehaviour
{
    [Header("Room Identifiers")]
    public int roomId;

    [Header("Danh sách liên kết hành lang")]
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

    // Tự động tạo liên kết ngược hai chiều
    public void ResolveNeighbors(List<RoomNode> allRoomsInScene)
    {
        foreach (var conn in connections)
        {
            if (conn.neighborDoor != null && conn.neighborDoor.roomInDoor != null)
            {
                // Tìm xem phòng hàng xóm (nằm ở roomInDoor của neighborDoor) thuộc RoomNode nào trong scene
                RoomNode neighborRoomNode = null;
                foreach (var room in allRoomsInScene)
                {
                    foreach (var c in room.connections)
                    {
                        if (c.localDoor != null && c.localDoor.roomInDoor == conn.neighborDoor.roomInDoor)
                        {
                            neighborRoomNode = room;
                            break;
                        }
                    }
                    if (neighborRoomNode != null) break;
                }

                if (neighborRoomNode != null && neighborRoomNode != this)
                {
                    bool hasReverse = false;
                    foreach (var revConn in neighborRoomNode.connections)
                    {
                        if (revConn.localDoor != null && revConn.localDoor.doorObject == conn.neighborDoor.doorObject)
                        {
                            hasReverse = true;
                            break;
                        }
                    }

                    if (!hasReverse)
                    {
                        RoomConnection autoRev = new RoomConnection
                        {
                            connectionName = $"Auto-Link back from Room {roomId}",
                            localDoor = conn.neighborDoor,
                            neighborDoor = conn.localDoor,
                            monsterPrefab = conn.monsterPrefab,
                            monsterSpawnPoint = conn.monsterSpawnPoint
                        };
                        neighborRoomNode.connections.Add(autoRev);
                    }
                }
            }
        }
    }
}