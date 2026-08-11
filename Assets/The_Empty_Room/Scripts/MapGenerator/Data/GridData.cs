using System;
using System.Collections.Generic;

namespace TER.Data
{
    /// <summary>
    /// Represents a rectangular grid of cells.
    /// This class stores all cells and shared wall data.
    /// It does NOT contain any rendering logic.
    /// </summary>
    public class GridData
    {
        //==================================================
        // Grid Size
        //==================================================

        private readonly int gridWidth;
        private readonly int gridHeight;

        public int GridWidth => gridWidth;
        public int GridHeight => gridHeight;

        //==================================================
        // Cells
        //==================================================

        private readonly CellData[,] cells;

        //==================================================
        // Shared Walls
        //==================================================

        /// <summary>
        /// Every wall in this grid.
        /// Each wall exists only once even though
        /// it is referenced by two neighbouring cells.
        /// </summary>
        private readonly List<WallData> walls;

        public IReadOnlyList<WallData> Walls => walls;

        //==================================================
        // Room
        //==================================================

        private readonly List<RoomData> rooms;

        public IReadOnlyList<RoomData> Rooms => rooms;

        //==================================================
        // Constructor
        //==================================================

        public GridData(int width, int height)
        {
            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width));
            }

            if (height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(height));
            }

            gridWidth = width;
            gridHeight = height;

            cells = new CellData[gridWidth, gridHeight];

            walls = new List<WallData>();

            rooms = new List<RoomData>();

            CreateCells();
        }

        //==================================================
        // Cell Creation
        //==================================================

        /// <summary>
        /// Creates every logical cell inside the grid.
        /// </summary>
        private void CreateCells()
        {
            for (int x = 0; x < GridWidth; x++)
            {
                for (int y = 0; y < GridHeight; y++)
                {
                    cells[x, y] = new CellData(x, y);
                }
            }
        }

        //==================================================
        // Cell Access
        //==================================================

        /// <summary>
        /// Returns the cell at the specified position.
        /// The caller must ensure the position is valid.
        /// </summary>
        public CellData GetCell(int x, int y)
        {
            return cells[x, y];
        }

        //==================================================
        // Wall Management
        //==================================================

        /// <summary>
        /// Registers a wall into this grid.
        /// </summary>
        public void AddWall(WallData wall)
        {
            if (wall == null)
            {
                throw new ArgumentNullException(nameof(wall));
            }

            if (walls.Contains(wall))
            {
                return;
            }

            walls.Add(wall);
        }

        /// <summary>
        /// Removes a wall from this grid.
        /// </summary>
        public void RemoveWall(WallData wall)
        {
            if (wall == null)
            {
                return;
            }

            walls.Remove(wall);
        }

        /// <summary>
        /// Removes every registered wall.
        /// </summary>
        public void ClearWalls()
        {
            walls.Clear();
        }

        //==================================================
        // Room Management
        //==================================================
        public void AddRoom(RoomData room)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            if (rooms.Contains(room))
            {
                return;
            }

            rooms.Add(room);
        }

        public void ClearRooms()
        {
            rooms.Clear();
        }
    }
}