using UnityEngine;
namespace TER.Data
{
    public class ChunkData
    {
        private int chunkX;
        private int chunkY;
        private GridData grid;


        public int ChunkX => chunkX;
        public int ChunkY => chunkY;
        public GridData Grid => grid;
        //Constructor
        public ChunkData(int chunkX, int chunkY, int size)
        {
            this.chunkX = chunkX;
            this.chunkY = chunkY;
            grid = new GridData(size,size);
        }
    }
}
