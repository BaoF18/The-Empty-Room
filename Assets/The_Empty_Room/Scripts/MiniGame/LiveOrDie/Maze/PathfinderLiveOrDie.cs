using System.Collections.Generic;
using UnityEngine;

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

            foreach (var conn in current.connections)
            {
                if (conn.neighborDoor != null && conn.neighborDoor.roomInDoor != null)
                {
                    // Tìm RoomNode sở hữu roomInDoor của neighborDoor
                    RoomNode neighborRoom = null;
                    foreach (var room in allRooms)
                    {
                        foreach (var c in room.connections)
                        {
                            if (c.localDoor != null && c.localDoor.roomInDoor == conn.neighborDoor.roomInDoor)
                            {
                                neighborRoom = room;
                                break;
                            }
                        }
                        if (neighborRoom != null) break;
                    }

                    if (neighborRoom != null && distances[neighborRoom] == -1)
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