using System.Collections.Generic;
using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    public class ObjectSpawner : MonoBehaviour
    {
        //==================================================
        // Spawn Settings
        //==================================================

        [Header("Spawn Settings")]

        [SerializeField]
        private GameObject[] spawnObjects;

        [SerializeField]
        private int minAmount = 3;

        [SerializeField]
        private int maxAmount = 8;

        [SerializeField]
        private bool randomRotation = true;

        //==================================================
        // Spawn Area
        //==================================================

        [Header("Spawn Area")]

        [SerializeField]
        private BoxCollider spawnArea;

        //==================================================
        // Surface
        //==================================================

        [Header("Surface")]

        [SerializeField]
        private LayerMask surfaceLayer;

        [SerializeField]
        private float raycastHeight = 10f;

        //==================================================
        // Grid
        //==================================================

        [Header("Grid")]

        [SerializeField]
        private float cellSize = 5f;

        //==================================================
        // Runtime
        //==================================================

        private Transform spawnedParent;

        //==================================================
        // Awake
        //==================================================

        private void Awake()
        {
            spawnedParent = transform;
        }

        //==================================================
        // Spawn
        //==================================================

        public void Spawn()
        {
            if (spawnObjects == null ||
                spawnObjects.Length == 0)
            {
                Debug.LogWarning(
                    "ObjectSpawner: Spawn Objects is empty."
                );

                return;
            }

            if (spawnArea == null)
            {
                Debug.LogWarning(
                    "ObjectSpawner: Spawn Area is not assigned."
                );

                return;
            }

            if (cellSize <= 0f)
            {
                Debug.LogWarning(
                    "ObjectSpawner: Cell Size must be greater than 0."
                );

                return;
            }

            if (maxAmount < minAmount)
            {
                Debug.LogWarning(
                    "ObjectSpawner: Max Amount is smaller than Min Amount."
                );

                return;
            }

            //==================================================
            // Amount
            //==================================================

            int amount =
                Random.Range(
                    minAmount,
                    maxAmount + 1
                );

            //==================================================
            // Find Valid Cells
            //==================================================

            List<Vector2Int> cells =
                GetSpawnCells();

            if (cells.Count == 0)
            {
                Debug.LogWarning(
                    "ObjectSpawner: No valid spawn cells found."
                );

                return;
            }

            // Không thể spawn nhiều hơn số cell.
            amount =
                Mathf.Min(
                    amount,
                    cells.Count
                );

            //==================================================
            // Random Cell Order
            //==================================================

            Shuffle(cells);

            //==================================================
            // Spawn
            //==================================================

            for (
                int i = 0;
                i < amount;
                i++)
            {
                SpawnObjectAtCell(
                    cells[i]
                );
            }

            Debug.Log(
                $"ObjectSpawner: Spawned {amount} object(s)."
            );
        }

        //==================================================
        // Get Spawn Cells
        //==================================================

        private List<Vector2Int> GetSpawnCells()
        {
            List<Vector2Int> cells =
                new List<Vector2Int>();

            Bounds bounds =
                spawnArea.bounds;

            //==================================================
            // Convert World Bounds -> Grid
            //==================================================

            int minX =
                Mathf.FloorToInt(
                    bounds.min.x / cellSize
                );

            int maxX =
                Mathf.FloorToInt(
                    bounds.max.x / cellSize
                );

            int minZ =
                Mathf.FloorToInt(
                    bounds.min.z / cellSize
                );

            int maxZ =
                Mathf.FloorToInt(
                    bounds.max.z / cellSize
                );

            //==================================================
            // Generate Candidate Cells
            //==================================================

            for (
                int x = minX;
                x <= maxX;
                x++)
            {
                for (
                    int z = minZ;
                    z <= maxZ;
                    z++)
                {
                    cells.Add(
                        new Vector2Int(
                            x,
                            z
                        )
                    );
                }
            }

            return cells;
        }

        //==================================================
        // Spawn Object At Cell
        //==================================================

        private void SpawnObjectAtCell(
            Vector2Int cell)
        {
            //==================================================
            // Random Prefab
            //==================================================

            GameObject prefab =
                spawnObjects[
                    Random.Range(
                        0,
                        spawnObjects.Length
                    )
                ];

            if (prefab == null)
                return;

            //==================================================
            // Cell Center
            //==================================================

            float worldX =
                (cell.x + 0.5f) *
                cellSize;

            float worldZ =
                (cell.y + 0.5f) *
                cellSize;

            Vector3 rayStart =
                new Vector3(
                    worldX,
                    spawnArea.bounds.max.y +
                    raycastHeight,
                    worldZ
                );

            //==================================================
            // Raycast
            //==================================================

            if (!Physics.Raycast(
                    rayStart,
                    Vector3.down,
                    out RaycastHit hit,
                    raycastHeight * 2f,
                    surfaceLayer))
            {
                return;
            }

            //==================================================
            // Rotation
            //==================================================

            Quaternion rotation =
                Quaternion.identity;

            if (randomRotation)
            {
                int rotationStep =
                    Random.Range(
                        0,
                        2
                    );

                float angle =
                    rotationStep * 180f;

                rotation =
                    Quaternion.Euler(
                        0f,
                        angle,
                        0f
                    );
            }

            //==================================================
            // Instantiate
            //==================================================

            Instantiate(
                prefab,
                hit.point,
                rotation,
                spawnedParent
            );
        }

        //==================================================
        // Shuffle
        //==================================================

        private void Shuffle<T>(
            IList<T> list)
        {
            for (
                int i = list.Count - 1;
                i > 0;
                i--)
            {
                int j =
                    Random.Range(
                        0,
                        i + 1
                    );

                T temp =
                    list[i];

                list[i] =
                    list[j];

                list[j] =
                    temp;
            }
        }
    }
}