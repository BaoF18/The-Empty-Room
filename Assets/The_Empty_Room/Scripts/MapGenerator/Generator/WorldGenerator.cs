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
        // World Settings
        //==================================================

        [Header("World")]

        [SerializeField]
        private int seed = 12345;

        [SerializeField]
        private int floorCount = 1;

        [SerializeField]
        private float cellSize = 5f;

        //==================================================
        // Chunk Settings
        //==================================================

        [Header("Chunks")]

        [SerializeField]
        private int chunkSize = 20;

        [SerializeField]
        private int chunkCountX = 5;

        [SerializeField]
        private int chunkCountY = 5;

        //==================================================
        // Definitions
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
            //==================================================
            // Create World
            //==================================================

            world =
                new WorldData(seed);

            Debug.Log(
                "=== WORLD GENERATION START ==="
            );

            //==================================================
            // Create Floors
            //==================================================

            for (
                int floorIndex = 0;
                floorIndex < floorCount;
                floorIndex++)
            {
                FloorData floor =
                    new FloorData(
                        floorIndex
                    );

                //==================================================
                // Create Chunks
                //==================================================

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

                //==================================================
                // Add Floor
                //==================================================

                world.AddFloor(floor);
            }

            Debug.Log(
                $"World created: " +
                $"{world.Floors.Count} floor(s)"
            );

            //==================================================
            // Generate Every Floor
            //==================================================

            foreach (
                FloorData floor
                in world.Floors)
            {
                GenerateFloor(floor);
            }

            //==================================================
            // Spawn Objects
            //
            // IMPORTANT:
            //
            // Do this ONCE after all chunks are generated.
            //==================================================

            SpawnObjects();

            Debug.Log(
                "=== WORLD GENERATION COMPLETE ==="
            );
        }

        //==================================================
        // Generate Floor
        //==================================================

        private void GenerateFloor(
            FloorData floor)
        {
            Debug.Log(
                $"Generating Floor " +
                $"{floor.FloorIndex}"
            );

            foreach (
                ChunkData chunk
                in floor.Chunks)
            {
                GenerateChunk(
                    chunk,
                    floor.FloorIndex
                );
            }
        }

        //==================================================
        // Generate Chunk
        //==================================================

        private void GenerateChunk(
            ChunkData chunk,
            int floorIndex)
        {
            GridData grid =
                chunk.Grid;

            Debug.Log(
                $"Generating Chunk " +
                $"({chunk.ChunkX}, {chunk.ChunkY}) " +
                $"Floor={floorIndex}"
            );

            //==================================================
            // 1. Generate Floor Data
            //==================================================

            FloorGenerator floorGenerator =
                new FloorGenerator();

            floorGenerator.Generate(
                grid,
                defaultFloor
            );

            //==================================================
            // 2. Generate Ceiling Data
            //==================================================

            CeilingGenerator ceilingGenerator =
                new CeilingGenerator();

            ceilingGenerator.Generate(
                grid,
                defaultCeiling
            );

            //==================================================
            // 3. Generate Rooms
            //==================================================

            RoomGenerator roomGenerator =
                new RoomGenerator(
                    1,
                    4,
                    1,
                    4,
                    seed
                );

            roomGenerator.Generate(
                grid
            );

            //==================================================
            // 4. Generate Initial Walls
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
            // 5. Generate Maze
            //==================================================

            MazeGenerator mazeGenerator =
                new MazeGenerator(
                    seed
                );

            mazeGenerator.Generate(
                grid
            );

            Debug.Log(
                $"Maze generated. " +
                $"Walls: {grid.Walls.Count}"
            );

            //==================================================
            // 6. Resolve Walls
            //
            // WallData
            //      ↓
            // WallSegmentData
            //==================================================

            WallResolver wallResolver =
                new WallResolver();

            List<WallSegmentData> wallSegments =
                wallResolver.Resolve(
                    grid
                );

            Debug.Log(
                $"WallResolver: " +
                $"{wallSegments.Count} segment(s)"
            );

            //==================================================
            // Debug Segments
            //==================================================

            foreach (
                WallSegmentData segment
                in wallSegments)
            {
                if (segment == null)
                {
                    continue;
                }

                Debug.Log(
                    $"Segment: " +
                    $"Start={segment.Start} " +
                    $"End={segment.End} " +
                    $"Length={segment.Length} " +
                    $"Horizontal={segment.IsHorizontal}"
                );
            }

            //==================================================
            // 7. Resolve Wall Topology
            //
            // WallSegmentData
            //      ↓
            // WallTopologyData
            //==================================================

            WallTopologyResolver topologyResolver =
                new WallTopologyResolver();

            List<WallTopologyData> topologies =
                topologyResolver.Resolve(
                    grid,
                    wallSegments
                );

            Debug.Log(
                $"WallTopologyResolver: " +
                $"{topologies.Count} topology(s)"
            );

            //==================================================
            // Debug Topology
            //==================================================

            foreach (
                WallTopologyData topology
                in topologies)
            {
                if (topology == null ||
                    topology.Segment == null)
                {
                    continue;
                }

                Debug.Log(
                    $"Topology: " +
                    $"Type={topology.Type} " +
                    $"Start={topology.Segment.Start} " +
                    $"End={topology.Segment.End} " +
                    $"StartConnected={topology.StartConnected} " +
                    $"EndConnected={topology.EndConnected} " +
                    $"Branches={topology.BranchCount}"
                );
            }

            //==================================================
            // 8. Build Floor
            //==================================================

            if (floorBuilder != null)
            {
                floorBuilder.Build(
                    grid
                );
            }

            //==================================================
            // 9. Build Walls
            //
            // IMPORTANT:
            //
            // WallBuilder itself handles:
            //
            // - chunk X offset
            // - chunk Y offset
            // - floor height
            // - wall position
            // - wall rotation
            // - prefab original rotation
            // - OneConnection
            // - TwoConnections
            // - Junction
            //
            // Therefore WorldGenerator must NOT
            // calculate the wall position here.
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
            // 10. Build Ceiling
            //==================================================

            if (ceilingBuilder != null)
            {
                ceilingBuilder.Build(
                    grid
                );
            }

            //==================================================
            // Chunk Complete
            //==================================================

            Debug.Log(
                $"Chunk " +
                $"({chunk.ChunkX}, {chunk.ChunkY}) " +
                $"Floor={floorIndex} complete. " +
                $"Walls={grid.Walls.Count} " +
                $"Segments={wallSegments.Count} " +
                $"Topologies={topologies.Count}"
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

            Debug.Log(
                $"Floor objects found: " +
                $"{floors.Length}"
            );

            foreach (
                GameObject floor
                in floors)
            {
                if (floor == null)
                {
                    continue;
                }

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