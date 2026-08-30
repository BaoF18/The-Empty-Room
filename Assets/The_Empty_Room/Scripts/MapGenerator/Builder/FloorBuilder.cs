using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    public class FloorBuilder : MonoBehaviour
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

            if (cell.Floor == null)
                return;

            if (cell.Floor.Prefab == null)
            {
                Debug.LogWarning(
                    $"Floor '{cell.Floor.Id}' " +
                    $"has no prefab."
                );

                return;
            }

            GameObject floor =
                Instantiate(
                    cell.Floor.Prefab,
                    transform
                );

            floor.name =
                $"Floor_{cell.CellX}_{cell.CellY}" +
                $"_F{floorIndex}";

            float halfCell =
                cellSize * 0.5f;

            floor.transform.localPosition =
                new Vector3(
                    cell.CellX * cellSize +
                    halfCell,

                    floorIndex *
                    floorHeight,

                    cell.CellY * cellSize +
                    halfCell
                );

            floor.transform.localRotation =
                cell.Floor.Prefab.transform.localRotation;

            floor.transform.localScale =
                cell.Floor.Prefab.transform.localScale;
        }
    }
}