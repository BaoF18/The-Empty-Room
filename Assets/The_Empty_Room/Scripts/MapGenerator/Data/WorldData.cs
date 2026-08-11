using System.Collections.Generic;
namespace TER.Data
{
    public class WorldData
    {
        private List<FloorData> floors;
        private int seed;

        public IReadOnlyList<FloorData> Floors => floors;
        public int Seed => seed;

        public WorldData(int worldSeed)
        {
            seed = worldSeed;
            floors = new List<FloorData>();
        }

        public void AddFloor(FloorData floor)
        {
            floors.Add(floor);
        }
    }

}

