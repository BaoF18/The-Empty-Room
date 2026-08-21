using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Resolver
{
    /// <summary>
    /// Groups individual WallData objects into continuous wall segments.
    ///
    /// Pipeline:
    ///
    /// WallData
    ///     ↓
    /// WallSegmentData
    ///
    /// This resolver does NOT decide prefab type.
    /// It only determines which individual walls belong
    /// to the same continuous wall segment.
    /// </summary>
    public class WallResolver
    {
        //==================================================
        // Resolve
        //==================================================

        public List<WallSegmentData> Resolve(
            GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(
                    nameof(grid));
            }

            List<WallSegmentData> result =
                new List<WallSegmentData>();

            HashSet<WallData> visited =
                new HashSet<WallData>();

            foreach (WallData wall in grid.Walls)
            {
                if (wall == null)
                {
                    continue;
                }

                if (!wall.Exists)
                {
                    continue;
                }

                if (visited.Contains(wall))
                {
                    continue;
                }

                WallSegmentData segment =
                    BuildSegment(
                        wall,
                        grid.Walls,
                        visited
                    );

                if (segment != null &&
                    segment.Length > 0)
                {
                    result.Add(segment);
                }
            }

            return result;
        }

        //==================================================
        // Build Segment
        //==================================================

        private WallSegmentData BuildSegment(
            WallData startWall,
            IReadOnlyList<WallData> allWalls,
            HashSet<WallData> visited)
        {
            bool isHorizontal =
                IsHorizontal(startWall);

            List<WallData> segmentWalls =
                new List<WallData>();

            Queue<WallData> queue =
                new Queue<WallData>();

            queue.Enqueue(startWall);
            visited.Add(startWall);

            while (queue.Count > 0)
            {
                WallData current =
                    queue.Dequeue();

                segmentWalls.Add(current);

                GridPoint currentStart =
                    GetStartPoint(current);

                GridPoint currentEnd =
                    GetEndPoint(current);

                foreach (WallData candidate in allWalls)
                {
                    if (candidate == null)
                    {
                        continue;
                    }

                    if (!candidate.Exists)
                    {
                        continue;
                    }

                    if (visited.Contains(candidate))
                    {
                        continue;
                    }

                    //==================================================
                    // Only merge walls with the same orientation.
                    //==================================================

                    if (IsHorizontal(candidate) !=
                        isHorizontal)
                    {
                        continue;
                    }

                    GridPoint candidateStart =
                        GetStartPoint(candidate);

                    GridPoint candidateEnd =
                        GetEndPoint(candidate);

                    //==================================================
                    // Two walls belong to the same continuous segment
                    // when their endpoints touch.
                    //==================================================

                    if (PointsEqual(
                            currentStart,
                            candidateStart) ||
                        PointsEqual(
                            currentStart,
                            candidateEnd) ||
                        PointsEqual(
                            currentEnd,
                            candidateStart) ||
                        PointsEqual(
                            currentEnd,
                            candidateEnd))
                    {
                        visited.Add(candidate);
                        queue.Enqueue(candidate);
                    }
                }
            }

            //==================================================
            // Calculate segment boundaries.
            //==================================================

            if (segmentWalls.Count == 0)
            {
                return null;
            }

            GridPoint segmentStart;
            GridPoint segmentEnd;

            if (isHorizontal)
            {
                int y =
                    GetStartPoint(segmentWalls[0]).Y;

                int minX =
                    int.MaxValue;

                int maxX =
                    int.MinValue;

                foreach (WallData wall in segmentWalls)
                {
                    GridPoint a =
                        GetStartPoint(wall);

                    GridPoint b =
                        GetEndPoint(wall);

                    minX =
                        Math.Min(
                            minX,
                            Math.Min(a.X, b.X)
                        );

                    maxX =
                        Math.Max(
                            maxX,
                            Math.Max(a.X, b.X)
                        );
                }

                segmentStart =
                    new GridPoint(
                        minX,
                        y
                    );

                segmentEnd =
                    new GridPoint(
                        maxX,
                        y
                    );
            }
            else
            {
                int x =
                    GetStartPoint(segmentWalls[0]).X;

                int minY =
                    int.MaxValue;

                int maxY =
                    int.MinValue;

                foreach (WallData wall in segmentWalls)
                {
                    GridPoint a =
                        GetStartPoint(wall);

                    GridPoint b =
                        GetEndPoint(wall);

                    minY =
                        Math.Min(
                            minY,
                            Math.Min(a.Y, b.Y)
                        );

                    maxY =
                        Math.Max(
                            maxY,
                            Math.Max(a.Y, b.Y)
                        );
                }

                segmentStart =
                    new GridPoint(
                        x,
                        minY
                    );

                segmentEnd =
                    new GridPoint(
                        x,
                        maxY
                    );
            }

            //==================================================
            // Create WallSegmentData
            //==================================================

            WallSegmentData segment =
                new WallSegmentData(
                    isHorizontal,
                    segmentStart,
                    segmentEnd
                );

            //==================================================
            // Add all walls
            //==================================================

            foreach (WallData wall in segmentWalls)
            {
                segment.AddWall(wall);
            }

            return segment;
        }

        //==================================================
        // Is Horizontal
        //==================================================

        private bool IsHorizontal(
            WallData wall)
        {
            return wall.Direction ==
                       Direction.North ||
                   wall.Direction ==
                       Direction.South;
        }

        //==================================================
        // Start Point
        //==================================================

        private GridPoint GetStartPoint(
            WallData wall)
        {
            CellData cell =
                wall.CellA;

            if (IsHorizontal(wall))
            {
                int y =
                    wall.Direction ==
                        Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX,
                    y
                );
            }

            int x =
                wall.Direction ==
                    Direction.East
                    ? cell.CellX + 1
                    : cell.CellX;

            return new GridPoint(
                x,
                cell.CellY
            );
        }

        //==================================================
        // End Point
        //==================================================

        private GridPoint GetEndPoint(
            WallData wall)
        {
            CellData cell =
                wall.CellA;

            if (IsHorizontal(wall))
            {
                int y =
                    wall.Direction ==
                        Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX + 1,
                    y
                );
            }
            int x =
                wall.Direction ==
                    Direction.East
                    ? cell.CellX + 1
                    : cell.CellX;

            return new GridPoint(
                x,
                cell.CellY + 1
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
    }
}