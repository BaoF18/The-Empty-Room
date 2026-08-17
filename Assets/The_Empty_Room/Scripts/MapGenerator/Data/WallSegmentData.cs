using System.Collections.Generic;

namespace TER.Data
{
    /// <summary>
    /// A continuous section of wall.
    /// </summary>
    public class WallSegmentData
    {
        private readonly List<WallData> walls;

        public IReadOnlyList<WallData> Walls => walls;

        public bool IsHorizontal { get; }

        public bool IsVertical => !IsHorizontal;

        public GridPoint Start { get; }

        public GridPoint End { get; }

        public int Length => walls.Count;

        public WallSegmentData(
            bool isHorizontal,
            GridPoint start,
            GridPoint end)
        {
            IsHorizontal = isHorizontal;
            Start = start;
            End = end;

            walls = new List<WallData>();
        }

        public void AddWall(WallData wall)
        {
            if (wall == null)
            {
                return;
            }

            if (walls.Contains(wall))
            {
                return;
            }

            walls.Add(wall);
        }
    }

    public readonly struct GridPoint
    {
        public int X { get; }

        public int Y { get; }

        public GridPoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public override string ToString()
        {
            return $"({X}, {Y})";
        }
    }
}