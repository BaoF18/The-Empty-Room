using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using TER.Generator;
using TER.Data;

namespace TER.Items.Spawning
{
    [System.Serializable]
    public class ItemSpawnConfig
    {
        public GameObject itemPrefab;
        [Tooltip("Số lượng tối thiểu sẽ xuất hiện trên toàn map")]
        public int minCount = 1;
        [Tooltip("Số lượng tối đa sẽ xuất hiện trên toàn map")]
        public int maxCount = 3;
        [Tooltip("Tỉ lệ xuất hiện (0-100)")]
        [Range(0f, 100f)] public float spawnChance = 100f;
    }

    public class MapItemSpawner : MonoBehaviour
    {
        [Header("Cấu hình rải đồ")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;
        [SerializeField] private float itemSpawnHeightOffset = 0.1f;

        [Header("Danh sách Vật phẩm Loot")]
        [SerializeField] private List<ItemSpawnConfig> itemsToSpawn;

        public void SpawnItems(WorldData world, int mapSeed)
        {
            if (itemsToSpawn == null || itemsToSpawn.Count == 0) return;

            // 1. Lưu trạng thái Random gốc
            Random.State previousState = Random.state;

            // 2. Khóa Seed bằng Seed của phòng để các máy đều random ra kết quả y hệt nhau
            Random.InitState(mapSeed + 9999);

            List<Vector3> availablePositions = GetWalkablePositions(world);

            // 3. Trộn ngẫu nhiên danh sách vị trí
            for (int i = 0; i < availablePositions.Count; i++)
            {
                Vector3 temp = availablePositions[i];
                int randomIndex = Random.Range(i, availablePositions.Count);
                availablePositions[i] = availablePositions[randomIndex];
                availablePositions[randomIndex] = temp;
            }

            // 4. Rải từng loại vật phẩm
            bool isNetwork = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool isServer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

            int positionIndex = 0;
            foreach (var config in itemsToSpawn)
            {
                if (config.itemPrefab == null) continue;

                var netObjPrefab = config.itemPrefab.GetComponent<NetworkObject>();
                bool hasNetObj = netObjPrefab != null;

                // Nếu là NetworkObject trong chế độ chơi mạng: Chỉ Server mới được sinh và gọi netObj.Spawn(true)
                // Client bỏ qua việc instantiate để tránh bị duplicate hoặc unspawned NetworkObject!
                if (isNetwork && hasNetObj && !isServer)
                {
                    // Vẫn phải tính Random để giữ nguyên đồng bộ chuỗi Seed cho các món tiếp theo
                    int dummySpawnCount = Random.Range(config.minCount, config.maxCount + 1);
                    int dummySpawned = 0;
                    while (dummySpawned < dummySpawnCount && positionIndex < availablePositions.Count)
                    {
                        if (Random.Range(0f, 100f) <= config.spawnChance)
                        {
                            dummySpawned++;
                        }
                        positionIndex++;
                    }
                    continue;
                }

                int spawnCount = Random.Range(config.minCount, config.maxCount + 1);
                int spawned = 0;

                while (spawned < spawnCount && positionIndex < availablePositions.Count)
                {
                    if (Random.Range(0f, 100f) <= config.spawnChance)
                    {
                        Vector3 spawnPos = availablePositions[positionIndex];
                        spawnPos.y += itemSpawnHeightOffset;

                        // Trượt ngẫu nhiên vị trí trên ô sàn để đồ đạc không nằm chính giữa 100%
                        spawnPos.x += Random.Range(-1.5f, 1.5f);
                        spawnPos.z += Random.Range(-1.5f, 1.5f);

                        Quaternion randomRot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                        // NetworkObject trong Netcode NGO không được phép làm child của Transform không có NetworkObject khi Spawn(true)
                        Transform parentTransform = (isNetwork && hasNetObj) ? null : transform;
                        GameObject spawnedObj = Instantiate(config.itemPrefab, spawnPos, randomRot, parentTransform);

                        if (isNetwork && isServer && hasNetObj)
                        {
                            var netObj = spawnedObj.GetComponent<NetworkObject>();
                            if (netObj != null)
                            {
                                netObj.Spawn(true);
                            }
                        }

                        spawned++;
                    }
                    positionIndex++;
                }
            }

            // 5. Trả lại trạng thái Random cho các script khác
            Random.state = previousState;
        }

        private List<Vector3> GetWalkablePositions(WorldData world)
        {
            List<Vector3> positions = new List<Vector3>();
            float halfCell = cellSize * 0.5f;

            var allFloors = new List<FloorData>(world.Floors);
            allFloors.Sort((a, b) => a.FloorIndex.CompareTo(b.FloorIndex));

            foreach (FloorData floor in allFloors)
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
                                Vector3 pos = new Vector3(
                                    cell.CellX * cellSize + halfCell,
                                    floor.FloorIndex * floorHeight,
                                    cell.CellY * cellSize + halfCell
                                );

                                // Không rải đồ/coin vào trong khu vực Base Safe Zone (GDD Mục 2)
                                if (TER.Combat.BaseSafeZone.IsPositionSafe(pos))
                                    continue;

                                positions.Add(pos);
                            }
                        }
                    }
                }
            }
            return positions;
        }
    }
}