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

        public WorldData World => world;

        //==================================================
        // Unity
        //==================================================

        private void Start()
        {
            GenerateWorld();
        }

        //==================================================
        // World Generation
        //==================================================

        private void GenerateWorld()
        {
            // ---------------------------------------------
            // 1. Create WorldData
            // ---------------------------------------------

            world = new WorldData(seed);

            Debug.Log("=== WORLD GENERATION START ===");

            // ---------------------------------------------
            // 2. Create Floors
            // ---------------------------------------------

            for (int floorIndex = 0; floorIndex < floorCount; floorIndex++)
            {
                FloorData floor = new FloorData(floorIndex);

                // -----------------------------------------
                // 3. Create Chunks
                // -----------------------------------------

                for (int chunkX = 0; chunkX < chunkCountX; chunkX++)
                {
                    for (int chunkY = 0; chunkY < chunkCountY; chunkY++)
                    {
                        ChunkData chunk =  new ChunkData(chunkX, chunkY, chunkSize);

                        floor.AddChunk(chunk);
                    }
                }

                // -----------------------------------------
                // 4. Add Floor to World
                // -----------------------------------------

                world.AddFloor(floor);
            }

            Debug.Log( $"World created: {world.Floors.Count} floor(s)" );

            // ---------------------------------------------
            // 5. Generate each Floor
            // ---------------------------------------------

            foreach (FloorData floor in world.Floors)
            {
                GenerateFloor(floor);
            }

            Debug.Log("=== WORLD GENERATION COMPLETE ===");
        }

        //==================================================
        // Floor Generation
        //==================================================

        private void GenerateFloor(FloorData floor)
        {
            Debug.Log( $"Generating Floor {floor.FloorIndex}");

            foreach (ChunkData chunk in floor.Chunks)
            {
                GenerateChunk(chunk);
            }
        }

        //==================================================
        // Chunk Generation
        //==================================================

        private void GenerateChunk(ChunkData chunk)
        {
            GridData grid = chunk.Grid;

            Debug.Log(
                $"Generating Chunk ({chunk.ChunkX}, {chunk.ChunkY})"
            );

            //==================================================
            // 1. Assign Floor
            //==================================================

            FloorGenerator floorGenerator =
                new FloorGenerator();

            floorGenerator.Generate(
                grid,
                defaultFloor
            );

            //==================================================
            // 2. Assign Ceiling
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
                new RoomGenerator(1, 4, 1, 4, 1234);

            roomGenerator.Generate(grid);

            //==================================================
            // 4. Generate Initial Walls
            //==================================================

            WallGenerator wallGenerator =
                new WallGenerator(defaultWall);

            wallGenerator.Generate(grid);

            //==================================================
            // 5. Generate Maze
            //==================================================

            MazeGenerator mazeGenerator =
                new MazeGenerator(seed);

            mazeGenerator.Generate(grid);

            //==================================================
            // 6. Generate Loops
            //==================================================

            //LoopGenerator loopGenerator =
            //    new LoopGenerator(seed);

            //loopGenerator.Generate(grid);

            //==================================================
            // 7. Resolve Walls
            //==================================================

            //WallResolver wallResolver =
            //    new WallResolver();

            //List<WallSegmentData> wallSegments =
            //    wallResolver.Resolve(grid);

            //Debug.Log(
            //    $"WallResolver: {wallSegments.Count} segment(s)"
            //);

            //==================================================
            // 8. Resolve Wall Topology
            //==================================================

            //WallTopologyResolver topologyResolver =
            //    new WallTopologyResolver();

            //List<WallTopologyData> topologies =
            //    topologyResolver.Resolve(
            //        grid,
            //        wallSegments
            //    );

            //Debug.Log(
            //    $"WallTopologyResolver: {topologies.Count} topology(s)"
            //);

            //foreach (WallTopologyData topology in topologies)
            //{
            //    Debug.Log(
            //        $"Wall Segment Length={topology.Segment.Length} " +
            //        $"Type={topology.Type} " +
            //        $"Start={topology.StartConnected} " +
            //        $"End={topology.EndConnected} " +
            //        $"Branches={topology.BranchCount}"
            //    );
            //}

            //==================================================
            // 7. Build Scene
            //==================================================

            floorBuilder.Build(grid);

            wallBuilder.Build(grid);

            ceilingBuilder.Build(grid);

            Debug.Log(
                $"Chunk ({chunk.ChunkX}, {chunk.ChunkY}) complete. " +
                $"Walls: {grid.Walls.Count}"
            );

            //==================================================
            GameObject[] floors = GameObject.FindGameObjectsWithTag("Floor");
            Debug.Log(floors.Length);
            foreach (GameObject floor in floors)
            {
                ObjectSpawner spawner = floor.GetComponent<ObjectSpawner>();

                if (spawner != null)
                {
                    spawner.Spawn();
                }
            }
        }
    }
}