using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Resolver
{
    /// <summary>
    /// Resolves the topology of continuous wall segments.
    ///
    /// A connection exists whenever another wall segment
    /// touches the endpoint.
    ///
    /// This includes:
    ///
    /// - straight continuation
    /// - corner
    /// - T junction
    /// - cross junction
    ///
    /// Perpendicular directions are stored separately so
    /// the topology information remains available.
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
                throw new ArgumentNullException(
                    nameof(grid)
                );
            }

            if (segments == null)
            {
                throw new ArgumentNullException(
                    nameof(segments)
                );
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

                if (topology != null)
                {
                    result.Add(topology);
                }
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
            EndpointInfo startInfo =
                AnalyzeEndpoint(
                    segment.Start,
                    segment,
                    allSegments
                );

            EndpointInfo endInfo =
                AnalyzeEndpoint(
                    segment.End,
                    segment,
                    allSegments
                );

            WallTopologyType type =
                DetermineTopology(
                    startInfo,
                    endInfo
                );

            return new WallTopologyData(
                segment,
                type,
                startInfo.PerpendicularConnections,
                endInfo.PerpendicularConnections
            );
        }

        //==================================================
        // Determine Topology
        //==================================================

        private WallTopologyType DetermineTopology(
            EndpointInfo start,
            EndpointInfo end)
        {
            //==================================================
            // Cross
            //
            // At least 3 perpendicular branches at one end.
            //==================================================

            if (start.PerpendicularConnections.Count >= 3 ||
                end.PerpendicularConnections.Count >= 3)
            {
                return WallTopologyType.Cross;
            }

            //==================================================
            // T
            //==================================================

            if (start.PerpendicularConnections.Count >= 2 ||
                end.PerpendicularConnections.Count >= 2)
            {
                return WallTopologyType.T;
            }

            //==================================================
            // Corner
            //
            // One perpendicular branch.
            //==================================================

            if (start.PerpendicularConnections.Count == 1 ||
                end.PerpendicularConnections.Count == 1)
            {
                return WallTopologyType.Corner;
            }

            //==================================================
            // Straight
            //
            // Connections may still exist at both endpoints.
            // They are collinear continuations.
            //==================================================

            return WallTopologyType.Straight;
        }

        //==================================================
        // Analyze Endpoint
        //==================================================

        private EndpointInfo AnalyzeEndpoint(
            GridPoint point,
            WallSegmentData currentSegment,
            List<WallSegmentData> allSegments)
        {
            EndpointInfo result =
                new EndpointInfo();

            foreach (WallSegmentData candidate in allSegments)
            {
                if (candidate == null)
                {
                    continue;
                }

                if (ReferenceEquals(
                    candidate,
                    currentSegment))
                {
                    continue;
                }

                if (!TouchesPoint(
                    candidate,
                    point))
                {
                    continue;
                }

                //==================================================
                // Every touching segment is a connection.
                //==================================================

                result.ConnectionCount++;

                //==================================================
                // Store perpendicular direction separately.
                //==================================================

                if (candidate.IsHorizontal !=
                    currentSegment.IsHorizontal)
                {
                    WallConnectionDirection direction =
                        GetDirectionFromPoint(
                            point,
                            candidate
                        );

                    if (!result.PerpendicularConnections.Contains(
                        direction))
                    {
                        result.PerpendicularConnections.Add(
                            direction
                        );
                    }
                }
            }

            return result;
        }

        //==================================================
        // Touches Point
        //==================================================

        private bool TouchesPoint(
            WallSegmentData segment,
            GridPoint point)
        {
            return PointsEqual(
                       segment.Start,
                       point
                   )
                   ||
                   PointsEqual(
                       segment.End,
                       point
                   );
        }

        //==================================================
        // Get Direction From Point
        //==================================================

        private WallConnectionDirection
            GetDirectionFromPoint(
                GridPoint point,
                WallSegmentData segment)
        {
            //==================================================
            // Horizontal
            //
            // Grid X+
            //     = East
            //
            // Grid X-
            //     = West
            //==================================================

            if (segment.IsHorizontal)
            {
                if (segment.Start.X > point.X)
                {
                    return WallConnectionDirection.East;
                }

                if (segment.End.X > point.X)
                {
                    return WallConnectionDirection.East;
                }

                if (segment.Start.X < point.X)
                {
                    return WallConnectionDirection.West;
                }

                if (segment.End.X < point.X)
                {
                    return WallConnectionDirection.West;
                }
            }

            //==================================================
            // Vertical
            //
            // Grid Y+
            //     = North
            //
            // Grid Y-
            //     = South
            //==================================================

            else
            {
                if (segment.Start.Y > point.Y)
                {
                    return WallConnectionDirection.North;
                }

                if (segment.End.Y > point.Y)
                {
                    return WallConnectionDirection.North;
                }

                if (segment.Start.Y < point.Y)
                {
                    return WallConnectionDirection.South;
                }

                if (segment.End.Y < point.Y)
                {
                    return WallConnectionDirection.South;
                }
            }

            throw new InvalidOperationException(
                $"Could not determine connection direction " +
                $"from point {point} to segment."
            );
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
        // Endpoint Info
        //==================================================

        private class EndpointInfo
        {
            public int ConnectionCount;

            public List<WallConnectionDirection>
                PerpendicularConnections =
                new List<WallConnectionDirection>();
        }
    }
}