using UnityEngine;
using TER.Data;
using System;

namespace TER.Generator
{
    public class GridVisualizer : MonoBehaviour
    {
        public WorldGenerator generator;
        public float cellSize = 5;
        public float floorHeight = 6;

        [SerializeField]
        [Range(0.1f, 1f)]
        private float debugCellScale = 0.9f;


        private void OnDrawGizmos()
        {
            if(generator == null)
            {
                return;
            }
            if(generator.World == null)
            {
                return;
            }
            DrawWorld();
        }
        private void DrawWorld()
        {
            WorldData world = generator.World;


            foreach (FloorData floor in world.Floors)
            {
                //get every chunk
                foreach (ChunkData chunk in floor.Chunks)
                {
                    DrawChunk(floor, chunk);
                }
            }
        }

        private void DrawChunk(FloorData floor, ChunkData chunk)
        {
            //get grid in chunk
            GridData grid = chunk.Grid;
             
            for (int x = 0; x < grid.GridWidth; x++)
            {
                //get every cell
                for (int y = 0; y < grid.GridHeight; y++)
                {
                    DrawCell(floor, chunk, grid.GetCell(x,y));
                }
            }
        }

        private void DrawCell(FloorData floor, ChunkData chunk, CellData cell)
        {
            Vector3 position = new Vector3(chunk.ChunkX * cellSize * chunk.Grid.GridWidth + cell.CellX * cellSize + cellSize * 0.5f
                                         , floor.FloorIndex * floorHeight
                                         , chunk.ChunkY * cellSize * chunk.Grid.GridHeight + cell.CellY * cellSize + cellSize * 0.5f);
            float size = cellSize * debugCellScale;

            Gizmos.color = Color.violet;

            Gizmos.DrawCube(position, new Vector3(size, size, size));
        }
    }
}

