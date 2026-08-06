using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    public class CeilingBuilder : MonoBehaviour
    {
        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float ceilingHeight = 5f;

        public void Build(GridData grid)
        {
            for (int y = 0; y < grid.GridHeight; y++)
            {
                for (int x = 0; x < grid.GridWidth; x++)
                {
                    BuildCell(grid.GetCell(x, y));
                }
            }
        }

        private void BuildCell(CellData cell)
        {
            if (cell == null)
                return;

            if (cell.Ceiling == null)
                return;

            if (cell.Ceiling.Prefab == null)
            {
                Debug.LogWarning( $"Ceiling '{cell.Ceiling.Id}' has no prefab.");
                return;
            }

            GameObject ceiling = Instantiate( cell.Ceiling.Prefab, transform);

            ceiling.name = $"Ceiling_{cell.CellX}_{cell.CellY}";

            ceiling.transform.localPosition = new Vector3(cell.CellX * cellSize, ceilingHeight, cell.CellY * cellSize);

            ceiling.transform.localRotation = cell.Ceiling.Prefab.transform.localRotation;

            ceiling.transform.localScale = cell.Ceiling.Prefab.transform.localScale;
        }
    }
}