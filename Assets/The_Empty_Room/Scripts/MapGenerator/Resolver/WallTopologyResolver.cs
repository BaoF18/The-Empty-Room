using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Resolver
{
    /// <summary>
    /// Resolves topology of continuous wall segments.
    ///
    /// WallResolver:
    ///     WallData -> WallSegmentData
    ///
    /// WallTopologyResolver:
    ///     WallSegmentData -> WallTopologyData
    ///
    /// Topology is determined from actual wall connections
    /// at the endpoints of a segment.
    ///
    /// A perpendicular wall crossing the middle of a long
    /// segment is NOT counted as a branch of the whole segment.
    /// </summary>
    public class WallTopologyResolver
    {
        //==================================================
        // Resolve
        //==================================================

        public List<WallTopologyData> Resolve(
            GridData grid,
            List<WallSegmentData> segments)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (segments == null)
            {
                throw new ArgumentNullException(nameof(segments));
            }

            List<WallTopologyData> result =
                new List<WallTopologyData>();

            foreach (WallSegmentData segment in segments)
            {
                if (segment == null)
                {
                    continue;
                }

                WallTopologyData topology =
                    ResolveSegment(
                        segment,
                        segments
                    );

                result.Add(topology);
            }

            return result;
        }

        //==================================================
        // Resolve Segment
        //==================================================

        private WallTopologyData ResolveSegment(
            WallSegmentData segment,
            List<WallSegmentData> allSegments)
        {
            //==================================================
            // Endpoint connections
            //==================================================

            List<WallConnectionDirection> startConnections =
                GetConnectionsAtPoint(
                    segment.Start,
                    segment,
                    allSegments
                );

            List<WallConnectionDirection> endConnections =
                GetConnectionsAtPoint(
                    segment.End,
                    segment,
                    allSegments
                );

            bool startConnected =
                startConnections.Count > 0;

            bool endConnected =
                endConnections.Count > 0;

            //==================================================
            // Branch count
            //
            // IMPORTANT:
            //
            // Count branches at the ENDPOINTS only.
            //
            // We do NOT count every segment intersecting
            // the middle of a long wall.
            //==================================================

            int branchCount =
                startConnections.Count +
                endConnections.Count;

            //==================================================
            // Determine topology
            //==================================================

            WallTopologyType type =
                DetermineTopology(
                    segment,
                    startConnections,
                    endConnections
                );

            return new WallTopologyData(
                segment,
                type,
                startConnected,
                endConnected,
                branchCount
            );
        }

        //==================================================
        // Determine Topology
        //==================================================

        private WallTopologyType DetermineTopology(
            WallSegmentData segment,
            List<WallConnectionDirection> startConnections,
            List<WallConnectionDirection> endConnections)
        {
            int startCount =
                startConnections.Count;

            int endCount =
                endConnections.Count;

            //==================================================
            // Cross
            //
            // Four directions meet at one endpoint.
            //==================================================

            if (startCount >= 3 ||
                endCount >= 3)
            {
                return WallTopologyType.Cross;
            }

            //==================================================
            // T
            //
            // Two additional directions meet the endpoint
            // of this segment.
            //==================================================

            if (startCount == 2 ||
                endCount == 2)
            {
                return WallTopologyType.T;
            }

            //==================================================
            // Corner
            //
            // Both endpoints connect to perpendicular walls.
            //
            // Example:
            //
            // ─────┐
            //      │
            //
            //==================================================

            if (startCount == 1 &&
                endCount == 1)
            {
                WallConnectionDirection startDirection =
                    startConnections[0];

                WallConnectionDirection endDirection =
                    endConnections[0];

                if (ArePerpendicular(
                    GetSegmentDirection(segment),
                    startDirection))
                {
                    return WallTopologyType.Corner;
                }

                if (ArePerpendicular(
                    GetSegmentDirection(segment),
                    endDirection))
                {
                    return WallTopologyType.Corner;
                }
            }

            //==================================================
            // Straight
            //
            // Examples:
            //
            // ─────────────
            //
            // ────────┬────
            //
            //==================================================

            return WallTopologyType.Straight;
        }

        //==================================================
        // Get Connections At Point
        //==================================================

        private List<WallConnectionDirection>
            GetConnectionsAtPoint(
                GridPoint point,
                WallSegmentData currentSegment,
                List<WallSegmentData> allSegments)
        {
            List<WallConnectionDirection> connections =
                new List<WallConnectionDirection>();

            foreach (WallSegmentData segment in allSegments)
            {
                if (segment == null)
                {
                    continue;
                }

                if (ReferenceEquals(
                    segment,
                    currentSegment))
                {
                    continue;
                }

                //==================================================
                // Segment starts at this point
                //==================================================

                if (PointsEqual(
                    segment.Start,
                    point))
                {
                    AddConnectionDirection(
                        point,
                        segment,
                        connections
                    );
                }

                //==================================================
                // Segment ends at this point
                //==================================================

                if (PointsEqual(
                    segment.End,
                    point))
                {
                    AddConnectionDirection(
                        point,
                        segment,
                        connections
                    );
                }
            }

            return connections;
        }

        //==================================================
        // Add Connection Direction
        //==================================================

        private void AddConnectionDirection(
            GridPoint point,
            WallSegmentData segment,
            List<WallConnectionDirection> connections)
        {
            WallConnectionDirection direction =
                GetDirectionFromPoint(
                    point,
                    segment
                );

            if (!connections.Contains(direction))
            {
                connections.Add(direction);
            }
        }

        //==================================================
        // Get Direction From Point
        //==================================================

        private WallConnectionDirection
            GetDirectionFromPoint(
                GridPoint point,
                WallSegmentData segment)
        {
            if (segment.IsHorizontal)
            {
                // Segment goes right from point
                if (segment.Start.X == point.X)
                {
                    return WallConnectionDirection.East;
                }

                // Segment goes left from point
                return WallConnectionDirection.West;
            }

            // Segment goes up from point
            if (segment.Start.Y == point.Y)
            {
                return WallConnectionDirection.North;
            }

            // Segment goes down from point
            return WallConnectionDirection.South;
        }

        //==================================================
        // Segment Direction
        //==================================================

        private WallConnectionDirection
            GetSegmentDirection(
                WallSegmentData segment)
        {
            if (segment.IsHorizontal)
            {
                return WallConnectionDirection.East;
            }

            return WallConnectionDirection.North;
        }

        //==================================================
        // Perpendicular
        //==================================================

        private bool ArePerpendicular(
            WallConnectionDirection a,
            WallConnectionDirection b)
        {
            bool aHorizontal =
                a == WallConnectionDirection.East ||
                a == WallConnectionDirection.West;

            bool bHorizontal =
                b == WallConnectionDirection.East ||
                b == WallConnectionDirection.West;

            return aHorizontal != bHorizontal;
        }

        //==================================================
        // Point Compare
        //==================================================

        private bool PointsEqual(
            GridPoint a,
            GridPoint b)
        {
            return a.X == b.X &&
                   a.Y == b.Y;
        }

        //==================================================
        // Connection Direction
        //==================================================

        private enum WallConnectionDirection
        {
            North,
            South,
            East,
            West
        }
    }
}