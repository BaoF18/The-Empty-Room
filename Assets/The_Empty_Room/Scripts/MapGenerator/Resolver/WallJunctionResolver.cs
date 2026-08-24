using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Resolver
{
    /// <summary>
    /// Finds grid points where two or more walls meet.
    ///
    /// A junction is represented by one small square
    /// connector prefab.
    /// </summary>
    public class WallJunctionResolver
    {
        public List<GridPoint> Resolve(
            GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            Dictionary<GridPoint, int> connections =
                new Dictionary<GridPoint, int>();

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

                GridPoint start =
                    GetStartPoint(wall);

                GridPoint end =
                    GetEndPoint(wall);

                AddConnection(
                    connections,
                    start
                );

                AddConnection(
                    connections,
                    end
                );
            }

            List<GridPoint> junctions =
                new List<GridPoint>();

            foreach (
                KeyValuePair<GridPoint, int> pair
                in connections)
            {
                // Two or more wall endpoints
                // meet at this point.
                if (pair.Value >= 2)
                {
                    junctions.Add(pair.Key);
                }
            }

            return junctions;
        }

        private void AddConnection(
            Dictionary<GridPoint, int> connections,
            GridPoint point)
        {
            if (connections.ContainsKey(point))
            {
                connections[point]++;
            }
            else
            {
                connections.Add(point, 1);
            }
        }

        private bool IsHorizontal(
            WallData wall)
        {
            return wall.Direction == Direction.North ||
                   wall.Direction == Direction.South;
        }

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