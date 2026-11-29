using System.Collections.Generic;
using TER.Data;
using UnityEngine;

namespace TER.Radar
{
    /// <summary>
    /// Cached baked radar map texture for a single floor of a generated world.
    /// Channels: R = walkable floor, G = story/special room, B = crisp wall core, A = soft wall halo.
    /// </summary>
    public sealed class RadarBakedFloorMap
    {
        public Texture2D Texture;
        public Vector2 WorldMinXZ;
        public Vector2 InvWorldSpanXZ;

        public bool IsValid => Texture != null;
    }

    public static class RadarMapBaker
    {
        private const int MinPixelsPerCell = 4;
        private const int TargetPixelsPerCell = 10;
        private const int MaxTextureDimension = 2048;

        private static WorldData cachedWorld;
        private static Vector3 cachedWorldOrigin;
        private static float cachedCellSize;
        private static float cachedWallThickness;
        private static readonly Dictionary<int, RadarBakedFloorMap> floorCache = new Dictionary<int, RadarBakedFloorMap>();

        public static RadarBakedFloorMap GetOrBakeFloor(
            WorldData world,
            int floorIndex,
            float cellSize,
            Vector3 worldOrigin,
            float wallThicknessMeters)
        {
            if (world == null || cellSize <= 0.01f || floorIndex < 0 || floorIndex >= world.Floors.Count)
                return null;

            float clampedWall = Mathf.Clamp(wallThicknessMeters, 0.05f, cellSize * 0.45f);
            bool cacheInvalid =
                cachedWorld != world ||
                (cachedWorldOrigin - worldOrigin).sqrMagnitude > 0.0001f ||
                !Mathf.Approximately(cachedCellSize, cellSize) ||
                !Mathf.Approximately(cachedWallThickness, clampedWall);

            if (cacheInvalid)
            {
                ClearCache();
                cachedWorld = world;
                cachedWorldOrigin = worldOrigin;
                cachedCellSize = cellSize;
                cachedWallThickness = clampedWall;
            }

            if (floorCache.TryGetValue(floorIndex, out RadarBakedFloorMap cached) && cached != null && cached.IsValid)
                return cached;

            RadarBakedFloorMap baked = BakeFloor(world.Floors[floorIndex], cellSize, worldOrigin, clampedWall);
            if (baked != null)
                floorCache[floorIndex] = baked;

            return baked;
        }

        public static void ClearCache()
        {
            foreach (KeyValuePair<int, RadarBakedFloorMap> entry in floorCache)
            {
                if (entry.Value != null && entry.Value.Texture != null)
                    Object.Destroy(entry.Value.Texture);
            }

            floorCache.Clear();
            cachedWorld = null;
        }

        private static RadarBakedFloorMap BakeFloor(
            FloorData floor,
            float cellSize,
            Vector3 worldOrigin,
            float wallThicknessMeters)
        {
            if (floor == null || floor.Chunks == null || floor.Chunks.Count == 0)
                return null;

            int minCellX = int.MaxValue;
            int minCellY = int.MaxValue;
            int maxCellX = int.MinValue;
            int maxCellY = int.MinValue;

            for (int c = 0; c < floor.Chunks.Count; c++)
            {
                ChunkData chunk = floor.Chunks[c];
                if (chunk == null || chunk.Grid == null)
                    continue;

                GridData grid = chunk.Grid;
                int startX = chunk.ChunkX * grid.GridWidth;
                int startY = chunk.ChunkY * grid.GridHeight;
                int endX = startX + grid.GridWidth;
                int endY = startY + grid.GridHeight;

                if (startX < minCellX) minCellX = startX;
                if (startY < minCellY) minCellY = startY;
                if (endX > maxCellX) maxCellX = endX;
                if (endY > maxCellY) maxCellY = endY;
            }

            if (minCellX >= maxCellX || minCellY >= maxCellY)
                return null;

            int totalCellsX = maxCellX - minCellX;
            int totalCellsY = maxCellY - minCellY;
            int maxCells = Mathf.Max(totalCellsX, totalCellsY);

            // Add 1-cell empty margin on all sides so Clamp wrap never smears edge pixels.
            int paddedCells = maxCells + 2;
            int pixelsPerCell = Mathf.Clamp(MaxTextureDimension / Mathf.Max(1, paddedCells), MinPixelsPerCell, TargetPixelsPerCell);
            int padPixels = pixelsPerCell;
            int texWidth = totalCellsX * pixelsPerCell + padPixels * 2;
            int texHeight = totalCellsY * pixelsPerCell + padPixels * 2;

            Color32[] pixels = new Color32[texWidth * texHeight];

            // Wall half-width in pixel space, plus a wider soft halo for holographic glow.
            float wallHalfPx = Mathf.Max(0.75f, (wallThicknessMeters / cellSize) * pixelsPerCell * 0.5f);
            float haloRadiusPx = wallHalfPx + Mathf.Max(1.8f, pixelsPerCell * 0.28f);

            for (int c = 0; c < floor.Chunks.Count; c++)
            {
                ChunkData chunk = floor.Chunks[c];
                if (chunk == null || chunk.Grid == null)
                    continue;

                GridData grid = chunk.Grid;
                int baseCellX = chunk.ChunkX * grid.GridWidth - minCellX;
                int baseCellY = chunk.ChunkY * grid.GridHeight - minCellY;

                RasterizeFloorCells(grid, baseCellX, baseCellY, pixelsPerCell, padPixels, texWidth, texHeight, pixels);
                RasterizeWalls(grid, baseCellX, baseCellY, pixelsPerCell, padPixels, wallHalfPx, haloRadiusPx, texWidth, texHeight, pixels);
            }

            Texture2D texture = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, true, true);
            texture.name = $"RadarBakedFloor_{floor.FloorIndex}";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 4;
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            texture.hideFlags = HideFlags.HideAndDontSave;

            float padWorld = cellSize;
            float worldMinX = worldOrigin.x + minCellX * cellSize - padWorld;
            float worldMinZ = worldOrigin.z + minCellY * cellSize - padWorld;
            float worldSpanX = totalCellsX * cellSize + padWorld * 2f;
            float worldSpanZ = totalCellsY * cellSize + padWorld * 2f;

            return new RadarBakedFloorMap
            {
                Texture = texture,
                WorldMinXZ = new Vector2(worldMinX, worldMinZ),
                InvWorldSpanXZ = new Vector2(1f / Mathf.Max(0.01f, worldSpanX), 1f / Mathf.Max(0.01f, worldSpanZ))
            };
        }

        private static void RasterizeFloorCells(
            GridData grid,
            int baseCellX,
            int baseCellY,
            int pixelsPerCell,
            int padPixels,
            int texWidth,
            int texHeight,
            Color32[] pixels)
        {
            for (int x = 0; x < grid.GridWidth; x++)
            {
                for (int y = 0; y < grid.GridHeight; y++)
                {
                    CellData cell = grid.GetCell(x, y);
                    if (!HasWalkableFloor(cell))
                        continue;

                    byte storyValue = cell.ReplacedBySpecial ? (byte)255 : (byte)0;
                    int pxStart = Mathf.Clamp(padPixels + (baseCellX + x) * pixelsPerCell, 0, texWidth);
                    int pyStart = Mathf.Clamp(padPixels + (baseCellY + y) * pixelsPerCell, 0, texHeight);
                    int pxEnd = Mathf.Clamp(pxStart + pixelsPerCell, 0, texWidth);
                    int pyEnd = Mathf.Clamp(pyStart + pixelsPerCell, 0, texHeight);

                    for (int py = pyStart; py < pyEnd; py++)
                    {
                        int rowOffset = py * texWidth;
                        for (int px = pxStart; px < pxEnd; px++)
                        {
                            Color32 current = pixels[rowOffset + px];
                            current.r = 255;
                            if (storyValue > current.g)
                                current.g = storyValue;
                            pixels[rowOffset + px] = current;
                        }
                    }
                }
            }
        }

        private static void RasterizeWalls(
            GridData grid,
            int baseCellX,
            int baseCellY,
            int pixelsPerCell,
            int padPixels,
            float wallHalfPx,
            float haloRadiusPx,
            int texWidth,
            int texHeight,
            Color32[] pixels)
        {
            IReadOnlyList<WallData> walls = grid.Walls;
            int searchMargin = Mathf.CeilToInt(haloRadiusPx) + 1;

            for (int i = 0; i < walls.Count; i++)
            {
                WallData wall = walls[i];
                if (wall == null || !wall.Exists || wall.CellA == null)
                    continue;

                GetWallEndpointsPx(
                    wall,
                    baseCellX,
                    baseCellY,
                    pixelsPerCell,
                    padPixels,
                    out Vector2 startPx,
                    out Vector2 endPx);

                int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(startPx.x, endPx.x)) - searchMargin);
                int maxX = Mathf.Min(texWidth - 1, Mathf.CeilToInt(Mathf.Max(startPx.x, endPx.x)) + searchMargin);
                int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(startPx.y, endPx.y)) - searchMargin);
                int maxY = Mathf.Min(texHeight - 1, Mathf.CeilToInt(Mathf.Max(startPx.y, endPx.y)) + searchMargin);

                Vector2 segment = endPx - startPx;
                float segLenSqr = Mathf.Max(0.0001f, segment.sqrMagnitude);

                for (int py = minY; py <= maxY; py++)
                {
                    float cy = py + 0.5f;
                    int rowOffset = py * texWidth;
                    for (int px = minX; px <= maxX; px++)
                    {
                        float cx = px + 0.5f;
                        float dx = cx - startPx.x;
                        float dy = cy - startPx.y;
                        float t = Mathf.Clamp01((dx * segment.x + dy * segment.y) / segLenSqr);
                        float nearX = startPx.x + segment.x * t;
                        float nearY = startPx.y + segment.y * t;
                        float dist = Mathf.Sqrt((cx - nearX) * (cx - nearX) + (cy - nearY) * (cy - nearY));

                        if (dist > haloRadiusPx)
                            continue;

                        // Anti-aliased wall core (capsule SDF eliminates corner gaps at L/T/+ junctions).
                        float coreAlpha = Mathf.Clamp01(wallHalfPx + 0.6f - dist);
                        float haloAlpha = Mathf.Clamp01(1f - dist / haloRadiusPx);
                        haloAlpha *= haloAlpha;

                        byte bVal = (byte)Mathf.RoundToInt(coreAlpha * 255f);
                        byte aVal = (byte)Mathf.RoundToInt(haloAlpha * 255f);

                        Color32 current = pixels[rowOffset + px];
                        if (bVal > current.b)
                            current.b = bVal;
                        if (aVal > current.a)
                            current.a = aVal;
                        pixels[rowOffset + px] = current;
                    }
                }
            }
        }

        private static void GetWallEndpointsPx(
            WallData wall,
            int baseCellX,
            int baseCellY,
            int pixelsPerCell,
            int padPixels,
            out Vector2 startPx,
            out Vector2 endPx)
        {
            CellData cell = wall.CellA;
            bool horizontal = wall.Direction == Direction.North || wall.Direction == Direction.South;
            if (horizontal)
            {
                int edgeY = wall.Direction == Direction.North ? cell.CellY + 1 : cell.CellY;
                float py = padPixels + (baseCellY + edgeY) * pixelsPerCell;
                startPx = new Vector2(padPixels + (baseCellX + cell.CellX) * pixelsPerCell, py);
                endPx = new Vector2(padPixels + (baseCellX + cell.CellX + 1) * pixelsPerCell, py);
                return;
            }

            int edgeX = wall.Direction == Direction.East ? cell.CellX + 1 : cell.CellX;
            float px = padPixels + (baseCellX + edgeX) * pixelsPerCell;
            startPx = new Vector2(px, padPixels + (baseCellY + cell.CellY) * pixelsPerCell);
            endPx = new Vector2(px, padPixels + (baseCellY + cell.CellY + 1) * pixelsPerCell);
        }

        private static bool HasWalkableFloor(CellData cell)
        {
            if (cell == null)
                return false;

            if (cell.ReplacedBySpecial)
                return cell.Floor == null || cell.Floor.Walkable;

            return cell.Floor != null && cell.Floor.Walkable;
        }
    }
}
