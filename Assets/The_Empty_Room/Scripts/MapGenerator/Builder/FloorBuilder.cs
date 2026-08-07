using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    public class FloorBuilder : MonoBehaviour
    {
        [SerializeField]
        private float cellSize = 5f;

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

            if (cell.Floor == null)
                return;

            if (cell.Floor.Prefab == null)
            {
                Debug.LogWarning( $"Floor '{cell.Floor.Id}' has no prefab.");
                return;
            }

            GameObject floor = Instantiate(cell.Floor.Prefab, transform);
            
            floor.name = $"Floor_{cell.CellX}_{cell.CellY}";

            floor.transform.localPosition = new Vector3(cell.CellX * cellSize, 0f, cell.CellY * cellSize);

            floor.transform.localRotation = cell.Floor.Prefab.transform.localRotation;

            floor.transform.localScale = cell.Floor.Prefab.transform.localScale;
        }
    }
}