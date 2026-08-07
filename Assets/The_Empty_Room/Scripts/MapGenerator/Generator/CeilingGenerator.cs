using System;
using TER.Data;
using TER.Definitions;

namespace TER.Generator
{
    /// <summary>
    /// Assigns a ceiling definition to every cell.
    /// </summary>
    public class CeilingGenerator
    {
        public void Generate(
            GridData grid,
            CeilingDefinition ceiling)
        {
            if (grid == null)
                throw new ArgumentNullException(nameof(grid));

            if (ceiling == null)
                throw new ArgumentNullException(nameof(ceiling));

            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    grid.GetCell(x, y).Ceiling = ceiling;
                }
            }
        }
    }
}