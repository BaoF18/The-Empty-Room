namespace TER.Data
{
    public class ChunkData
    {
        private readonly int chunkX;
        private readonly int chunkY;
        private readonly GridData grid;

        public int ChunkX => chunkX;
        public int ChunkY => chunkY;
        public GridData Grid => grid;

        public ChunkData(
            int chunkX,
            int chunkY,
            int size)
        {
            this.chunkX = chunkX;
            this.chunkY = chunkY;

            grid =
                new GridData(
                    size,
                    size);
        }
    }
}