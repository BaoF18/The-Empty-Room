using System;
using TER.Data;

namespace TER.Core
{
    public static class WallResolver
    {
        private static int BuildMask(CellData cell)
        {
            if (cell == null)
            {
                throw new ArgumentNullException(nameof(cell));
            }
            int mask = 0;

            if (cell.NorthWall != null && cell.NorthWall.Exists)
                mask |= 1;

            if (cell.EastWall != null && cell.EastWall.Exists)
                mask |= 2;

            if (cell.SouthWall != null && cell.SouthWall.Exists)
                mask |= 4;

            if (cell.WestWall != null && cell.WestWall.Exists)
                mask |= 8;

            return mask;
        }
        public static WallShape Resolve(CellData cell)
        {
            switch (BuildMask(cell))
            {
                case 0:
                    return WallShape.None;

                case 1:
                    return WallShape.North;

                case 2:
                    return WallShape.East;

                case 4:
                    return WallShape.South;

                case 8:
                    return WallShape.West;

                case 5:
                    return WallShape.NorthSouth;

                case 10:
                    return WallShape.EastWest;

                case 3:
                    return WallShape.NorthEast;

                case 6:
                    return WallShape.EastSouth;

                case 12:
                    return WallShape.SouthWest;

                case 9:
                    return WallShape.WestNorth;

                case 7:
                    return WallShape.NorthEastSouth;

                case 14:
                    return WallShape.EastSouthWest;

                case 13:
                    return WallShape.SouthWestNorth;

                case 11:
                    return WallShape.WestNorthEast;

                case 15:
                    return WallShape.Closed;

                default:
                    throw new System.InvalidOperationException(
                        $"Unknown wall mask: {BuildMask(cell)}");
            }
        }
    }
}