using System;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Assigns a FloorDefinition to every cell.
    /// This class only modifies data.
    /// It does NOT instantiate GameObjects.
    /// </summary>
    public class FloorGenerator
    {
        /// <summary>
        /// Assign the specified floor to every cell.
        /// </summary>
        public void Generate(GridData grid, FloorDefinition floor)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (floor == null)
            {
                throw new ArgumentNullException(nameof(floor));
            }

            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    CellData cell = grid.GetCell(x, y);

                    cell.Floor = floor;
                }
            }
        }
    }
}