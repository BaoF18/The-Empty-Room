using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using TER.Generator;
using TER.Data;

namespace TER.EnemyAI
{
    [System.Serializable]
    public struct EnemySpawnConfig
    {
        public string enemyName;
        public GameObject enemyPrefab;
        public int spawnCount;
    }

    [RequireComponent(typeof(NavMeshSurface))]
    public class EnemySpawner : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Spawn Configuration")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;

        [Tooltip("Minimum horizontal distance from the player on the same floor when spawning enemies.")]
        [Min(0f)]
        [SerializeField] private float minDistanceFromPlayer = 20f;

        [Tooltip("Require candidate spawn positions to exist on a baked NavMesh surface (excludes Not Walkable areas such as elevator cabins).")]
        [SerializeField] private bool requireBakedNavMesh = true;

        [Tooltip("Search radius for NavMesh.SamplePosition around each walkable cell center.")]
        [Min(0.1f)]
        [SerializeField] private float navSampleRadius = 1.5f;

        [Tooltip("Enemy Config")]
        [SerializeField] private List<EnemySpawnConfig> enemiesToSpawn = new List<EnemySpawnConfig>();

        private NavMeshSurface navMeshSurface;

        /*
        private IEnumerator Start()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();

            if (worldGenerator == null)
            {
                worldGenerator = FindObjectOfType<WorldGenerator>();
            }

            yield return new WaitForEndOfFrame();

            if (worldGenerator != null && worldGenerator.World != null)
            {
                InitializeNavigation();
                SpawnEnemies(worldGenerator.World);
            }
            else
            {
                Debug.LogError("[EnemySpawner] WorldData is null or WorldGenerator not found.");
            }
        }*/

        private IEnumerator Start()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();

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
            SpawnEnemies(worldGenerator.World);
        }

        private void InitializeNavigation()
        {
            navMeshSurface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.layerMask = LayerMask.GetMask("Ground", "Wall", "Default", "Wardrobes");
            navMeshSurface.BuildNavMesh();
        }

        private void SpawnEnemies(WorldData world)
        {
            if (enemiesToSpawn == null || enemiesToSpawn.Count == 0)
            {
                Debug.LogWarning("[EnemySpawner] No enemies configured to spawn.");
                return;
            }

            List<Vector3> validPositions = GetWalkablePositions(world, out List<Vector3> fallbackPositions);

            if (validPositions.Count == 0 && fallbackPositions.Count == 0)
            {
                Debug.LogWarning("[EnemySpawner] No walkable positions found for spawning.");
                return;
            }

            foreach (var config in enemiesToSpawn)
            {
                if (config.enemyPrefab == null)
                {
                    Debug.LogWarning($"[EnemySpawner] Prefab is missing for {config.enemyName}. Skipping...");
                    continue;
                }

                for (int i = 0; i < config.spawnCount; i++)
                {
                    List<Vector3> pool = validPositions.Count > 0 ? validPositions : fallbackPositions;
                    if (pool.Count == 0)
                    {
                        Debug.LogWarning("[EnemySpawner] Ran out of walkable positions. Stopping spawn.");
                        return;
                    }

                    int randomIndex = Random.Range(0, pool.Count);
                    Vector3 spawnPosition = pool[randomIndex];

                    Instantiate(config.enemyPrefab, spawnPosition, Quaternion.identity, transform);

                    pool.RemoveAt(randomIndex);
                }
            }
        }

        private List<Vector3> GetWalkablePositions(WorldData world, out List<Vector3> fallbackPositions)
        {
            List<Vector3> safePositions = new List<Vector3>();
            fallbackPositions = new List<Vector3>();
            float halfCell = cellSize * 0.5f;
            float minDistSqr = minDistanceFromPlayer * minDistanceFromPlayer;
            float maxYDelta = Mathf.Max(0.5f, floorHeight * 0.45f);

            bool hasPlayerPos = TryGetPlayerPosition(out Vector3 playerPos);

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

                                Vector3 resolvedPosition = cellPosition;
                                if (requireBakedNavMesh)
                                {
                                    // Skip cells without a baked NavMesh surface (e.g. inside Not Walkable elevator cabins).
                                    if (!NavMesh.SamplePosition(cellPosition, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
                                        continue;

                                    if (Mathf.Abs(hit.position.y - cellPosition.y) > maxYDelta)
                                        continue;

                                    resolvedPosition = hit.position;
                                }

                                bool tooCloseToPlayer = false;
                                if (hasPlayerPos && minDistanceFromPlayer > 0f && Mathf.Abs(resolvedPosition.y - playerPos.y) <= maxYDelta)
                                {
                                    float dx = resolvedPosition.x - playerPos.x;
                                    float dz = resolvedPosition.z - playerPos.z;
                                    tooCloseToPlayer = (dx * dx + dz * dz) < minDistSqr;
                                }

                                if (tooCloseToPlayer)
                                {
                                    fallbackPositions.Add(resolvedPosition);
                                }
                                else
                                {
                                    safePositions.Add(resolvedPosition);
                                }
                            }
                        }
                    }
                }
            }

            return safePositions;
        }

        private static bool TryGetPlayerPosition(out Vector3 playerPos)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                playerPos = player.transform.position;
                return true;
            }

            playerPos = Vector3.zero;
            return false;
        }
    }
}
