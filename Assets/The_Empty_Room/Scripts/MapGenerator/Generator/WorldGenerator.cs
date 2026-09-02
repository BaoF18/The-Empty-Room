using System.Collections.Generic;
using TER.Builder;
using TER.Data;
using TER.Definitions;
using TER.Resolver;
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
        // World Data
        //==================================================

        private WorldData world;

        public WorldData World =>
            world;

        //==================================================
        // Unity
        //==================================================

        private void Start()
        {
            GenerateWorld();
        }

        //==================================================
        // Generate World
        //==================================================

        private void GenerateWorld()
        {
            Debug.Log(
                "========================================"
            );

            Debug.Log(
                "=== WORLD GENERATION START ==="
            );

            Debug.Log(
                "========================================"
            );

            //==================================================
            // 1. Create World Data
            //==================================================

            world =
                new WorldData(seed);

            //==================================================
            // 2. Create Floors
            //==================================================

            CreateFloors();

            Debug.Log(
                $"World created: " +
                $"{world.Floors.Count} floor(s)."
            );

            //==================================================
            // 3. Generate Normal World
            //==================================================

            foreach (
                FloorData floor
                in world.Floors)
            {
                GenerateFloor(floor);
            }

            //==================================================
            // 4. Generate Story Rooms
            //
            // IMPORTANT:
            //
            // Story rooms modify logical GridData.
            //
            // Therefore they MUST be generated
            // BEFORE BuildWorld().
            //==================================================

            GenerateStoryRooms();

            //==================================================
            // 5. Build World
            //==================================================

            BuildWorld();

            //==================================================
            // 6. Spawn Objects
            //==================================================

            SpawnObjects();

            Debug.Log(
                "========================================"
            );

            Debug.Log(
                "=== WORLD GENERATION COMPLETE ==="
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
                floor.FloorIndex * 1000003;

            Debug.Log(
                $"Generating Floor " +
                $"{floor.FloorIndex} " +
                $"Seed={floorSeed}"
            );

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

            Debug.Log(
                $"Generating Chunk " +
                $"({chunk.ChunkX},{chunk.ChunkY}) " +
                $"Floor={floorIndex}"
            );

            //==================================================
            // 1. Floor
            //==================================================

            FloorGenerator floorGenerator =
                new FloorGenerator();

            floorGenerator.Generate(
                grid,
                defaultFloor
            );

            //==================================================
            // 2. Ceiling
            //==================================================

            CeilingGenerator ceilingGenerator =
                new CeilingGenerator();

            ceilingGenerator.Generate(
                grid,
                defaultCeiling
            );

            //==================================================
            // 3. Room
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
            // 4. Initial Walls
            //==================================================

            WallGenerator wallGenerator =
                new WallGenerator(
                    defaultWall
                );

            wallGenerator.Generate(
                grid
            );

            Debug.Log(
                $"Initial walls: " +
                $"{grid.Walls.Count}"
            );

            //==================================================
            // 5. Maze
            //==================================================

            MazeGenerator mazeGenerator =
                new MazeGenerator(
                    floorSeed
                );

            mazeGenerator.Generate(
                grid
            );

            Debug.Log(
                $"Maze generated. " +
                $"Walls: {grid.Walls.Count}"
            );

            //==================================================
            // 6. Resolve Wall Segments
            //==================================================

            WallResolver wallResolver =
                new WallResolver();

            List<WallSegmentData>
                wallSegments =
                    wallResolver.Resolve(
                        grid
                    );

            Debug.Log(
                $"WallResolver: " +
                $"{wallSegments.Count} segment(s)"
            );

            //==================================================
            // 7. Resolve Wall Topology
            //==================================================

            WallTopologyResolver
                topologyResolver =
                    new WallTopologyResolver();

            List<WallTopologyData>
                topologies =
                    topologyResolver.Resolve(
                        grid,
                        wallSegments
                    );

            Debug.Log(
                $"WallTopologyResolver: " +
                $"{topologies.Count} topology(s)"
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
                    "No Story Room definitions assigned."
                );

                return;
            }

            Debug.Log(
                "=== GENERATING STORY ROOMS ==="
            );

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
            Debug.Log(
                "=== BUILDING WORLD ==="
            );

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
            // Floor
            //==================================================

            if (floorBuilder != null)
            {
                floorBuilder.Build(
                    grid,
                    floorIndex
                );
            }

            //==================================================
            // Walls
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
            // Ceiling
            //==================================================

            if (ceilingBuilder != null)
            {
                ceilingBuilder.Build(
                    grid,
                    floorIndex
                );
            }
        }

        //==================================================
        // Spawn Objects
        //==================================================

        private void SpawnObjects()
        {
            Debug.Log(
                "=== SPAWNING OBJECTS ==="
            );

            GameObject[] floors =
                GameObject.FindGameObjectsWithTag(
                    "Floor"
                );

            Debug.Log(
                $"Floor objects found: " +
                $"{floors.Length}"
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
        }
    }
}