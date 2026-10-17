using System.Collections.Generic;
using UnityEngine;

public class PathfinderLiveOrDie : MonoBehaviour
{
    /// <summary>
    /// Calculates the shortest path distances to the EXIT rooms utilizing a Multi-Source BFS algorithm.
    /// Distance data flows retrospectively from all designated Exits back to the maze interior.
    /// </summary>
    public static Dictionary<RoomNode, int> CalculateDistancesFromExits(List<RoomNode> allRooms)
    {
        Dictionary<RoomNode, int> distances = new Dictionary<RoomNode, int>();
        Queue<RoomNode> queue = new Queue<RoomNode>();

        // 1. Enqueue all designated Exit rooms as BFS origins (Distance = 0)
        foreach (var room in allRooms)
        {
            if (room.isExitRoom)
            {
                distances[room] = 0;
                queue.Enqueue(room);
            }
            else
            {
                distances[room] = -1; // -1 indicates an unvisited or unreachable room
            }
        }

        // 2. Propagate distances backwards from Exits throughout the interconnected rooms
        while (queue.Count > 0)
        {
            RoomNode current = queue.Dequeue();
            int currentDist = distances[current];

            foreach (var conn in current.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();

                    // Exclude paths dynamically sealed by game mechanics (e.g., Josephus protocol)
                    if (dc != null && dc.isLocked)
                    {
                        continue;
                    }
                }

                RoomNode neighborRoom = conn.connectedRoom;
                if (neighborRoom != null)
                {
                    if (!distances.ContainsKey(neighborRoom)) distances[neighborRoom] = -1;

                    if (distances[neighborRoom] == -1)
                    {
                        distances[neighborRoom] = currentDist + 1;
                        queue.Enqueue(neighborRoom);
                    }
                }
            }
        }

        return distances;
    }
}