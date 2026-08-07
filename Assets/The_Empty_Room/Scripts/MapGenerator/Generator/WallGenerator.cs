using System;
using TER.Data;
using TER.Definitions;
using TER.Utilities;

namespace TER.Generator
{
    /// <summary>
    /// Generates every shared wall inside a grid.
    /// This class only creates WallData.
    /// It does NOT spawn GameObjects.
    /// </summary>
    public class WallGenerator
    {
        private readonly WallDefinition defaultWall;


        public WallGenerator (WallDefinition wall)
        {
            defaultWall = wall;
        }

        /// <summary>
        /// Generates every wall in the grid.
        /// </summary>
        public void Generate(GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    CellData cell = grid.GetCell(x, y);

                    BuildCellWalls(grid, cell);
                }
            }
        }

        /// <summary>
        /// Generates the required walls for one cell.
        /// Only North and East are processed to avoid duplicates.
        /// </summary>
        private void BuildCellWalls(GridData grid, CellData cell)
        {
            BuildDirection(grid, cell, Direction.North);
            BuildDirection(grid, cell, Direction.East);
        }

        /// <summary>
        /// Generates one wall in the specified direction if needed.
        /// </summary>
        private void BuildDirection(GridData grid, CellData cell, Direction direction)
        {
            CellData neighbour = GridUtility.GetNeighbour(grid, cell, direction);
            WallData wall;
            // Outside world -> outer wall
            if (neighbour == null)
            {
                wall = WallUtility.CreateWall(grid, cell, null, direction);
                wall.Definition = defaultWall;
                return;
            }
            else
            {
                // Different room -> separating wall
                //if (cell.RoomId != neighbour.RoomId)
                //{
                wall = WallUtility.CreateWall(grid, cell, neighbour, direction);
                wall.Definition = defaultWall;
                //}
            }
            wall.Definition = defaultWall;


        }
    }
}