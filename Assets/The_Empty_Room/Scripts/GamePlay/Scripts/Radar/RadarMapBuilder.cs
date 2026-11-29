using System.Collections.Generic;
using TER.Data;
using UnityEngine;

namespace TER.Radar
{
    public sealed class RadarMapSnapshot
    {
        public readonly List<Vector2> FloorCenters = new List<Vector2>();
        public readonly List<Vector2> WallStarts = new List<Vector2>();
        public readonly List<Vector2> WallEnds = new List<Vector2>();
        public float CellSize;
    }

    public static class RadarMapBuilder
    {
        public static void Collect(
            WorldData world,
            float cellSize,
            float floorHeight,
            Vector3 playerPosition,
            float range,
            RadarMapSnapshot snapshot)
        {
            Collect(world, cellSize, floorHeight, Vector3.zero, playerPosition, range, snapshot);
        }

        public static void Collect(
            WorldData world,
            float cellSize,
            float floorHeight,
            Vector3 worldOrigin,
            Vector3 playerPosition,
            float range,
            RadarMapSnapshot snapshot)
        {
            snapshot.FloorCenters.Clear();
            snapshot.WallStarts.Clear();
            snapshot.WallEnds.Clear();
            snapshot.CellSize = cellSize;

            if (world == null || cellSize <= 0.01f || floorHeight <= 0.01f)
                return;

            int floorIndex = Mathf.RoundToInt((playerPosition.y - worldOrigin.y) / floorHeight);
            if (floorIndex < 0 || floorIndex >= world.Floors.Count)
                return;

            FloorData floor = world.Floors[floorIndex];
            if (floor == null)
                return;

            Vector2 player = new Vector2(playerPosition.x, playerPosition.z);
            // Include a 1-cell margin because snapshots refresh only when the player changes grid cell.
            float reach = range + cellSize;

            for (int c = 0; c < floor.Chunks.Count; c++)
            {
                ChunkData chunk = floor.Chunks[c];
                if (chunk == null || chunk.Grid == null)
                    continue;

                GridData grid = chunk.Grid;
                float originX = worldOrigin.x + chunk.ChunkX * grid.GridWidth * cellSize;
                float originZ = worldOrigin.z + chunk.ChunkY * grid.GridHeight * cellSize;
                if (DistanceToRectangle(
                        player,
                        originX,
                        originZ,
                        grid.GridWidth * cellSize,
                        grid.GridHeight * cellSize) > reach)
                    continue;

                CollectCells(grid, originX, originZ, cellSize, player, reach, snapshot);
                CollectWalls(grid, originX, originZ, cellSize, player, reach, snapshot);
            }
        }

        private static void CollectCells(
            GridData grid,
            float originX,
            float originZ,
            float cellSize,
            Vector2 player,
            float reach,
            RadarMapSnapshot snapshot)
        {
            float limitSqr = reach * reach;
            for (int x = 0; x < grid.GridWidth; x++)
            {
                for (int y = 0; y < grid.GridHeight; y++)
                {
                    CellData cell = grid.GetCell(x, y);
                    if (!HasWalkableFloor(cell))
                        continue;

                    Vector2 center = new Vector2(
                        originX + (x + 0.5f) * cellSize,
                        originZ + (y + 0.5f) * cellSize);
                    if ((center - player).sqrMagnitude > limitSqr)
                        continue;

                    snapshot.FloorCenters.Add(center);
                }
            }
        }

        private static void CollectWalls(
            GridData grid,
            float originX,
            float originZ,
            float cellSize,
            Vector2 player,
            float reach,
            RadarMapSnapshot snapshot)
        {
            IReadOnlyList<WallData> walls = grid.Walls;
            for (int i = 0; i < walls.Count; i++)
            {
                WallData wall = walls[i];
                if (wall == null || !wall.Exists || wall.CellA == null)
                    continue;

                WallEnds(wall, originX, originZ, cellSize, out Vector2 start, out Vector2 end);
                if (DistanceToSegment(player, start, end) > reach)
                    continue;

                snapshot.WallStarts.Add(start);
                snapshot.WallEnds.Add(end);
            }
        }

        private static void WallEnds(
            WallData wall,
            float originX,
            float originZ,
            float cellSize,
            out Vector2 start,
            out Vector2 end)
        {
            CellData cell = wall.CellA;
            bool horizontal = wall.Direction == Direction.North || wall.Direction == Direction.South;
            if (horizontal)
            {
                int edgeY = wall.Direction == Direction.North ? cell.CellY + 1 : cell.CellY;
                float z = originZ + edgeY * cellSize;
                start = new Vector2(originX + cell.CellX * cellSize, z);
                end = new Vector2(originX + (cell.CellX + 1) * cellSize, z);
                return;
            }

            int edgeX = wall.Direction == Direction.East ? cell.CellX + 1 : cell.CellX;
            float x = originX + edgeX * cellSize;
            start = new Vector2(x, originZ + cell.CellY * cellSize);
            end = new Vector2(x, originZ + (cell.CellY + 1) * cellSize);
        }

        private static bool HasWalkableFloor(CellData cell)
        {
            if (cell == null)
                return false;

            // Story rooms with ReplaceFloorAndCeiling clear cell.Floor because their prefab supplies the floor.
            if (cell.ReplacedBySpecial)
                return cell.Floor == null || cell.Floor.Walkable;

            return cell.Floor != null && cell.Floor.Walkable;
        }

        private static float DistanceToRectangle(Vector2 point, float x, float z, float width, float height)
        {
            float dx = Mathf.Max(Mathf.Max(x - point.x, point.x - (x + width)), 0f);
            float dz = Mathf.Max(Mathf.Max(z - point.y, point.y - (z + height)), 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 edge = end - start;
            float length = edge.sqrMagnitude;
            if (length <= 0.0001f)
                return Vector2.Distance(point, start);

            float t = Mathf.Clamp01(Vector2.Dot(point - start, edge) / length);
            return Vector2.Distance(point, start + edge * t);
        }
    }
}
