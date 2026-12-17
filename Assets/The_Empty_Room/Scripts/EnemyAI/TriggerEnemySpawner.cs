using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;
using TER.Generator;
using TER.Data;

namespace TER.EnemyAI
{
    [RequireComponent(typeof(NavMeshSurface))]
    [RequireComponent(typeof(Collider))]
    public class TriggerEnemySpawner : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Trigger Settings")]
        [SerializeField] private string playerTag = "Player";

        [Header("Spawn Configuration")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;

        [Tooltip("Enemy Config")]
        [SerializeField] private List<EnemySpawnConfig> enemiesToSpawn = new List<EnemySpawnConfig>();

        private NavMeshSurface navMeshSurface;
        private bool isWorldReady = false;
        private bool hasTriggered = false;
        private bool hasSpawned = false;

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private IEnumerator Start()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();

            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            if (worldGenerator == null)
            {
                worldGenerator = FindObjectOfType<WorldGenerator>();
            }

            while (worldGenerator == null || worldGenerator.World == null)
            {
                yield return null;
            }

            yield return new WaitForEndOfFrame();

            InitializeNavigation();
            isWorldReady = true;

            // Nếu Player đã lỡ bước vào trigger trước khi map build xong thì spawn luôn
            if (hasTriggered && !hasSpawned)
            {
                hasSpawned = true;
                SpawnEnemies(worldGenerator.World);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered) return;
            if (!other.CompareTag(playerTag) && !other.transform.root.CompareTag(playerTag)) return;

            hasTriggered = true;

            if (isWorldReady && !hasSpawned)
            {
                hasSpawned = true;
                SpawnEnemies(worldGenerator.World);
            }
        }

        private void InitializeNavigation()
        {
            navMeshSurface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.layerMask = LayerMask.GetMask("Ground", "Wall", "Default", "Wardrobes");
            navMeshSurface.BuildNavMesh();
            DisableRedundantOverlappingSurfaces();
        }

        /// <summary>
        /// Removes duplicate local room NavMeshSurfaces (such as UraniaRoomNavMesh) once the unified
        /// world NavMesh is built so overlapping NavMesh islands cannot cause PathPartial stalls.
        /// </summary>
        private void DisableRedundantOverlappingSurfaces()
        {
            NavMeshSurface[] allSurfaces = FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
            for (int i = 0; i < allSurfaces.Length; i++)
            {
                NavMeshSurface otherSurface = allSurfaces[i];
                if (otherSurface == null || otherSurface == navMeshSurface)
                    continue;

                if (otherSurface.agentTypeID != navMeshSurface.agentTypeID)
                    continue;

                otherSurface.RemoveData();
                otherSurface.enabled = false;
            }
        }

        private void SpawnEnemies(WorldData world)
        {
            if (enemiesToSpawn == null || enemiesToSpawn.Count == 0)
            {
                Debug.LogWarning("[TriggerEnemySpawner] No enemies configured to spawn.");
                return;
            }

            List<Vector3> validPositions = GetWalkablePositions(world);

            if (validPositions.Count == 0)
            {
                Debug.LogWarning("[TriggerEnemySpawner] No walkable positions found for spawning.");
                return;
            }

            foreach (var config in enemiesToSpawn)
            {
                if (config.enemyPrefab == null)
                {
                    Debug.LogWarning($"[TriggerEnemySpawner] Prefab is missing for {config.enemyName}. Skipping...");
                    continue;
                }

                for (int i = 0; i < config.spawnCount; i++)
                {
                    if (validPositions.Count == 0)
                    {
                        Debug.LogWarning("[TriggerEnemySpawner] Ran out of walkable positions. Stopping spawn.");
                        return;
                    }

                    int randomIndex = Random.Range(0, validPositions.Count);
                    Vector3 spawnPosition = validPositions[randomIndex];

                    Instantiate(config.enemyPrefab, spawnPosition, Quaternion.identity, transform);

                    validPositions.RemoveAt(randomIndex);
                }
            }
        }

        private List<Vector3> GetWalkablePositions(WorldData world)
        {
            List<Vector3> positions = new List<Vector3>();
            float halfCell = cellSize * 0.5f;

            foreach (FloorData floor in world.Floors)
            {
                if (floor.Chunks == null) continue;

                foreach (ChunkData chunk in floor.Chunks)
                {
                    if (chunk.Grid == null) continue;

                    for (int x = 0; x < chunk.Grid.GridWidth; x++)
                    {
                        for (int y = 0; y < chunk.Grid.GridHeight; y++)
                        {
                            CellData cell = chunk.Grid.GetCell(x, y);

                            if (cell != null && cell.Floor != null && cell.Floor.Walkable)
                            {
                                Vector3 cellPosition = new Vector3(
                                    cell.CellX * cellSize + halfCell,
                                    floor.FloorIndex * floorHeight,
                                    cell.CellY * cellSize + halfCell
                                );

                                positions.Add(cellPosition);
                            }
                        }
                    }
                }
            }

            return positions;
        }
    }
}
