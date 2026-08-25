using System.Collections.Generic;

namespace TER.Data
{
    /// <summary>
    /// Complete topology information for one wall segment.
    /// </summary>
    public class WallTopologyData
    {
        //==================================================
        // Segment
        //==================================================

        public WallSegmentData Segment { get; }

        //==================================================
        // Type
        //==================================================

        public WallTopologyType Type { get; }

        //==================================================
        // Connections
        //==================================================

        public IReadOnlyList<WallConnectionDirection>
            StartConnections
        { get; }

        public IReadOnlyList<WallConnectionDirection>
            EndConnections
        { get; }

        //==================================================
        // Convenience
        //==================================================

        public bool StartConnected =>
            StartConnections.Count > 0;

        public bool EndConnected =>
            EndConnections.Count > 0;

        public int BranchCount =>
            StartConnections.Count +
            EndConnections.Count;

        //==================================================
        // Constructor
        //==================================================

        public WallTopologyData(
            WallSegmentData segment,
            WallTopologyType type,
            List<WallConnectionDirection> startConnections,
            List<WallConnectionDirection> endConnections)
        {
            Segment = segment;
            Type = type;

            StartConnections =
                new List<WallConnectionDirection>(
                    startConnections
                );

            EndConnections =
                new List<WallConnectionDirection>(
                    endConnections
                );
        }
    }
}