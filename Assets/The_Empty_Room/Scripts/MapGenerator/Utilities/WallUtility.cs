using TER.Data;

namespace TER.Utilities
{
    public static class WallUtility
    {
        /// <summary>
        /// Returns the opposite direction.
        /// </summary>
        public static Direction GetOppositeDirection(Direction direction)
        {
            switch (direction)
            {
                case Direction.North:
                    return Direction.South;

                case Direction.South:
                    return Direction.North;

                case Direction.East:
                    return Direction.West;

                case Direction.West:
                    return Direction.East;

                default:
                    throw new System.ArgumentOutOfRangeException(
                        nameof(direction),
                        direction,
                        "Unknown direction.");
            }
        }
        /// <summary>
        /// Returns the wall on the specified side of a cell.
        /// </summary>
        public static WallData GetWall(CellData cell, Direction direction)
        {
            switch (direction)
            {
                case Direction.North:
                    return cell.NorthWall;

                case Direction.South:
                    return cell.SouthWall;

                case Direction.East:
                    return cell.EastWall;

                case Direction.West:
                    return cell.WestWall;

                default:
                    throw new System.ArgumentOutOfRangeException(
                        nameof(direction),
                        direction,
                        "Unknown direction.");
            }
        }

        /// <summary>
        /// Assigns a wall to one side of a cell.
        /// </summary>
        public static void SetWall(CellData cell, Direction direction, WallData wall)
        {
            switch (direction)
            {
                case Direction.North:
                    cell.NorthWall = wall;
                    break;

                case Direction.South:
                    cell.SouthWall = wall;
                    break;

                case Direction.East:
                    cell.EastWall = wall;
                    break;

                case Direction.West:
                    cell.WestWall = wall;
                    break;

                default:
                    throw new System.ArgumentOutOfRangeException(
                        nameof(direction),
                        direction,
                        "Unknown direction.");
            }
        }
        /// <summary>
        /// Creates a wall shared by two neighbouring cells.
        /// If the wall already exists, returns the existing wall.
        /// </summary>
        public static WallData CreateWall(GridData grid, CellData cell, CellData neighbour, Direction direction)
        {
            if (grid == null)
            {
                throw new System.ArgumentNullException(nameof(grid));
            }
            if (cell == null)
            {
                throw new System.ArgumentNullException(nameof(cell));
            }
            WallData wall = GetWall(cell, direction);

            if (wall != null)
            {
                return wall;
            }

            wall = new WallData(cell, neighbour, direction);

            grid.AddWall(wall);

            SetWall(cell, direction, wall);



            if (neighbour != null)
            {
                Direction opposite = GetOppositeDirection(direction);
                WallData neighbourWall = GetWall(neighbour, opposite);

                if (neighbourWall != null)
                {
                    throw new System.InvalidOperationException("Neighbour already contains another wall.");
                }

                SetWall(neighbour, opposite, wall);
            }

            return wall;
        }
        public static void RemoveWall(CellData cell, Direction direction)
        {
            WallData wall = GetWall(cell, direction);

            if (wall == null)
            {
                throw new System.InvalidOperationException(
                    "Wall does not exist.");
            }

            wall.Exists = false;
        }
    }
}