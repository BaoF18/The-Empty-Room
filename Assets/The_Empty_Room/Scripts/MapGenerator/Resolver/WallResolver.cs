using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Resolver
{
    /// <summary>
    /// Resolves individual walls into the minimum number
    /// of prefab states required by the wall builder.
    ///
    /// NoConnection
    /// OneConnection
    /// TwoConnections
    /// Junction
    /// </summary>
    public class WallResolver
    {
        //==================================================
        // Resolve
        //==================================================

        public List<WallResolvedData> Resolve(GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            List<WallResolvedData> result =
                new List<WallResolvedData>();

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

                WallResolvedData resolved =
                    ResolveWall(grid, wall);

                result.Add(resolved);
            }

            return result;
        }

        //==================================================
        // Resolve Wall
        //==================================================

        private WallResolvedData ResolveWall(
            GridData grid,
            WallData wall)
        {
            GridPoint start =
                GetStartPoint(wall);

            GridPoint end =
                GetEndPoint(wall);

            bool startConnected =
                HasPerpendicularConnection(
                    grid,
                    wall,
                    start
                );

            bool endConnected =
                HasPerpendicularConnection(
                    grid,
                    wall,
                    end
                );

            WallPieceType type;

            if (!startConnected && !endConnected)
            {
                type = WallPieceType.NoConnection;
            }
            else if (startConnected && endConnected)
            {
                type = WallPieceType.TwoConnections;
            }
            else
            {
                type = WallPieceType.OneConnection;
            }

            return new WallResolvedData(
                wall,
                type,
                startConnected,
                endConnected
            );
        }

        //==================================================
        // Check Perpendicular Connection
        //==================================================

        private bool HasPerpendicularConnection(
            GridData grid,
            WallData currentWall,
            GridPoint point)
        {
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

                if (ReferenceEquals(
                    wall,
                    currentWall))
                {
                    continue;
                }

                if (IsHorizontal(wall) ==
                    IsHorizontal(currentWall))
                {
                    continue;
                }

                GridPoint start =
                    GetStartPoint(wall);

                GridPoint end =
                    GetEndPoint(wall);

                if (start.Equals(point) ||
                    end.Equals(point))
                {
                    return true;
                }
            }

            return false;
        }

        //==================================================
        // Is Horizontal
        //==================================================

        private bool IsHorizontal(
            WallData wall)
        {
            return wall.Direction == Direction.North ||
                   wall.Direction == Direction.South;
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
                    wall.Direction == Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX,
                    y
                );
            }

            int x =
                wall.Direction == Direction.East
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
                    wall.Direction == Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX + 1,
                    y
                );
            }

            int x =
                wall.Direction == Direction.East
                    ? cell.CellX + 1
                    : cell.CellX;

            return new GridPoint(
                x,
                cell.CellY + 1
            );
        }
    }
}