using System;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Builder
{
    public class CeilingBuilder : MonoBehaviour
    {
        //==================================================
        // Settings
        //==================================================

        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float floorHeight = 5f;

        //==================================================
        // Build
        //==================================================

        public void Build(
            GridData grid,
            int floorIndex,
            int seed)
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
                        floorIndex,
                        seed
                    );
                }
            }
        }

        //==================================================
        // Build Cell
        //==================================================

        private void BuildCell(
            CellData cell,
            int floorIndex,
            int seed)
        {
            if (cell == null)
                return;

            if (cell.Ceiling == null)
                return;

            //==================================================
            // CREATE DETERMINISTIC RANDOM
            //==================================================

            int cellSeed =
                CalculateCellSeed(
                    seed,
                    floorIndex,
                    cell.CellX,
                    cell.CellY
                );

            System.Random random =
                new System.Random(cellSeed);

            //==================================================
            // SELECT RANDOM PREFAB
            //==================================================

            GameObject prefab =
                cell.Ceiling.GetRandomPrefab(
                    random
                );

            if (prefab == null)
            {
                Debug.LogWarning(
                    "[CEILING BUILD] " +
                    $"No valid ceiling prefab " +
                    $"for Cell=({cell.CellX}," +
                    $"{cell.CellY}) " +
                    $"Floor={floorIndex}."
                );

                return;
            }

            //==================================================
            // INSTANTIATE
            //==================================================

            GameObject ceiling =
                Instantiate(
                    prefab,
                    transform
                );

            if (ceiling == null)
                return;

            //==================================================
            // NAME
            //==================================================

            ceiling.name =
                $"Ceiling_{cell.CellX}_{cell.CellY}" +
                $"_F{floorIndex}";

            //==================================================
            // POSITION
            //==================================================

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

            //==================================================
            // ROTATION
            //==================================================
            //
            // Giữ nguyên rotation được author
            // trên prefab ceiling.
            //
            // Không random rotation ở đây.
            //==================================================

            ceiling.transform.localRotation =
                prefab.transform.localRotation;

            //==================================================
            // SCALE
            //==================================================

            ceiling.transform.localScale =
                prefab.transform.localScale;

            //==================================================
            // DEBUG
            //==================================================

            //Debug.Log(
            //    "[CEILING BUILD] " +
            //    $"Cell=({cell.CellX}," +
            //    $"{cell.CellY}) " +
            //    $"Floor={floorIndex} " +
            //    $"Prefab='{prefab.name}'"
            //);
        }

        //==================================================
        // Calculate Deterministic Cell Seed
        //==================================================

        private int CalculateCellSeed(
            int seed,
            int floorIndex,
            int cellX,
            int cellY)
        {
            unchecked
            {
                int hash = seed;

                hash =
                    hash * 397 +
                    floorIndex;

                hash =
                    hash * 397 +
                    cellX;

                hash =
                    hash * 397 +
                    cellY;

                return hash;
            }
        }
    }
}