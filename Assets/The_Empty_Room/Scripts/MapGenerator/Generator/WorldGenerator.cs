
using System.Collections;
using System.Collections.Generic;
using TER.Builder;
using TER.Data;
using TER.Definitions;
using TER.Resolver;
using Unity.Netcode;
using UnityEngine;

namespace TER.Generator
{
    public class WorldGenerator : MonoBehaviour
    {
        //==================================================
        // World
        //==================================================

        [Header("World")]

        [SerializeField]
        private int seed = 12345;

        [SerializeField]
        private int floorCount = 1;

        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float floorHeight = 5f;

        //==================================================
        // Maze Loops
        //==================================================

        [Header("Maze Loops")]

        [Tooltip("Tỉ lệ đục tường tạo vòng lặp trong mê cung (0 = không đục / mê cung hoàn hảo, 0.05 = 5% tường được đục thêm)")]
        [Range(0f, 1f)]
        [SerializeField]
        private float loopChance = 0.5f;

        public float LoopChance
        {
            get => loopChance;
            set => loopChance = Mathf.Clamp01(value);
        }

        //==================================================
        // Chunks
        //==================================================

        [Header("Chunks")]

        [SerializeField]
        private int chunkSize = 20;

        [SerializeField]
        private int chunkCountX = 5;

        [SerializeField]
        private int chunkCountY = 5;

        //==================================================
        // Default Definitions
        //==================================================

        [Header("Default Definitions")]

        [SerializeField]
        private WallDefinition defaultWall;

        [SerializeField]
        private FloorDefinition defaultFloor;

        [SerializeField]
        private CeilingDefinition defaultCeiling;

        //==================================================
        // Builders
        //==================================================

        [Header("Builders")]

        [SerializeField]
        private WallBuilder wallBuilder;

        [SerializeField]
        private FloorBuilder floorBuilder;

        [SerializeField]
        private CeilingBuilder ceilingBuilder;

        //==================================================
        // Story Rooms
        //==================================================

        [Header("Story Rooms")]

        [SerializeField]
        private List<StoryRoomDefinition>
            storyRoomDefinitions =
                new List<StoryRoomDefinition>();

        //==================================================
        // Story Room Parent
        //==================================================

        [Header("Story Room Runtime")]

        [SerializeField]
        private Transform storyRoomParent;

        [Header("Player Spawn Settings")]
        [Tooltip("Empty GameObject đóng vai trò mốc xuất phát của Player (nếu để trống sẽ tự tìm object tên 'StartPlayer' hoặc 'PlayerSpawn')")]
        [SerializeField]
        private Transform startPlayer;

        [Tooltip("Prefab của Player từ Project để Instantiate sau khi gen map (hoặc kéo Player GameObject vào đây)")]
        [SerializeField]
        private GameObject playerPrefab;

        [Tooltip("Tương thích ngược: Nếu bạn đã gán Player trong Scene vào đây")]
        [SerializeField]
        private GameObject playerObject;

        //==================================================
        // World Data
        //==================================================

        private WorldData world;

        public WorldData World =>
            world;

        private bool hasGenerated = false;

        public bool IsReady { get; private set; }

        public bool GenerationStarted => hasGenerated;

        //==================================================
        // Unity
        //==================================================
        /*
        private void Start()
        {
            seed = PlayerPrefs.GetInt("GameSeed", 123456);
            Debug.Log(seed + "This is seeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeed");
            GenerateWorld();
        }*/

        private void Start()
        {
            // 1. NẾU ĐANG CHƠI MULTIPLAYER (ONLINE)
            // Có mạng đang bật -> Đứng im không làm gì cả, chờ MapSyncManager gọi hàm StartGenerationWithSeed
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                Debug.Log("<color=yellow>[WORLD GEN] Chế độ Multiplayer: Đang chờ Seed từ Server...</color>");
                return;
            }

            // 2. NẾU ĐANG CHƠI SINGLE-PLAYER (OFFLINE)
            // Không có mạng -> Chạy luồng code độc lập y như cũ của ông
            seed = PlayerPrefs.GetInt("GameSeed", 123456);
            Debug.Log(seed + "This is seeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeed");

            StartCoroutine(SafeGenerateWorld()); // Hoặc gọi GenerateWorld(); tùy logic cũ của ông
        }

        public void StartGenerationWithSeed(int syncedSeed)
        {
            if (hasGenerated) return;

            seed = syncedSeed;
            Debug.Log($"<color=green>[WORLD GEN] ĐÃ NHẬN SEED ĐỒNG BỘ: {seed}. BẮT ĐẦU XÂY MAP!</color>");

            StartCoroutine(SafeGenerateWorld());
        }


        //==================================================
        // Generate World
        //==================================================

        private void GenerateWorld()
        {
            //==================================================
            // WORLD DATA
            //==================================================

            world =
                new WorldData(seed);

            CreateFloors();

            //==================================================
            // NORMAL WORLD GENERATION
            //
            // No debug logs here.
            //==================================================

            foreach (
                FloorData floor
                in world.Floors)
            {
                GenerateFloor(floor);
            }

            //==================================================
            // STORY ROOM LOGICAL GENERATION
            //==================================================

            Debug.Log(
                "========================================"
            );

            Debug.Log(
                "=== STORY ROOM LOGICAL GENERATION ==="
            );

            Debug.Log(
                $"Seed={seed} " +
                $"CellSize={cellSize} " +
                $"FloorHeight={floorHeight}"
            );

            GenerateStoryRooms();

            //==================================================
            // BUILD WORLD
            //
            // No debug logs here.
            //==================================================

            BuildWorld();

            //==================================================
            // STORY ROOM PREFAB SPAWN
            //==================================================

            Debug.Log(
                "========================================"
            );

            Debug.Log(
                "=== STORY ROOM PREFAB SPAWN ==="
            );

            Debug.Log(
                $"CellSize={cellSize} " +
                $"FloorHeight={floorHeight}"
            );

            SpawnStoryRoomPrefabs();

            //==================================================
            // NORMAL OBJECTS
            //
            // No debug logs here.
            //==================================================

            SpawnObjects();
            // EnablePlayers() đã được chuyển sang chạy đồng bộ an toàn qua Coroutine SpawnPlayerAfterWorldGenRoutine() trong SafeGenerateWorld()

            Debug.Log(
                "========================================"
            );

            Debug.Log(
                "=== STORY ROOM PIPELINE COMPLETE ==="
            );

            Debug.Log(
                "========================================"
            );
        }

        //==================================================
        // Create Floors
        //==================================================

        private void CreateFloors()
        {
            for (
                int floorIndex = 0;
                floorIndex < floorCount;
                floorIndex++)
            {
                FloorData floor =
                    new FloorData(
                        floorIndex
                    );

                CreateChunks(floor);

                world.AddFloor(floor);
            }
        }

        //==================================================
        // Create Chunks
        //==================================================

        private void CreateChunks(
            FloorData floor)
        {
            for (
                int chunkX = 0;
                chunkX < chunkCountX;
                chunkX++)
            {
                for (
                    int chunkY = 0;
                    chunkY < chunkCountY;
                    chunkY++)
                {
                    ChunkData chunk =
                        new ChunkData(
                            chunkX,
                            chunkY,
                            chunkSize
                        );

                    floor.AddChunk(chunk);
                }
            }
        }

        //==================================================
        // Generate Floor
        //==================================================

        private void GenerateFloor(
            FloorData floor)
        {
            int floorSeed =
                seed +
                floor.FloorIndex *
                1000003;

            foreach (
                ChunkData chunk
                in floor.Chunks)
            {
                GenerateChunk(
                    chunk,
                    floor.FloorIndex,
                    floorSeed
                );
            }
        }

        //==================================================
        // Generate Chunk
        //==================================================

        private void GenerateChunk(
            ChunkData chunk,
            int floorIndex,
            int floorSeed)
        {
            if (chunk == null)
                return;

            GridData grid =
                chunk.Grid;

            if (grid == null)
                return;

            //==================================================
            // FLOOR
            //==================================================

            FloorGenerator floorGenerator =
                new FloorGenerator();

            floorGenerator.Generate(
                grid,
                defaultFloor
            );

            //==================================================
            // CEILING
            //==================================================

            CeilingGenerator ceilingGenerator =
                new CeilingGenerator();

            ceilingGenerator.Generate(
                grid,
                defaultCeiling
            );

            //==================================================
            // ROOM
            //==================================================

            RoomGenerator roomGenerator =
                new RoomGenerator(
                    1,
                    4,
                    1,
                    4,
                    floorSeed
                );

            roomGenerator.Generate(
                grid
            );

            //==================================================
            // INITIAL WALLS
            //==================================================

            WallGenerator wallGenerator =
                new WallGenerator(
                    defaultWall
                );

            wallGenerator.Generate(
                grid
            );

            //==================================================
            // MAZE
            //==================================================

            MazeGenerator mazeGenerator =
                new MazeGenerator(
                    floorSeed
                );

            mazeGenerator.Generate(
                grid
            );

            //==================================================
            // LOOPS (LOOP GENERATOR)
            //
            // Đục bớt một số tường để tạo vòng lặp (loop) trong mê cung.
            // Phải chạy TRƯỚC WallResolver & WallTopologyResolver
            // để topology và các điểm nối (Junction, 1-connection, 2-connections)
            // được giải quyết chuẩn xác trước khi xây dựng tường vật lý.
            //==================================================

            if (loopChance > 0f)
            {
                int chunkLoopSeed =
                    floorSeed +
                    (chunk.ChunkX * 73856093 ^ chunk.ChunkY * 19349663);

                LoopGenerator loopGenerator =
                    new LoopGenerator(
                        chunkLoopSeed,
                        loopChance
                    );

                loopGenerator.Generate(
                    grid
                );
            }

            //==================================================
            // WALL SEGMENTS
            //==================================================

            WallResolver wallResolver =
                new WallResolver();

            List<WallSegmentData>
                wallSegments =
                    wallResolver.Resolve(
                        grid
                    );

            //==================================================
            // WALL TOPOLOGY
            //==================================================

            WallTopologyResolver
                topologyResolver =
                    new WallTopologyResolver();

            topologyResolver.Resolve(
                grid,
                wallSegments
            );
        }

        //==================================================
        // Generate Story Rooms
        //==================================================

        private void GenerateStoryRooms()
        {
            if (
                storyRoomDefinitions == null ||
                storyRoomDefinitions.Count == 0)
            {
                Debug.Log(
                    "[STORY LOGICAL] " +
                    "No Story Room definitions assigned."
                );

                return;
            }

            SpecialRoomGenerator
                specialRoomGenerator =
                    new SpecialRoomGenerator(
                        seed,
                        cellSize,
                        floorHeight
                    );

            specialRoomGenerator
                .GenerateStoryRooms(
                    world,
                    storyRoomDefinitions
                );
        }

        //==================================================
        // Build World
        //==================================================

        private void BuildWorld()
        {
            foreach (
                FloorData floor
                in world.Floors)
            {
                foreach (
                    ChunkData chunk
                    in floor.Chunks)
                {
                    BuildChunk(
                        chunk,
                        floor.FloorIndex
                    );
                }
            }
        }

        //==================================================
        // Build Chunk
        //==================================================

        private void BuildChunk(
            ChunkData chunk,
            int floorIndex)
        {
            if (chunk == null)
                return;

            GridData grid =
                chunk.Grid;

            if (grid == null)
                return;

            //==================================================
            // FLOOR
            //==================================================

            if (floorBuilder != null)
            {
                floorBuilder.Build(
                    grid,
                    floorIndex
                );
            }

            //==================================================
            // WALLS
            //==================================================

            if (wallBuilder != null)
            {
                wallBuilder.Build(
                    grid,
                    chunk.ChunkX,
                    chunk.ChunkY,
                    floorIndex
                );
            }

            //==================================================
            // CEILING
            //==================================================

            if (ceilingBuilder != null)
                ceilingBuilder.Build(
                    grid,
                    floorIndex,
                    seed
                );
        }

        //==================================================
        // Spawn Story Room Prefabs
        //==================================================

        private void SpawnStoryRoomPrefabs()
        {
            if (world == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    "WorldData is null."
                );

                return;
            }

            Transform parent =
                storyRoomParent != null
                    ? storyRoomParent
                    : transform;

            StoryRoomPrefabSpawner spawner =
                new StoryRoomPrefabSpawner(
                    cellSize,
                    floorHeight,
                    parent
                );

            spawner.Spawn(
                world

            );
           
        }

        //==================================================
        // Spawn Objects
        //==================================================
        /*
        private void SpawnObjects()
        {
            GameObject[] floors =
                GameObject.FindGameObjectsWithTag(
                    "Floor"
                );

            foreach (
                GameObject floor
                in floors)
            {
                if (floor == null)
                    continue;

                ObjectSpawner spawner =
                    floor.GetComponent<ObjectSpawner>();

                if (spawner != null)
                {
                    spawner.Spawn();
                }

                
            }
        }*/

        //==================================================
        // Spawn Objects (DÙNG CHUNG AN TOÀN CHO CẢ SINGLE & MULTI)
        //==================================================

        private void SpawnObjects()
        {
            GameObject[] floors =
                GameObject.FindGameObjectsWithTag(
                    "Floor"
                );

            // Lưu lại trạng thái Random hiện tại để không làm ảnh hưởng các script Single-player khác
            UnityEngine.Random.State previousRandomState = UnityEngine.Random.state;

            // Sắp xếp thứ tự sàn theo tọa độ để cả Single (cùng Seed) và Multi đều đẻ đồ đồng nhất
            System.Array.Sort(floors, (a, b) =>
            {
                if (a == null || b == null) return 0;
                Vector3 pa = a.transform.position;
                Vector3 pb = b.transform.position;

                int cmpX = Mathf.RoundToInt(pa.x * 10f).CompareTo(Mathf.RoundToInt(pb.x * 10f));
                if (cmpX != 0) return cmpX;

                int cmpZ = Mathf.RoundToInt(pa.z * 10f).CompareTo(Mathf.RoundToInt(pb.z * 10f));
                if (cmpZ != 0) return cmpZ;

                return Mathf.RoundToInt(pa.y * 10f).CompareTo(Mathf.RoundToInt(pb.y * 10f));
            });

            foreach (
                GameObject floor
                in floors)
            {
                if (floor == null)
                    continue;

                ObjectSpawner spawner =
                    floor.GetComponent<ObjectSpawner>();

                if (spawner != null)
                {
                    Vector3 pos = floor.transform.position;
                    int floorUniqueSeed = seed
                        ^ (Mathf.RoundToInt(pos.x * 10f) * 73856093)
                        ^ (Mathf.RoundToInt(pos.z * 10f) * 19349663);

                    UnityEngine.Random.InitState(floorUniqueSeed);
                    spawner.Spawn();
                }
            }

            UnityEngine.Random.state = previousRandomState;
        }




        //==================================================
        // Enable Players / Teleport Player to Ground
        //==================================================

        public void EnablePlayers()
        {
            StartCoroutine(SpawnPlayerAfterWorldGenRoutine());
        }

        /// <summary>
        /// Tiến trình sinh Player an toàn sau khi tạo xong Map:
        /// - Chờ Engine vật lý (PhysX) đồng bộ toàn bộ collider sàn/tường
        /// - Bắn Raycast từ Empty GameObject 'StartPlayer' xuống đất để tiếp đất chuẩn xác
        /// - Sinh Player từ Prefab (hoặc di chuyển Player từ Scene)
        /// - Nhường quyền hoàn toàn cho Netcode nếu đang chơi Multiplayer
        /// </summary>
        private IEnumerator SpawnPlayerAfterWorldGenRoutine()
        {
            // 1. Kiểm tra Multiplayer Netcode
            if (InNetworkSession() || HasOtherActivePlayer())
            {
                Debug.Log("<color=green>[WORLD GEN] Đang trong phiên Netcode Multiplayer -> Nhường quyền spawn & định vị cho Netcode & MapSyncManager.</color>");
                if (playerObject != null && !playerObject.activeInHierarchy)
                {
                    Destroy(playerObject);
                }
                yield break;
            }

            // 2. Ép PhysX đồng bộ toàn bộ Collider vừa Instantiate (sàn, tường, v.v.) vào không gian vật lý
            Physics.SyncTransforms();

            // 3. Chờ 2 nhịp FixedUpdate để Engine vật lý hoàn tất tính toán va chạm trên máy yếu
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            // Chờ thêm 1 frame để deltaTime trở về bình thường (~0.016s), triệt tiêu hoàn toàn lag spike
            yield return null;

            // 4. Xác định vị trí spawn từ StartPlayer (hoặc Collider vùng spawn)
            Transform spawnPoint = startPlayer;
            if (spawnPoint == null)
            {
                GameObject foundStart = GameObject.Find("StartPlayer") ?? GameObject.Find("PlayerSpawn");
                if (foundStart != null)
                {
                    spawnPoint = foundStart.transform;
                }
            }

            Vector3 spawnPosition = Vector3.zero;
            Quaternion spawnRotation = Quaternion.identity;

            if (spawnPoint != null)
            {
                spawnRotation = spawnPoint.rotation;

                // Nếu StartPlayer có gắn Collider (BoxCollider làm vùng spawn), lấy đáy phạm vi Collider đó
                Collider spawnCollider = spawnPoint.GetComponent<Collider>();
                if (spawnCollider != null)
                {
                    spawnPosition = new Vector3(spawnCollider.bounds.center.x, spawnCollider.bounds.min.y + 0.05f, spawnCollider.bounds.center.z);
                }
                else
                {
                    // Nếu là Transform thông thường, lấy đúng vị trí Transform bạn đặt trong Scene
                    spawnPosition = spawnPoint.position;
                }
            }
            else
            {
                Debug.LogWarning("<color=yellow>[WORLD GEN] Không tìm thấy Empty GameObject 'StartPlayer' hay 'PlayerSpawn' trong Scene! Sẽ dùng toạ độ mặc định (0, 0.1, 0).</color>");
                spawnPosition = new Vector3(0f, 0.1f, 0f);
            }

            // 6. Xác định prefab hoặc object Player cần spawn
            GameObject prefabToSpawn = playerPrefab != null ? playerPrefab : playerObject;

            if (prefabToSpawn == null)
            {
                Debug.LogWarning("<color=yellow>[WORLD GEN] Chưa gán 'playerPrefab' trong Inspector của WorldGenerator!</color>");
                yield break;
            }

            GameObject activePlayer = null;

            // Nếu prefabToSpawn là Prefab từ Assets (chưa có trong scene):
            if (!prefabToSpawn.scene.IsValid() || prefabToSpawn.scene.rootCount == 0)
            {
                activePlayer = Instantiate(prefabToSpawn, spawnPosition, spawnRotation);
                activePlayer.name = "Player";
            }
            else
            {
                // Nếu người dùng kéo GameObject có sẵn trong Scene (đang bị tắt):
                activePlayer = prefabToSpawn;
                activePlayer.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
                activePlayer.SetActive(true);
            }

            // 7. Đồng bộ vị trí cho CharacterController
            CharacterController cc = activePlayer.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
                activePlayer.transform.position = spawnPosition;
                cc.enabled = true;
            }

            Rigidbody rb = activePlayer.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
            }

            Debug.Log($"<color=green>[WORLD GEN] ĐÃ SPAWN PLAYER AN TOÀN TẠI STARTPOINT: {spawnPosition}</color>");
        }

        private bool HasOtherActivePlayer()
        {
            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
            for (int i = 0; i < players.Length; i++)
            {
                GameObject candidate = players[i];
                if (candidate != null && candidate != playerObject && candidate.activeInHierarchy)
                    return true;
            }

            return false;
        }

        private static bool InNetworkSession()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        private IEnumerator SafeGenerateWorld()
        {
            if (hasGenerated) yield break;
            hasGenerated = true;
            IsReady = false;

            Debug.Log("<color=green>BẮT ĐẦU GEN MAP VỚI SEED: " + seed + "</color>");

            if (wallBuilder != null)
            {
                wallBuilder.SetSeed(seed);
            }

            yield return null;

            GenerateWorld();
            IsReady = true;

            // Kích hoạt tiến trình spawn Player an toàn sau khi tạo map
            yield return StartCoroutine(SpawnPlayerAfterWorldGenRoutine());
        }
    }
}