using System;

namespace TER.Puzzles.Pouring
{
    [Serializable]
    public class PouringVesselConfig
    {
        public string Id;
        public string DisplayName;
        public int Capacity = 8;
        public int StartAmount;
    }
}
