using System;
using System.Collections.Generic;
using TER.Data;
using TER.Utilities;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Generates a perfect maze by removing walls.
    /// </summary>
    public class MazeGenerator
    {
        private readonly System.Random random;

        public MazeGenerator(int seed)
        {
            random = new System.Random(seed);
        }

        public void Generate(GridData grid)
        {
            if (grid == null)
                throw new ArgumentNullException(nameof(grid));

            ResetVisited(grid);

            CellData start = grid.GetCell(0, 0);

            GenerateFrom(grid, start);

        }

        private void ResetVisited(GridData grid)
        {
            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    grid.GetCell(x, y).Visited = false;
                }
            }
        }

        private void GenerateFrom(GridData grid, CellData cell)
        {
            cell.Visited = true;

            List<Direction> directions =
                new List<Direction>(DirectionUtility.GetAllDirections());

            Shuffle(directions);

            foreach (Direction direction in directions)
            {
                CellData neighbour =
                    GridUtility.GetNeighbour(grid, cell, direction);

                if (neighbour == null)
                    continue;

                if (neighbour.Visited)
                    continue;

                WallUtility.RemoveWall(cell, direction);

                GenerateFrom(grid, neighbour);
            }
        }


        private void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);

                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }
    }
}