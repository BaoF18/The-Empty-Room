using System;
using TER.Data;
using TER.Utilities;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Creates extra passages to reduce the
    /// "perfect maze" feeling.
    /// </summary>
    public class LoopGenerator
    {
        private readonly System.Random random;
        private readonly float loopChance;

        public LoopGenerator(int seed, float loopChance = 0.05f)
        {
            random = new System.Random(seed);

            this.loopChance = loopChance;
        }

        public void Generate(GridData grid)
        {
            if (grid == null)
                throw new ArgumentNullException(nameof(grid));

            if (loopChance <= 0f)
                return;

            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    CellData cell = grid.GetCell(x, y);

                    ProcessCell(grid, cell);
                }
            }
        }
        private void ProcessCell(GridData grid, CellData cell)
        {
            if (cell == null)
                return;

            TryRemoveWall(grid, cell, Direction.North);

            TryRemoveWall(grid, cell, Direction.East);
        }

        private void TryRemoveWall( GridData grid, CellData cell, Direction direction)
        {
            CellData neighbour = GridUtility.GetNeighbour(grid, cell, direction);

            //Wall will not delete if exit = false or don't have neighbor
            WallData wall = WallUtility.GetWall(cell, direction);

            if (wall == null)
                return;

            if (!wall.Exists)
                return;

            if (neighbour == null)
            {
                return;
            }
            //Random saller change will not be deleted wall
            if (random.NextDouble() > loopChance)
            {
                return;
            }
            //Delete wall
            WallUtility.RemoveWall(cell, direction);
        }


    }
}