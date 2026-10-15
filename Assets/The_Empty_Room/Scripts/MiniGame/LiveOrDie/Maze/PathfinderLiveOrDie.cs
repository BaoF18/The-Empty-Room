using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class PathfinderLiveOrDie : MonoBehaviour
{
    public static Dictionary<RoomNode, int> CalculateDistances(RoomNode startRoom, List<RoomNode> allRooms)
    {
        Dictionary<RoomNode, int> distances = new Dictionary<RoomNode, int>();
        Queue<RoomNode> queue = new Queue<RoomNode>();

        foreach (var room in allRooms)
        {
            distances[room] = -1;
        }

        if (startRoom == null) return distances;

        distances[startRoom] = 0;
        queue.Enqueue(startRoom);

        while (queue.Count > 0)
        {
            RoomNode current = queue.Dequeue();
            int currentDist = distances[current];

            // Duyệt qua danh sách các liên kết qua connections
            foreach (var conn in current.connections)
            {
                // Tìm phòng hàng xóm dựa trên targetRoomId từ danh sách tất cả các phòng trong Scene
                RoomNode neighbor = allRooms.Find(r => r.roomId == conn.targetRoomId);

                if (neighbor != null && distances[neighbor] == -1)
                {
                    distances[neighbor] = currentDist + 1;
                    queue.Enqueue(neighbor);
                }
            }
        }

        return distances;
    }
}