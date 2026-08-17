using System;
using System.Collections.Generic;
using TER.Data;
using TER.Utilities;

namespace TER.Generator
{
    /// <summary>
    /// Generates a maze at Room level.
    ///
    /// Rooms are the logical nodes of the maze.
    /// Cells are only used to find the physical wall
    /// connecting two neighbouring rooms.
    /// </summary>
    public class MazeGenerator
    {
        private readonly Random random;

        //==================================================
        // Constructor
        //==================================================

        public MazeGenerator(int seed)
        {
            random = new Random(seed);
        }

        //==================================================
        // Generate
        //==================================================

        public void Generate(GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (grid.Rooms.Count == 0)
            {
                throw new InvalidOperationException(
                    "MazeGenerator requires rooms."
                );
            }

            ClearInternalWalls(grid);

            // Reset room/cell state
            ResetVisited(grid);

            // Start from first room
            RoomData startRoom = grid.Rooms[0];

            GenerateFromRoom(grid, startRoom);
        }

        //==================================================
        // Reset
        //==================================================

        private void ResetVisited(GridData grid)
        {
            foreach (RoomData room in grid.Rooms)
            {
                foreach (CellData cell in room.Cells)
                {
                    cell.Visited = false;
                }
            }
        }

        //==================================================
        // Room DFS
        //==================================================

        private void GenerateFromRoom(
            GridData grid,
            RoomData room)
        {
            MarkRoomVisited(room);

            // Find all neighbouring rooms
            List<RoomConnection> connections =
                FindRoomConnections(grid, room);

            Shuffle(connections);

            foreach (RoomConnection connection in connections)
            {
                RoomData neighbourRoom =
                    connection.Room;

                if (IsRoomVisited(neighbourRoom))
                {
                    continue;
                }

                // Open the physical wall between rooms
                WallUtility.RemoveWall(
                    connection.Cell,
                    connection.Direction
                );

                // Continue DFS from the neighbouring room
                GenerateFromRoom(
                    grid,
                    neighbourRoom
                );
            }
        }

        //==================================================
        // Find Room Connections
        //==================================================

        private List<RoomConnection> FindRoomConnections(
            GridData grid,
            RoomData room)
        {
            List<RoomConnection> connections =
                new List<RoomConnection>();

            foreach (CellData cell in room.Cells)
            {
                AddConnection(
                    grid,
                    cell,
                    Direction.North,
                    room,
                    connections
                );

                AddConnection(
                    grid,
                    cell,
                    Direction.East,
                    room,
                    connections
                );

                AddConnection(
                    grid,
                    cell,
                    Direction.South,
                    room,
                    connections
                );

                AddConnection(
                    grid,
                    cell,
                    Direction.West,
                    room,
                    connections
                );
            }

            return connections;
        }

        //==================================================
        // Add Connection
        //==================================================

        private void AddConnection(
            GridData grid,
            CellData cell,
            Direction direction,
            RoomData currentRoom,
            List<RoomConnection> connections)
        {
            CellData neighbour =
                GridUtility.GetNeighbour(
                    grid,
                    cell,
                    direction
                );

            if (neighbour == null)
            {
                return;
            }

            // Same room = internal wall.
            // It is NOT a room-to-room maze connection.
            if (neighbour.RoomId == currentRoom.RoomId)
            {
                return;
            }

            RoomData neighbourRoom =
                FindRoomById(
                    grid,
                    neighbour.RoomId
                );

            if (neighbourRoom == null)
            {
                return;
            }

            connections.Add(
                new RoomConnection(
                    neighbourRoom,
                    cell,
                    direction
                )
            );
        }

        //==================================================
        // Find Room
        //==================================================

        private RoomData FindRoomById(
            GridData grid,
            int roomId)
        {
            foreach (RoomData room in grid.Rooms)
            {
                if (room.RoomId == roomId)
                {
                    return room;
                }
            }

            return null;
        }

        //==================================================
        // Room Visited
        //==================================================

        private bool IsRoomVisited(
            RoomData room)
        {
            foreach (CellData cell in room.Cells)
            {
                if (cell.Visited)
                {
                    return true;
                }
            }

            return false;
        }

        private void MarkRoomVisited(
            RoomData room)
        {
            foreach (CellData cell in room.Cells)
            {
                cell.Visited = true;
            }
        }

        //==================================================
        // Shuffle
        //==================================================

        private void Shuffle<T>(
            IList<T> list)
        {
            for (
                int i = list.Count - 1;
                i > 0;
                i--)
            {
                int j = random.Next(i + 1);

                T temp = list[i];

                list[i] = list[j];
                list[j] = temp;
            }
        }

        //==================================================
        // Room Connection
        //==================================================

        private class RoomConnection
        {
            public RoomData Room { get; }

            public CellData Cell { get; }

            public Direction Direction { get; }

            public RoomConnection(
                RoomData room,
                CellData cell,
                Direction direction)
            {
                Room = room;
                Cell = cell;
                Direction = direction;
            }
        }
        //==================================================
        // Clear Internal Walls
        //==================================================
        private void ClearInternalWalls(GridData grid)
        {
            foreach (RoomData room in grid.Rooms)
            {
                foreach (CellData cell in room.Cells)
                {
                    ClearInternalWall(
                        grid,
                        cell,
                        Direction.North,
                        room
                    );

                    ClearInternalWall(
                        grid,
                        cell,
                        Direction.East,
                        room
                    );
                }
            }
        }
        private void ClearInternalWall(
            GridData grid,
            CellData cell,
            Direction direction,
            RoomData room)
        {
            CellData neighbour =
                GridUtility.GetNeighbour(
                    grid,
                    cell,
                    direction
                );

            if (neighbour == null)
            {
                return;
            }

            // 2 cells in 1 room
            if (neighbour.RoomId != room.RoomId)
            {
                return;
            }

            WallData wall =
                WallUtility.GetWall(
                    cell,
                    direction
                );

            if (wall == null)
            {
                return;
            }

            wall.Exists = false;
        }
    }
}