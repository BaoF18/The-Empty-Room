using Photon.Pun;
using System.Collections;
using System.Collections.Generic;
using TER.Builder;
using TER.Data;
using TER.Definitions;
using TER.Resolver;
using UnityEngine;

namespace TER.Generator
{
    public class WorldGenerator : MonoBehaviourPunCallbacks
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

        //==================================================
        // World Data
        //==================================================

        private WorldData world;

        public WorldData World =>
            world;

        private bool hasGenerated = false;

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
            if (PhotonNetwork.IsConnected && PhotonNetwork.InRoom)
            {
                if (PhotonNetwork.IsMasterClient)
                {
                    seed = PlayerPrefs.GetInt("GameSeed", 123456); 

                    ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable();
                    props.Add("MapSeed", seed);
                    PhotonNetwork.CurrentRoom.SetCustomProperties(props);

                    StartCoroutine(SafeGenerateWorld());
                }
                else
                {
                    if (PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey("MapSeed"))
                    {
                        seed = (int)PhotonNetwork.CurrentRoom.CustomProperties["MapSeed"];
                        StartCoroutine(SafeGenerateWorld());
                    }
                    else
                    {
                        Debug.Log("<color=yellow>[CLIENT] Đang chờ Host gửi MapSeed...</color>");
                    }
                }
            }
            else
            {
                seed = PlayerPrefs.GetInt("GameSeed", 123456);
                StartCoroutine(SafeGenerateWorld());
            }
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

                EnablePlayers();
            }
        }

        


        //==================================================
        // Enable Players / Teleport Player to Ground
        //==================================================

        private void EnablePlayers()
        {
            Debug.Log("<color=green>[WORLD GEN] Đã tạo map xong, bắt đầu kích hoạt Player...</color>");

            // Tìm tất cả Player trong Scene (FindGameObjectsWithTag)
            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");

            foreach (GameObject player in players)
            {
                if (player == null) continue;

                // Cách 1: Nếu trước đó bạn dùng SetActive(false)
                player.SetActive(true);

                // Cách 2: Nếu bạn chỉ Bật/Tắt Rigidbody & CharacterController để chống rơi lag
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null)
                {
                    cc.enabled = true; // Bật lại di chuyển sau khi map đã có Collider
                }

                Rigidbody rb = player.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = false; // Mở lại gravity
                }
            }
        }

        public override void OnRoomPropertiesUpdate(ExitGames.Client.Photon.Hashtable propertiesThatChanged)
        {
            if (!hasGenerated && propertiesThatChanged.ContainsKey("MapSeed"))
            {
                seed = (int)propertiesThatChanged["MapSeed"];
                Debug.Log("<color=cyan>[CLIENT] Đã nhận MapSeed từ Host: " + seed + "</color>");
                StartCoroutine(SafeGenerateWorld());
            }
        }

        private IEnumerator SafeGenerateWorld()
        {
            if (hasGenerated) yield break; 
            hasGenerated = true;

            Debug.Log("<color=green>BẮT ĐẦU GEN MAP VỚI SEED: " + seed + "</color>");

            if (wallBuilder != null)
            {
                wallBuilder.SetSeed(seed);
            }

            yield return null;

            GenerateWorld();
        }
    }
}