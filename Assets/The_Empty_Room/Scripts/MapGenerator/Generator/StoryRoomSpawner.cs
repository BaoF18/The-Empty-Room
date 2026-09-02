using System;
using System.Collections.Generic;
using TER.Data;
using UnityEngine;

namespace TER.Generator
{
    public class StoryRoomSpawner : MonoBehaviour
    {
        //==================================================
        // Settings
        //==================================================

        [Header("Story Rooms")]

        [SerializeField]
        private List<StoryRoomSpawnData> rooms =
            new List<StoryRoomSpawnData>();

        //==================================================
        // World
        //==================================================

        [Header("World")]

        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float floorHeight = 5f;

        //==================================================
        // Random
        //==================================================

        [Header("Random")]

        [SerializeField]
        private int seed = 54321;

        private System.Random random;

        //==================================================
        // Runtime
        //==================================================

        private readonly HashSet<OccupiedCell> occupiedCells =
            new HashSet<OccupiedCell>();

        private readonly HashSet<string> spawnedOnce =
            new HashSet<string>();

        //==================================================
        // Unity
        //==================================================

        private void Awake()
        {
            random =
                new System.Random(seed);
        }

        //==================================================
        // Spawn
        //==================================================

        public void Spawn(
            WorldData world)
        {
            if (world == null)
            {
                Debug.LogError(
                    "StoryRoomSpawner requires WorldData."
                );

                return;
            }

            if (rooms == null ||
                rooms.Count == 0)
            {
                return;
            }

            occupiedCells.Clear();
            spawnedOnce.Clear();

            foreach (
                StoryRoomSpawnData definition
                in rooms)
            {
                if (definition == null)
                {
                    continue;
                }

                SpawnDefinition(
                    world,
                    definition
                );
            }
        }

        //==================================================
        // Spawn Definition
        //==================================================

        private void SpawnDefinition(
            WorldData world,
            StoryRoomSpawnData definition)
        {
            if (definition.SpawnOnce)
            {
                SpawnSingle(
                    world,
                    definition
                );

                return;
            }

            int min =
                Mathf.Max(
                    1,
                    definition.MinSpawnCount
                );

            int max =
                Mathf.Max(
                    min,
                    definition.MaxSpawnCount
                );

            int count =
                random.Next(
                    min,
                    max + 1
                );

            int spawned = 0;

            for (
                int i = 0;
                i < count;
                i++)
            {
                if (TrySpawn(
                        world,
                        definition))
                {
                    spawned++;
                }
            }

            if (spawned < count)
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.Id}' " +
                    $"could only spawn {spawned}/{count}."
                );
            }
        }

        //==================================================
        // Spawn Single
        //==================================================

        private void SpawnSingle(
            WorldData world,
            StoryRoomSpawnData definition)
        {
            if (spawnedOnce.Contains(
                    definition.Id))
            {
                return;
            }

            if (TrySpawn(
                    world,
                    definition))
            {
                spawnedOnce.Add(
                    definition.Id
                );
            }
            else
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.Id}' " +
                    $"could not be spawned."
                );
            }
        }

        //==================================================
        // Try Spawn
        //==================================================

        private bool TrySpawn(
            WorldData world,
            StoryRoomSpawnData definition)
        {
            if (definition.Prefab == null)
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.Id}' " +
                    $"has no prefab."
                );

                return false;
            }

            if (!TryFindLocation(
                    world,
                    definition,
                    out FloorData floor,
                    out ChunkData chunk,
                    out int startX,
                    out int startY))
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.Id}' " +
                    $"has no available location."
                );

                return false;
            }

            if (!TryReserveCells(
                    floor.FloorIndex,
                    chunk.ChunkX,
                    chunk.ChunkY,
                    startX,
                    startY,
                    definition.Width,
                    definition.Height))
            {
                return false;
            }

            ApplyToGrid(
                chunk.Grid,
                startX,
                startY,
                definition.Width,
                definition.Height
            );

            SpawnPrefab(
                definition,
                floor.FloorIndex,
                chunk,
                startX,
                startY
            );

            return true;
        }

        //==================================================
        // Find Location
        //==================================================

        private bool TryFindLocation(
            WorldData world,
            StoryRoomSpawnData definition,
            out FloorData resultFloor,
            out ChunkData resultChunk,
            out int resultX,
            out int resultY)
        {
            resultFloor = null;
            resultChunk = null;
            resultX = 0;
            resultY = 0;

            FloorData floor =
                FindFloor(
                    world,
                    definition.FloorIndex
                );

            if (floor == null)
            {
                return false;
            }

            List<ChunkData> candidates =
                new List<ChunkData>();

            if (definition.RandomChunk)
            {
                foreach (
                    ChunkData chunk
                    in floor.Chunks)
                {
                    candidates.Add(chunk);
                }

                Shuffle(candidates);
            }
            else
            {
                ChunkData chunk =
                    FindChunk(
                        floor,
                        definition.ChunkX,
                        definition.ChunkY
                    );

                if (chunk == null)
                {
                    return false;
                }

                candidates.Add(chunk);
            }

            foreach (
                ChunkData chunk
                in candidates)
            {
                if (TryFindCell(
                        floor,
                        chunk,
                        definition,
                        out int x,
                        out int y))
                {
                    resultFloor = floor;
                    resultChunk = chunk;
                    resultX = x;
                    resultY = y;

                    return true;
                }
            }

            return false;
        }

        //==================================================
        // Find Cell
        //==================================================

        private bool TryFindCell(
            FloorData floor,
            ChunkData chunk,
            StoryRoomSpawnData definition,
            out int resultX,
            out int resultY)
        {
            resultX = 0;
            resultY = 0;

            int maxX =
                chunk.Grid.GridWidth -
                definition.Width;

            int maxY =
                chunk.Grid.GridHeight -
                definition.Height;

            if (maxX < 0 ||
                maxY < 0)
            {
                return false;
            }

            if (!definition.RandomPosition)
            {
                if (definition.CellX < 0 ||
                    definition.CellY < 0 ||
                    definition.CellX > maxX ||
                    definition.CellY > maxY)
                {
                    return false;
                }

                if (IsAreaFree(
                        floor.FloorIndex,
                        chunk.ChunkX,
                        chunk.ChunkY,
                        definition.CellX,
                        definition.CellY,
                        definition.Width,
                        definition.Height))
                {
                    resultX = definition.CellX;
                    resultY = definition.CellY;

                    return true;
                }

                return false;
            }

            List<Vector2Int> candidates =
                new List<Vector2Int>();

            for (
                int y = 0;
                y <= maxY;
                y++)
            {
                for (
                    int x = 0;
                    x <= maxX;
                    x++)
                {
                    candidates.Add(
                        new Vector2Int(x, y)
                    );
                }
            }

            Shuffle(candidates);

            foreach (
                Vector2Int candidate
                in candidates)
            {
                if (IsAreaFree(
                        floor.FloorIndex,
                        chunk.ChunkX,
                        chunk.ChunkY,
                        candidate.x,
                        candidate.y,
                        definition.Width,
                        definition.Height))
                {
                    resultX = candidate.x;
                    resultY = candidate.y;

                    return true;
                }
            }

            return false;
        }

        //==================================================
        // Reserve Cells
        //==================================================

        private bool TryReserveCells(
            int floorIndex,
            int chunkX,
            int chunkY,
            int startX,
            int startY,
            int width,
            int height)
        {
            if (!IsAreaFree(
                    floorIndex,
                    chunkX,
                    chunkY,
                    startX,
                    startY,
                    width,
                    height))
            {
                return false;
            }

            for (
                int y = startY;
                y < startY + height;
                y++)
            {
                for (
                    int x = startX;
                    x < startX + width;
                    x++)
                {
                    occupiedCells.Add(
                        new OccupiedCell(
                            floorIndex,
                            chunkX,
                            chunkY,
                            x,
                            y
                        )
                    );
                }
            }

            return true;
        }

        //==================================================
        // Is Area Free
        //==================================================

        private bool IsAreaFree(
            int floorIndex,
            int chunkX,
            int chunkY,
            int startX,
            int startY,
            int width,
            int height)
        {
            for (
                int y = startY;
                y < startY + height;
                y++)
            {
                for (
                    int x = startX;
                    x < startX + width;
                    x++)
                {
                    if (occupiedCells.Contains(
                            new OccupiedCell(
                                floorIndex,
                                chunkX,
                                chunkY,
                                x,
                                y)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        //==================================================
        // Apply To Grid
        //==================================================

        private void ApplyToGrid(
            GridData grid,
            int startX,
            int startY,
            int width,
            int height)
        {
            //==================================================
            // Mark cells.
            //==================================================

            for (
                int y = startY;
                y < startY + height;
                y++)
            {
                for (
                    int x = startX;
                    x < startX + width;
                    x++)
                {
                    CellData cell =
                        grid.GetCell(x, y);

                    if (cell != null)
                    {
                        cell.SetReplacedBySpecial(true);
                    }
                }
            }

            //==================================================
            // Remove walls belonging to the
            // StoryRoom footprint.
            //
            // WallBuilder will automatically
            // recalculate OneConnection/
            // TwoConnections afterward.
            //==================================================

            foreach (
                WallData wall
                in grid.Walls)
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

                if (WallTouchesArea(
                        start,
                        end,
                        startX,
                        startY,
                        width,
                        height))
                {
                    wall.Exists = false;
                }
            }
        }

        //==================================================
        // Wall Touches Area
        //==================================================

        private bool WallTouchesArea(
            GridPoint start,
            GridPoint end,
            int areaX,
            int areaY,
            int width,
            int height)
        {
            int minX = areaX;
            int maxX = areaX + width;

            int minY = areaY;
            int maxY = areaY + height;

            int wallMinX =
                Mathf.Min(
                    start.X,
                    end.X
                );

            int wallMaxX =
                Mathf.Max(
                    start.X,
                    end.X
                );

            int wallMinY =
                Mathf.Min(
                    start.Y,
                    end.Y
                );

            int wallMaxY =
                Mathf.Max(
                    start.Y,
                    end.Y
                );

            //==================================================
            // Horizontal wall
            //==================================================

            if (start.Y == end.Y)
            {
                if (start.Y < minY ||
                    start.Y > maxY)
                {
                    return false;
                }

                return wallMaxX > minX &&
                       wallMinX < maxX;
            }

            //==================================================
            // Vertical wall
            //==================================================

            if (start.X == end.X)
            {
                if (start.X < minX ||
                    start.X > maxX)
                {
                    return false;
                }

                return wallMaxY > minY &&
                       wallMinY < maxY;
            }

            return false;
        }

        //==================================================
        // Spawn Prefab
        //==================================================

        private void SpawnPrefab(
            StoryRoomSpawnData definition,
            int floorIndex,
            ChunkData chunk,
            int startX,
            int startY)
        {
            Vector3 position =
                CalculateWorldPosition(
                    floorIndex,
                    chunk,
                    startX,
                    startY,
                    definition.Width,
                    definition.Height
                );

            GameObject instance =
                Instantiate(
                    definition.Prefab,
                    position,
                    definition.Prefab.transform.rotation,
                    transform
                );

            if (instance == null)
            {
                return;
            }

            instance.name =
                $"StoryRoom_{definition.Id}_" +
                $"{floorIndex}_" +
                $"{chunk.ChunkX}_" +
                $"{chunk.ChunkY}_" +
                $"{startX}_{startY}";
        }

        //==================================================
        // World Position
        //==================================================

        private Vector3 CalculateWorldPosition(
            int floorIndex,
            ChunkData chunk,
            int startX,
            int startY,
            int width,
            int height)
        {
            float chunkWorldSizeX =
                chunk.Grid.GridWidth *
                cellSize;

            float chunkWorldSizeZ =
                chunk.Grid.GridHeight *
                cellSize;

            float localX =
                (startX + width * 0.5f) *
                cellSize;

            float localZ =
                (startY + height * 0.5f) *
                cellSize;

            float worldX =
                chunk.ChunkX *
                chunkWorldSizeX +
                localX;

            float worldZ =
                chunk.ChunkY *
                chunkWorldSizeZ +
                localZ;

            float worldY =
                floorIndex *
                floorHeight;

            return new Vector3(
                worldX,
                worldY,
                worldZ
            );
        }

        //==================================================
        // Find Floor
        //==================================================

        private FloorData FindFloor(
            WorldData world,
            int floorIndex)
        {
            foreach (
                FloorData floor
                in world.Floors)
            {
                if (floor.FloorIndex ==
                    floorIndex)
                {
                    return floor;
                }
            }

            return null;
        }

        //==================================================
        // Find Chunk
        //==================================================

        private ChunkData FindChunk(
            FloorData floor,
            int chunkX,
            int chunkY)
        {
            foreach (
                ChunkData chunk
                in floor.Chunks)
            {
                if (chunk.ChunkX == chunkX &&
                    chunk.ChunkY == chunkY)
                {
                    return chunk;
                }
            }

            return null;
        }

        //==================================================
        // Shuffle
        //==================================================

        private void Shuffle<T>(
            IList<T> list)
        {
            for (
                int i = list.Count - 1;
                i > 0;
                i--)
            {
                int j =
                    random.Next(i + 1);

                T temp =
                    list[i];

                list[i] =
                    list[j];

                list[j] =
                    temp;
            }
        }

        //==================================================
        // Wall Geometry
        //==================================================

        private bool IsHorizontal(
            WallData wall)
        {
            return wall.Direction ==
                       Direction.North ||
                   wall.Direction ==
                       Direction.South;
        }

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
        // Occupied Cell
        //==================================================

        private readonly struct OccupiedCell :
            IEquatable<OccupiedCell>
        {
            private readonly int floor;
            private readonly int chunkX;
            private readonly int chunkY;
            private readonly int cellX;
            private readonly int cellY;

            public OccupiedCell(
                int floor,
                int chunkX,
                int chunkY,
                int cellX,
                int cellY)
            {
                this.floor = floor;
                this.chunkX = chunkX;
                this.chunkY = chunkY;
                this.cellX = cellX;
                this.cellY = cellY;
            }

            public bool Equals(
                OccupiedCell other)
            {
                return floor == other.floor &&
                       chunkX == other.chunkX &&
                       chunkY == other.chunkY &&
                       cellX == other.cellX &&
                       cellY == other.cellY;
            }

            public override bool Equals(
                object obj)
            {
                return obj is OccupiedCell other &&
                       Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = floor;

                    hash = hash * 31 + chunkX;
                    hash = hash * 31 + chunkY;
                    hash = hash * 31 + cellX;
                    hash = hash * 31 + cellY;

                    return hash;
                }
            }
        }
    }
}