using Photon.Pun;
using System.Collections;
using System.Collections.Generic;
using TER.Data;
using TER.Generator;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI.Network
{
    [System.Serializable]
    public struct EnemySpawnConfig_Net
    {
        [Tooltip("Prefab")]
        public string resourcePrefabName;
        public int spawnCount;
    }

    [RequireComponent(typeof(NavMeshSurface))]
    public class EnemySpawner_Net : MonoBehaviourPun
    {
        [Header("System References")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Spawn Configuration")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;

        [Tooltip("Cấu hình quái sinh ra trên mạng")]
        [SerializeField] private List<EnemySpawnConfig_Net> enemiesToSpawn = new List<EnemySpawnConfig_Net>();

        private NavMeshSurface navMeshSurface;

        /*private IEnumerator Start()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();
            if (worldGenerator == null) worldGenerator = FindFirstObjectByType<WorldGenerator>();

            yield return new WaitForEndOfFrame();

            if (worldGenerator != null && worldGenerator.World != null)
            {
                InitializeNavigation();

                if (PhotonNetwork.IsConnected && PhotonNetwork.IsMasterClient)
                {
                    SpawnEnemies(worldGenerator.World);
                }
            }
        }*/

        private IEnumerator Start()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();
            if (worldGenerator == null) worldGenerator = FindFirstObjectByType<WorldGenerator>();

            while (worldGenerator == null || worldGenerator.World == null)
            {
                yield return null;
            }

            yield return new WaitForEndOfFrame();

            InitializeNavigation();

            if (PhotonNetwork.IsConnected && PhotonNetwork.IsMasterClient)
            {
                SpawnEnemies(worldGenerator.World);
            }
        }

        private void InitializeNavigation()
        {
            navMeshSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.BuildNavMesh();
        }

        private void SpawnEnemies(WorldData world)
        {
            List<Vector3> validPositions = GetWalkablePositions(world);
            if (validPositions.Count == 0) return;

            foreach (var config in enemiesToSpawn)
            {
                if (string.IsNullOrEmpty(config.resourcePrefabName)) continue;

                for (int i = 0; i < config.spawnCount; i++)
                {
                    if (validPositions.Count == 0) return;

                    int randomIndex = Random.Range(0, validPositions.Count);
                    Vector3 spawnPosition = validPositions[randomIndex];

                    // QUAN TRỌNG NHẤT: Đẻ quái bằng quyền của Căn phòng (RoomObject)
                    PhotonNetwork.InstantiateRoomObject(config.resourcePrefabName, spawnPosition, Quaternion.identity);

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
                                positions.Add(new Vector3(
                                    cell.CellX * cellSize + halfCell,
                                    floor.FloorIndex * floorHeight,
                                    cell.CellY * cellSize + halfCell
                                ));
                            }
                        }
                    }
                }
            }
            return positions;
        }
    }
}