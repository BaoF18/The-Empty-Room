using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Unity.AI.Navigation;
using Unity.Netcode;
using TER.Generator;
using TER.Data;

namespace TER.EnemyAI.Networking
{
    [RequireComponent(typeof(NavMeshSurface))]
    public class EnemySpawnerNetwork : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Spawn Configuration")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;
        [Tooltip("Khoảng cách an toàn tối thiểu cách chỗ xuất phát của người chơi")]
        [SerializeField] private float minDistanceFromPlayers = 12f;

        [Tooltip("Để trống sẽ tự động lấy danh sách từ EnemySpawner gốc trên cùng GameObject")]
        [SerializeField] private List<EnemySpawnConfig> enemiesToSpawn = new List<EnemySpawnConfig>();

        [Tooltip("Bật để tự động đẻ đúng 10 (Easy), 15 (Medium), 20 (Hard) con quái theo GDD")]
        [SerializeField] private bool useGddDifficultyCount = true;

        private NavMeshSurface navMeshSurface;
        private bool hasSpawned = false;

        private void Awake()
        {
            navMeshSurface = GetComponent<NavMeshSurface>();

            // Tự động tắt EnemySpawner (Single) nếu EnemySpawnerNetwork (Multi) đang được bật
            var singleSpawner = GetComponent<EnemySpawner>();
            if (singleSpawner != null)
            {
                // Tự động sao chép danh sách cấu hình quái từ script Single sang nếu chưa kéo
                if (enemiesToSpawn == null || enemiesToSpawn.Count == 0)
                {
                    FieldInfo listField = typeof(EnemySpawner).GetField("enemiesToSpawn", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (listField != null)
                    {
                        var copiedList = listField.GetValue(singleSpawner) as List<EnemySpawnConfig>;
                        if (copiedList != null && copiedList.Count > 0)
                        {
                            enemiesToSpawn = new List<EnemySpawnConfig>(copiedList);
                        }
                    }
                }

                if (singleSpawner.enabled)
                {
                    singleSpawner.enabled = false;
                }
            }
        }

        private IEnumerator Start()
        {
            if (worldGenerator == null)
            {
                worldGenerator = FindFirstObjectByType<WorldGenerator>();
            }

            // 1. Đợi MapSyncManager và WorldGenerator xây dựng xong dữ liệu mê cung
            while (worldGenerator == null || worldGenerator.World == null)
            {
                yield return null;
            }

            // Đợi thêm 0.5s để toàn bộ Collider của sàn/tường được khởi tạo xong trên vật lý
            yield return new WaitForSeconds(0.5f);

            // 2. Xây dựng mặt phẳng tìm đường NavMesh
            InitializeNavigation();

            yield return new WaitForSeconds(1.0f);

            // 3. CHỈ MÁY CHỦ (HOST / SERVER) MỚI ĐƯỢC QUYỀN ĐẺ QUÁI LÊN MẠNG
            //    Đợi hết popup luật (phase Combat) rồi mới đẻ, để người chơi không bị đánh trong lúc đọc.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                while (TER.Combat.CombatFloorDirector.Instance == null ||
                       !TER.Combat.CombatFloorDirector.Instance.IsSpawned ||
                       TER.Combat.CombatFloorDirector.Instance.phase.Value != TER.Combat.CombatPhase.Combat)
                {
                    yield return null;
                }

                if (NetworkManager.Singleton.IsServer && !hasSpawned)
                {
                    hasSpawned = true;
                    SpawnNetworkEnemies(worldGenerator.World);
                }
            }
            else
            {
                // Dự phòng nếu chạy thử trực tiếp không qua mạng
                SpawnNetworkEnemies(worldGenerator.World);
            }
        }

        public int PlannedKillCount
        {
            get
            {
                if (useGddDifficultyCount)
                    return TER.Services.SessionManager.GetTargetEnemyCount();

                int total = 0;
                if (enemiesToSpawn == null)
                    return 0;

                for (int i = 0; i < enemiesToSpawn.Count; i++)
                    total += Mathf.Max(0, enemiesToSpawn[i].spawnCount);

                return total;
            }
        }

        private void InitializeNavigation()
        {
            if (navMeshSurface == null) return;
            navMeshSurface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.BuildNavMesh();
        }

        private void SpawnNetworkEnemies(WorldData world)
        {
            if (enemiesToSpawn == null || enemiesToSpawn.Count == 0)
            {
                Debug.LogWarning("[EnemySpawnerNetwork] Chưa có cấu hình quái vật để spawn.");
                return;
            }

            List<Vector3> validPositions = GetWalkablePositions(world);
            if (validPositions.Count == 0)
            {
                Debug.LogWarning("[EnemySpawnerNetwork] Không tìm thấy ô sàn Walkable nào để spawn quái.");
                return;
            }

            if (useGddDifficultyCount)
            {
                List<GameObject> validPrefabs = new List<GameObject>();
                foreach (var cfg in enemiesToSpawn)
                {
                    if (cfg.enemyPrefab != null)
                        validPrefabs.Add(cfg.enemyPrefab);
                }

                if (validPrefabs.Count > 0)
                {
                    int targetCount = TER.Services.SessionManager.GetTargetEnemyCount();
                    int spawned = 0;

                    for (int i = 0; i < targetCount; i++)
                    {
                        if (validPositions.Count == 0) break;

                        int randomIndex = Random.Range(0, validPositions.Count);
                        Vector3 spawnPosition = validPositions[randomIndex];
                        validPositions.RemoveAt(randomIndex);

                        // Chia đều luân phiên giữa 3 loại quái (Shadow, Sensory, Static)
                        GameObject prefabToSpawn = validPrefabs[i % validPrefabs.Count];
                        GameObject enemyObj = Instantiate(prefabToSpawn, spawnPosition, Quaternion.identity);
                        TER.Combat.EnemyDeathReporter.Ensure(enemyObj);

                        NetworkObject netObj = enemyObj.GetComponent<NetworkObject>();
                        if (netObj == null)
                        {
                            Debug.LogError($"<color=red>[LỖI NGHIÊM TRỌNG] Quái {prefabToSpawn.name} CHƯA CÓ NetworkObject!</color>");
                        }
                        else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                        {
                            netObj.Spawn(true);
                        }
                        spawned++;
                    }

                    Debug.Log($"<color=cyan>[EnemySpawnerNetwork] Đã spawn {spawned}/{targetCount} quái theo độ khó {TER.Services.SessionManager.SelectedDifficulty} (Hệ số x{TER.Services.SessionManager.GetDifficultyStatMultiplier():0.0})!</color>");
                    return; // Đã đẻ xong theo chuẩn GDD, kết thúc hàm
                }
            }
            // -------------------------------------------------------------------------


            foreach (var config in enemiesToSpawn)
            {
                if (config.enemyPrefab == null) continue;

                for (int i = 0; i < config.spawnCount; i++)
                {
                    if (validPositions.Count == 0) return;

                    int randomIndex = Random.Range(0, validPositions.Count);
                    Vector3 spawnPosition = validPositions[randomIndex];
                    validPositions.RemoveAt(randomIndex);

                    GameObject enemyObj = Instantiate(config.enemyPrefab, spawnPosition, Quaternion.identity);
                    TER.Combat.EnemyDeathReporter.Ensure(enemyObj);
                    NetworkObject netObj = enemyObj.GetComponent<NetworkObject>();

                    // === BẪY BÁO LỖI: Kiểm tra xem Prefab có NetworkObject không ===
                    if (netObj == null)
                    {
                        Debug.LogError($"<color=red>[LỖI NGHIÊM TRỌNG] Quái {config.enemyPrefab.name} CHƯA CÓ NetworkObject! Lệnh đẻ qua mạng bị hủy!</color>");
                    }
                    else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    {
                        netObj.Spawn(true);
                    }
                }
            }

            Debug.Log("<color=cyan>[EnemySpawnerNetwork] Host đã spawn và đồng bộ toàn bộ Enemy thành công!</color>");
        }

        private List<Vector3> GetWalkablePositions(WorldData world)
        {
            List<Vector3> positions = new List<Vector3>();
            float halfCell = cellSize * 0.5f;
            Vector3 mapSpawnCenter = new Vector3(5f, 0f, 5f);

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

            // Lọc ra các vị trí an toàn (xa người chơi)
            List<Vector3> safePositions = new List<Vector3>();
            foreach (var pos in positions)
            {
                if (Vector3.Distance(pos, mapSpawnCenter) >= minDistanceFromPlayers)
                {
                    safePositions.Add(pos);
                }
            }

            // Nếu map quá hẹp, không đủ chỗ an toàn, lấy luôn toàn bộ các ô sàn đi được để đẻ quái
            if (safePositions.Count == 0)
            {
                Debug.LogWarning($"[EnemySpawnerNetwork] Map quá nhỏ, bỏ qua khoảng cách an toàn {minDistanceFromPlayers}m để ép đẻ quái.");
                return positions;
            }

            return safePositions;
        }
    }
}