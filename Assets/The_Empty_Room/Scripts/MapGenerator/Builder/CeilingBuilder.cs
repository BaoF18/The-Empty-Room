using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    public class CeilingBuilder : MonoBehaviour
    {
        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float floorHeight = 5f;

        public void Build(
            GridData grid,
            int floorIndex)
        {
            if (grid == null)
                return;

            for (int y = 0;
                 y < grid.GridHeight;
                 y++)
            {
                for (int x = 0;
                 x < grid.GridWidth;
                 x++)
                {
                    BuildCell(
                        grid.GetCell(x, y),
                        floorIndex
                    );
                }
            }
        }

        private void BuildCell(
            CellData cell,
            int floorIndex)
        {
            if (cell == null)
                return;

            if (cell.Ceiling == null)
                return;

            if (cell.Ceiling.Prefab == null)
            {
                Debug.LogWarning(
                    $"Ceiling '{cell.Ceiling.Id}' " +
                    $"has no prefab."
                );

                return;
            }

            GameObject ceiling =
                Instantiate(
                    cell.Ceiling.Prefab,
                    transform
                );

            ceiling.name =
                $"Ceiling_{cell.CellX}_{cell.CellY}" +
                $"_F{floorIndex}";

            float halfCell =
                cellSize * 0.5f;

            ceiling.transform.localPosition =
                new Vector3(
                    cell.CellX * cellSize +
                    halfCell,

                    floorIndex *
                    floorHeight +
                    floorHeight,

                    cell.CellY * cellSize +
                    halfCell
                );

            ceiling.transform.localRotation =
                cell.Ceiling.Prefab.transform.localRotation;

            ceiling.transform.localScale =
                cell.Ceiling.Prefab.transform.localScale;
        }
    }
}