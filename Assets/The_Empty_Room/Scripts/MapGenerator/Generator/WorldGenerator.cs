using System;
using TER.Builder;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    public class WorldGenerator : MonoBehaviour
    {
        public int seed = 12345;
        public int floorCount = 1;
        public int chunkSize = 20;
        private WorldData world;
        public int chunkCountX = 5;
        public int chunkCountY = 5;

        public WorldData World => world;
        //Wall
        [SerializeField]
        private WallBuilder wallBuilder;
        [SerializeField]
        private WallDefinition defaultWall;
        //Floor
        [SerializeField]
        private FloorDefinition defaultFloor;
        [SerializeField]
        private FloorBuilder floorBuilder;
        //Celling
        [SerializeField]
        private CeilingDefinition defaultCeiling;
        [SerializeField]
        private CeilingBuilder ceilingBuilder;

        private void Start()
        {
            //GenerateWorld();
            GeneraterGird();
        }

        private void GeneraterGird()
        {
            GridData grid = new GridData(10, 10);

            WallGenerator generator = new WallGenerator(defaultWall);
            //Generate wall data
            generator.Generate(grid);

            FloorGenerator floorGenerator = new FloorGenerator();
            //Generate floor data
            floorGenerator.Generate(grid, defaultFloor);

            Debug.Log(grid.Walls.Count);

            CeilingGenerator ceilingGenerator = new CeilingGenerator();
            //Generate ceiling data
            ceilingGenerator.Generate( grid, defaultCeiling);

            //Create Maze 
            MazeGenerator maze = new MazeGenerator(seed);
            maze.Generate(grid);

            //Delete more wall
            LoopGenerator loop = new LoopGenerator(seed);
            loop.Generate(grid);

            floorBuilder.Build(grid);

            wallBuilder.Build(grid);

            ceilingBuilder.Build(grid);


        }

        private void GenerateWorld()
        {
            world = new WorldData(seed);
            for(int i = 0; i < floorCount; i++)
            {
                FloorData floor = new FloorData(i);
                for(int x = 0; x < chunkCountX; x++)
                {
                    for(int y = 0; y < chunkCountY; y++)
                    {
                        ChunkData chunk = new ChunkData(x, y, chunkSize);
                        floor.AddChunk(chunk);
                    }
                }
                world.AddFloor(floor);
            }
        }
    }
}

