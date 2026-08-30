using System.Collections.Generic;

namespace TER.Data
{
    public class FloorData
    {
        private readonly int floorIndex;
        private readonly List<ChunkData> chunks;

        public int FloorIndex =>
            floorIndex;

        public IReadOnlyList<ChunkData> Chunks =>
            chunks;

        public FloorData(int index)
        {
            floorIndex = index;

            chunks =
                new List<ChunkData>();
        }

        public void AddChunk(
            ChunkData chunk)
        {
            if (chunk == null)
                return;

            chunks.Add(chunk);
        }
    }
}