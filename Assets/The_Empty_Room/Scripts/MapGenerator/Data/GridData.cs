using System;
using System.Collections.Generic;

namespace TER.Data
{
    public class GridData
    {
        //==================================================
        // Grid Size
        //==================================================

        private readonly int gridWidth;
        private readonly int gridHeight;

        public int GridWidth =>
            gridWidth;

        public int GridHeight =>
            gridHeight;

        //==================================================
        // Cells
        //==================================================

        private readonly CellData[,] cells;

        //==================================================
        // Walls
        //==================================================

        private readonly List<WallData> walls;

        public IReadOnlyList<WallData> Walls =>
            walls;

        //==================================================
        // Rooms
        //==================================================

        private readonly List<RoomData> rooms;

        public IReadOnlyList<RoomData> Rooms =>
            rooms;

        //==================================================
        // Constructor
        //==================================================

        public GridData(
            int width,
            int height)
        {
            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(width));
            }

            if (height <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(height));
            }

            gridWidth = width;
            gridHeight = height;

            cells =
                new CellData[
                    gridWidth,
                    gridHeight];

            walls =
                new List<WallData>();

            rooms =
                new List<RoomData>();

            CreateCells();
        }

        //==================================================
        // Create Cells
        //==================================================

        private void CreateCells()
        {
            for (int x = 0; x < GridWidth; x++)
            {
                for (int y = 0; y < GridHeight; y++)
                {
                    cells[x, y] =
                        new CellData(x, y);
                }
            }
        }

        //==================================================
        // Cell Access
        //==================================================

        public CellData GetCell(
            int x,
            int y)
        {
            return cells[x, y];
        }

        public bool IsInside(
            int x,
            int y)
        {
            return
                x >= 0 &&
                x < GridWidth &&
                y >= 0 &&
                y < GridHeight;
        }

        //==================================================
        // Walls
        //==================================================

        public void AddWall(WallData wall)
        {
            if (wall == null)
            {
                throw new ArgumentNullException(
                    nameof(wall));
            }

            if (walls.Contains(wall))
                return;

            walls.Add(wall);
        }

        public void RemoveWall(
            WallData wall)
        {
            if (wall == null)
                return;

            walls.Remove(wall);
        }

        public void ClearWalls()
        {
            walls.Clear();
        }

        //==================================================
        // Rooms
        //==================================================

        public void AddRoom(
            RoomData room)
        {
            if (room == null)
            {
                throw new ArgumentNullException(
                    nameof(room));
            }

            if (rooms.Contains(room))
                return;

            rooms.Add(room);
        }

        public void ClearRooms()
        {
            rooms.Clear();
        }
    }
}