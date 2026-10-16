using System.Collections.Generic;
using UnityEngine;

public class PathfinderLiveOrDie : MonoBehaviour
{
    /// <summary>
    /// Calculates the shortest path distances from the start room to all other rooms using Multi-target BFS.
    /// Operates in O(V + E) time complexity by utilizing cached graph connections.
    /// </summary>
    public static Dictionary<RoomNode, int> CalculateDistances(RoomNode startRoom, List<RoomNode> allRooms)
    {
        Dictionary<RoomNode, int> distances = new Dictionary<RoomNode, int>();
        Queue<RoomNode> queue = new Queue<RoomNode>();

        // Initialize all distances to -1 (unreachable)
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

            foreach (var conn in current.connections)
            {
                // 1. Check if the door is physically locked by the Josephus algorithm
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
                    if (dc != null && dc.isLocked)
                    {
                        continue; // Path is blocked, skip this neighbor
                    }
                }

                // 2. Traverse to the cached neighbor room
                RoomNode neighborRoom = conn.connectedRoom;

                if (neighborRoom != null)
                {
                    // Fail-safe check in case initialization missed a reference
                    if (!distances.ContainsKey(neighborRoom))
                    {
                        distances[neighborRoom] = -1;
                    }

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