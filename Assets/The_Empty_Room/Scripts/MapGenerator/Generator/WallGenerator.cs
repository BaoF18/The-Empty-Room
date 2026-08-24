using System;
using TER.Data;
using TER.Utilities;
using TER.Definitions;

namespace TER.Generator
{
    /// <summary>
    /// Generates every wall required by the grid.
    /// Each shared wall is created only once.
    /// </summary>
    public class WallGenerator
    {
        private readonly WallDefinition defaultWall;

        public WallGenerator(WallDefinition wall)
        {
            defaultWall = wall;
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

            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    CellData cell = grid.GetCell(x, y);

                    BuildCellWalls(grid, cell);
                }
            }
        }

        //==================================================
        // Build Cell Walls
        //==================================================

        private void BuildCellWalls(
            GridData grid,
            CellData cell)
        {
            //==================================================
            // North
            //==================================================

            BuildDirection(
                grid,
                cell,
                Direction.North
            );

            //==================================================
            // East
            //==================================================

            BuildDirection(
                grid,
                cell,
                Direction.East
            );

            //==================================================
            // West Boundary
            //==================================================

            if (cell.CellX == 0)
            {
                BuildDirection(
                    grid,
                    cell,
                    Direction.West
                );
            }

            //==================================================
            // South Boundary
            //==================================================

            if (cell.CellY == 0)
            {
                BuildDirection(
                    grid,
                    cell,
                    Direction.South
                );
            }
        }

        //==================================================
        // Build Direction
        //==================================================

        private void BuildDirection(
            GridData grid,
            CellData cell,
            Direction direction)
        {
            CellData neighbour =
                GridUtility.GetNeighbour(
                    grid,
                    cell,
                    direction
                );

            //==================================================
            // Outside Grid
            //==================================================

            if (neighbour == null)
            {
                WallData boundaryWall =
                    WallUtility.CreateWall(
                        grid,
                        cell,
                        null,
                        direction
                    );

                boundaryWall.Definition = defaultWall;

                return;
            }

            //==================================================
            // Inside Grid
            //==================================================

            WallData wall =
                WallUtility.CreateWall(
                    grid,
                    cell,
                    neighbour,
                    direction
                );

            wall.Definition = defaultWall;
        }
    }
}