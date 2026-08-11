using System;
using System.Collections.Generic;
using TER.Data; 

namespace TER.Utilities
{
    public static class GridUtility
    {
        // Checking cell position is inside Grid
        public static bool IsInsideGrid(GridData grid, int x, int y)
        {
            return x >= 0 && 
                x < grid.GridWidth && 
                y >= 0 && 
                y < grid.GridHeight;
        }
        // Returns a cell safely.
        public static CellData GetCellSafe(GridData grid, int x, int y)
        {
            if (!IsInsideGrid(grid, x, y))
            {
                return null;
            }
            return grid.GetCell(x, y);
        }
        /// <summary>
        /// Returns the cell at the specified position.
        /// Returns null if the position is outside the grid.
        /// </summary>
        public static CellData GetCellOffset(GridData grid, CellData cell, int offsetX, int offsetY)
            {
                return GetCellSafe(grid, cell.CellX + offsetX, cell.CellY + offsetY);
            }

        public static CellData GetNorth(GridData grid, CellData cell)
        {
            return GetNeighbour(grid, cell, Direction.North);
        }

        public static CellData GetEast(GridData grid, CellData cell)
        {
            return GetNeighbour(grid, cell, Direction.East);
        }

        public static CellData GetSouth(GridData grid, CellData cell)
        {
            return GetNeighbour(grid, cell, Direction.South);
        }

        public static CellData GetWest(GridData grid, CellData cell)
        {
            return GetNeighbour(grid, cell, Direction.West);
        }

        /// <summary>
        /// Returns the four neighbouring cells.
        /// Individual directions will be null if they are outside the grid.
        /// </summary>
        public static Neighbour4 GetNeighbours4(GridData grid, CellData cell)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (cell == null)
            {
                throw new ArgumentNullException(nameof(cell));
            }
            return new Neighbour4(GetNorth(grid, cell),
                                  GetSouth(grid, cell),
                                  GetEast(grid, cell),
                                  GetWest(grid, cell));
        }

        /// <summary>
        /// Returns the neighbouring cell in the specified direction.
        /// Returns null if the neighbour is outside the grid.
        /// </summary>
        public static CellData GetNeighbour(
            GridData grid,
            CellData cell,
            Direction direction)
        {
            (int offsetX, int offsetY) =
                DirectionUtility.GetOffset(direction);

            return GetCellOffset(
                grid,
                cell,
                offsetX,
                offsetY);
        }

    }
}

