using System;
using TER.Data;

namespace TER.Utilities
{
    public static class DirectionUtility
    {
        /// <summary>
        /// Returns all four cardinal directions.
        /// </summary>
        public static Direction[] GetAllDirections()
        {
            return new[]
            {
                Direction.North,
                Direction.East,
                Direction.South,
                Direction.West
            };
        }

        /// <summary>
        /// Returns the grid offset for a direction.
        /// </summary>
        public static (int x, int y) GetOffset(Direction direction)
        {
            switch (direction)
            {
                case Direction.North:
                    return (0, 1);

                case Direction.East:
                    return (1, 0);

                case Direction.South:
                    return (0, -1);

                case Direction.West:
                    return (-1, 0);

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(direction),
                        direction,
                        "Unknown direction.");
            }
        }

        public static Direction GetDirection(CellData from, CellData to)
        {
            int dx = to.CellX - from.CellX;
            int dy = to.CellY - from.CellY;

            if (dx == 1 && dy == 0)
                return Direction.East;

            if (dx == -1 && dy == 0)
                return Direction.West;

            if (dx == 0 && dy == 1)
                return Direction.North;

            if (dx == 0 && dy == -1)
                return Direction.South;

            throw new System.InvalidOperationException(
                "Cells are not neighbours.");
        }
    }
}