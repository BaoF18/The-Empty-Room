namespace TER.Data
{
    /// <summary>
    /// Logical topology information for one wall segment.
    /// </summary>
    public class WallTopologyData
    {
        public WallSegmentData Segment { get; }

        public WallTopologyType Type { get; }

        public bool StartConnected { get; }

        public bool EndConnected { get; }

        public int BranchCount { get; }

        public WallTopologyData(
            WallSegmentData segment,
            WallTopologyType type,
            bool startConnected,
            bool endConnected,
            int branchCount)
        {
            Segment = segment;
            Type = type;
            StartConnected = startConnected;
            EndConnected = endConnected;
            BranchCount = branchCount;
        }
    }
}