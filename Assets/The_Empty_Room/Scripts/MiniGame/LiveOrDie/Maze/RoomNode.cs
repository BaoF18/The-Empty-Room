using UnityEngine;
using System.Collections.Generic;

[System.Serializable]
public class DoorInfo
{
    public string doorName;              // Tên hoặc hướng cửa (ví dụ: Cửa Bắc, Cửa Nam...)
    public GameObject doorObject;        // GameObject của cửa
    public Canvas doorCanvasScreen;      // Màn hình UI hiển thị khoảng cách BFS tại cửa này
    public float openRotationAngle = 90f; // Góc xoay khi mở cửa
    public bool isDoorExit = false;      // Có phải là cửa Exit dẫn ra ngoài không?
}

[System.Serializable]
public class RoomConnection
{
    [Header("Thông tin hành lang & Phòng bên kia")]
    public string connectionName;        // Tên mô tả (Ví dụ: Hành lang sang phòng 2)
    public int targetRoomId;             // ID của phòng hàng xóm ở phía bên kia cửa

    [Header("Cửa đôi đối xứng qua hành lang")]
    public DoorInfo localDoor;           // Cửa thuộc về phòng hiện tại này
    public DoorInfo neighborDoor;        // Cửa thuộc về phòng hàng xóm (phía bên kia hành lang)

    [Header("Quái vật tại nhánh này (Tùy chọn)")]
    public GameObject monsterPrefab;
    public Transform monsterSpawnPoint;  // Có thể null nếu là cửa exit
}

public class RoomNode : MonoBehaviour
{
    [Header("Room Identifiers")]
    public int roomId;
    public bool isRoomExit = false;      // Phòng này có thuộc lớp ngoài cùng (phòng Exit) không?

    [Header("Danh sách liên kết hành lang")]
    public List<RoomConnection> connections = new List<RoomConnection>();

    [HideInInspector] public Dictionary<int, RoomNode> resolvedNeighbors = new Dictionary<int, RoomNode>();

    private void Awake()
    {
        // Khởi tạo liên kết cửa cho phòng hiện tại
        foreach (var conn in connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorObject != null)
            {
                DoorController doorCtrl = conn.localDoor.doorObject.GetComponent<DoorController>();
                if (doorCtrl != null)
                {
                    doorCtrl.currentRoom = this;
                    doorCtrl.targetRoomId = conn.targetRoomId; // Truyền ID phòng đích sang DoorController
                    doorCtrl.isDoorExit = conn.localDoor.isDoorExit;
                }
            }
        }
    }

    // Hàm gọi sau khi toàn bộ các phòng trong Scene đã khởi tạo xong để map RoomNode từ ID
    public void ResolveNeighbors(List<RoomNode> allRoomsInScene)
    {
        resolvedNeighbors.Clear();
        foreach (var conn in connections)
        {
            // Tìm RoomNode tương ứng với targetRoomId trong Scene
            RoomNode foundNeighbor = allRoomsInScene.Find(r => r.roomId == conn.targetRoomId);
            if (foundNeighbor != null && !resolvedNeighbors.ContainsKey(conn.targetRoomId))
            {
                resolvedNeighbors.Add(conn.targetRoomId, foundNeighbor);

                // TỰ ĐỘNG TẠO LIÊN KẾT NGƯỢC (Bidirectional) nếu phòng hàng xóm chưa có kết nối về phòng này
                bool hasReverse = false;
                foreach (var revConn in foundNeighbor.connections)
                {
                    if (revConn.targetRoomId == this.roomId)
                    {
                        hasReverse = true;
                        break;
                    }
                }

                if (!hasReverse)
                {
                    RoomConnection autoRev = new RoomConnection
                    {
                        connectionName = $"Auto-Link back to Room {roomId}",
                        targetRoomId = this.roomId,
                        localDoor = conn.neighborDoor,    // Đổi chỗ: Cửa hàng xóm thành local
                        neighborDoor = conn.localDoor,    // Đổi chỗ: Cửa local thành hàng xóm
                        monsterPrefab = conn.monsterPrefab,
                        monsterSpawnPoint = conn.monsterSpawnPoint
                    };
                    foundNeighbor.connections.Add(autoRev);
                    foundNeighbor.resolvedNeighbors[this.roomId] = this;
                }
            }
        }
    }
}