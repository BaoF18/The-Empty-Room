using System;
using System.Collections.Generic;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    public class SpecialRoomSpawner : MonoBehaviour
    {
        //==================================================
        // Definitions
        //==================================================

        [Header("Story Rooms")]

        [SerializeField]
        private List<StoryRoomDefinition>
            storyRooms =
                new List<StoryRoomDefinition>();

        [Header("Stairs")]

        [SerializeField]
        private List<StairDefinition>
            stairs =
                new List<StairDefinition>();

        //==================================================
        // Random
        //==================================================

        [Header("Random")]

        [SerializeField]
        private int seed = 98765;

        private System.Random random;

        //==================================================
        // Spawned Positions
        //==================================================

        private readonly List<SpawnArea>
            occupiedAreas =
                new List<SpawnArea>();

        //==================================================
        // World Reference
        //==================================================

        private WorldData world;

        private float cellSize;

        private float floorHeight;

        private Transform spawnParent;

        //==================================================
        // Initialize
        //==================================================

        public void Initialize(
            WorldData worldData,
            float worldCellSize,
            float worldFloorHeight,
            Transform parent)
        {
            world = worldData;

            cellSize = worldCellSize;

            floorHeight =
                worldFloorHeight;

            spawnParent = parent;

            random =
                new System.Random(seed);

            occupiedAreas.Clear();
        }

        //==================================================
        // Spawn All
        //==================================================

        public void SpawnAll()
        {
            if (world == null)
            {
                Debug.LogError(
                    "SpecialRoomSpawner: World is null."
                );

                return;
            }

            SpawnStoryRooms();

            SpawnStairs();
        }

        //==================================================
        // Story Rooms
        //==================================================

        private void SpawnStoryRooms()
        {
            foreach (
                StoryRoomDefinition definition
                in storyRooms)
            {
                if (definition == null)
                    continue;

                if (!definition.IsValid())
                {
                    Debug.LogWarning(
                        $"Invalid StoryRoomDefinition: " +
                        $"{definition.name}"
                    );

                    continue;
                }

                int count;

                if (definition.SpawnOnlyOnce)
                {
                    count = 1;
                }
                else
                {
                    count =
                        random.Next(
                            definition.MinSpawnCount,
                            definition.MaxSpawnCount + 1
                        );
                }

                int spawned = 0;

                for (int i = 0; i < count; i++)
                {
                    if (TrySpawnStoryRoom(
                            definition))
                    {
                        spawned++;
                    }
                }

                Debug.Log(
                    $"StoryRoom '{definition.name}': " +
                    $"Spawned {spawned}/{count}"
                );
            }
        }

        //==================================================
        // Spawn Story Room
        //==================================================

        private bool TrySpawnStoryRoom(
            StoryRoomDefinition definition)
        {
            int floorIndex =
                definition.TargetFloor;

            if (!IsValidFloor(floorIndex))
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.name}' " +
                    $"cannot spawn: Floor " +
                    $"{floorIndex} does not exist."
                );

                return false;
            }

            if (definition.RandomChunk)
            {
                return
                    TryFindAndSpawnStoryRoomRandom(
                        definition,
                        floorIndex
                    );
            }

            return
                TryFindAndSpawnStoryRoomInChunk(
                    definition,
                    floorIndex,
                    definition.ChunkX,
                    definition.ChunkY
                );
        }

        //==================================================
        // Random Chunk
        //==================================================

        private bool
            TryFindAndSpawnStoryRoomRandom(
                StoryRoomDefinition definition,
                int floorIndex)
        {
            FloorData floor =
                world.Floors[floorIndex];

            List<ChunkData> chunks =
                new List<ChunkData>(
                    floor.Chunks
                );

            Shuffle(chunks);

            foreach (ChunkData chunk in chunks)
            {
                if (TryFindAndSpawnStoryRoomInChunk(
                        definition,
                        floorIndex,
                        chunk.ChunkX,
                        chunk.ChunkY))
                {
                    return true;
                }
            }

            Debug.LogWarning(
                $"StoryRoom '{definition.name}' " +
                $"could not find free space on " +
                $"Floor {floorIndex}."
            );

            return false;
        }

        //==================================================
        // Specific Chunk
        //==================================================

        private bool
            TryFindAndSpawnStoryRoomInChunk(
                StoryRoomDefinition definition,
                int floorIndex,
                int chunkX,
                int chunkY)
        {
            FloorData floor =
                world.Floors[floorIndex];

            ChunkData chunk =
                FindChunk(
                    floor,
                    chunkX,
                    chunkY
                );

            if (chunk == null)
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.name}' " +
                    $"cannot spawn: " +
                    $"Chunk ({chunkX},{chunkY}) " +
                    $"does not exist."
                );

                return false;
            }

            GridData grid =
                chunk.Grid;

            List<GridPosition> positions =
                GetCandidatePositions(
                    grid,
                    definition.Width,
                    definition.Height
                );

            Shuffle(positions);

            foreach (
                GridPosition position
                in positions)
            {
                if (!CanOccupy(
                        floorIndex,
                        chunkX,
                        chunkY,
                        position.X,
                        position.Y,
                        definition.Width,
                        definition.Height))
                {
                    continue;
                }

                ApplyStoryRoomData(
                    grid,
                    position.X,
                    position.Y,
                    definition
                );

                SpawnPrefab(
                    definition.Prefab,
                    floorIndex,
                    chunkX,
                    chunkY,
                    position.X,
                    position.Y,
                    definition.Width,
                    definition.Height,
                    $"StoryRoom_{definition.name}"
                );

                occupiedAreas.Add(
                    new SpawnArea(
                        floorIndex,
                        chunkX,
                        chunkY,
                        position.X,
                        position.Y,
                        definition.Width,
                        definition.Height
                    )
                );

                return true;
            }

            Debug.LogWarning(
                $"StoryRoom '{definition.name}' " +
                $"could not spawn in Chunk " +
                $"({chunkX},{chunkY}) on Floor " +
                $"{floorIndex}: no free space."
            );

            return false;
        }

        //==================================================
        // Apply Story Room Data
        //==================================================

        private void ApplyStoryRoomData(
            GridData grid,
            int startX,
            int startY,
            StoryRoomDefinition definition)
        {
            List<CellData> cells =
                new List<CellData>();

            for (int x = startX;
                 x < startX + definition.Width;
                 x++)
            {
                for (int y = startY;
                     y < startY + definition.Height;
                     y++)
                {
                    CellData cell =
                        grid.GetCell(x, y);

                    cell.SetReplacedBySpecial(true);

                    cell.AddSpecial(definition);

                    if (definition.ReplaceFloorAndCeiling)
                    {
                        cell.Floor = null;
                        cell.Ceiling = null;
                    }

                    cells.Add(cell);
                }
            }

            if (definition.RemoveInternalWalls)
            {
                RemoveInternalWalls(
                    grid,
                    cells
                );
            }
        }

        //==================================================
        // Remove Internal Walls
        //==================================================

        private void RemoveInternalWalls(
            GridData grid,
            List<CellData> cells)
        {
            HashSet<CellData> cellSet =
                new HashSet<CellData>(cells);

            List<WallData> wallsToRemove =
                new List<WallData>();

            foreach (WallData wall in grid.Walls)
            {
                if (wall == null)
                    continue;

                if (!wall.Exists)
                    continue;

                bool aInside =
                    cellSet.Contains(wall.CellA);

                bool bInside =
                    cellSet.Contains(wall.CellB);

                // Both cells are inside Story Room.
                //
                // This is an internal wall.
                //
                // Remove it.
                if (aInside && bInside)
                {
                    wallsToRemove.Add(wall);
                }
            }

            foreach (WallData wall in wallsToRemove)
            {
                wall.Exists = false;
            }
        }

        //==================================================
        // Stairs
        //==================================================

        private void SpawnStairs()
        {
            foreach (
                StairDefinition definition
                in stairs)
            {
                if (definition == null)
                    continue;

                if (!definition.IsValid())
                {
                    Debug.LogWarning(
                        $"Invalid StairDefinition: " +
                        $"{definition.name}"
                    );

                    continue;
                }

                int count =
                    random.Next(
                        definition.MinSpawnCount,
                        definition.MaxSpawnCount + 1
                    );

                int spawned = 0;

                for (int i = 0; i < count; i++)
                {
                    if (TrySpawnStair(
                            definition))
                    {
                        spawned++;
                    }
                }

                Debug.Log(
                    $"Stair '{definition.name}': " +
                    $"Spawned {spawned}/{count}"
                );
            }
        }

        //==================================================
        // Spawn Stair
        //==================================================

        private bool TrySpawnStair(
            StairDefinition definition)
        {
            int floorIndex =
                definition.TargetFloor;

            if (!IsValidFloor(floorIndex))
            {
                Debug.LogWarning(
                    $"Stair '{definition.name}' " +
                    $"cannot spawn: Floor " +
                    $"{floorIndex} does not exist."
                );

                return false;
            }

            int targetFloor;

            if (definition.Type ==
                SpecialRoomType.StairUp)
            {
                targetFloor =
                    floorIndex + 1;
            }
            else
            {
                targetFloor =
                    floorIndex - 1;
            }

            if (definition.ConnectAdjacentFloor &&
                !IsValidFloor(targetFloor))
            {
                Debug.LogWarning(
                    $"Stair '{definition.name}' " +
                    $"cannot connect Floor " +
                    $"{floorIndex} to Floor " +
                    $"{targetFloor}."
                );

                return false;
            }

            FloorData floor =
                world.Floors[floorIndex];

            List<ChunkData> chunks =
                new List<ChunkData>(
                    floor.Chunks
                );

            Shuffle(chunks);

            foreach (ChunkData chunk in chunks)
            {
                GridData grid =
                    chunk.Grid;

                List<GridPosition> positions =
                    GetCandidatePositions(
                        grid,
                        definition.Width,
                        definition.Height
                    );

                Shuffle(positions);

                foreach (
                    GridPosition position
                    in positions)
                {
                    if (!CanOccupy(
                            floorIndex,
                            chunk.ChunkX,
                            chunk.ChunkY,
                            position.X,
                            position.Y,
                            definition.Width,
                            definition.Height))
                    {
                        continue;
                    }

                    if (definition.ConnectAdjacentFloor &&
                        !CanOccupy(
                            targetFloor,
                            chunk.ChunkX,
                            chunk.ChunkY,
                            position.X,
                            position.Y,
                            definition.Width,
                            definition.Height))
                    {
                        continue;
                    }

                    ApplyStairData(
                        floorIndex,
                        targetFloor,
                        chunk,
                        position.X,
                        position.Y,
                        definition
                    );

                    SpawnPrefab(
                        definition.Prefab,
                        floorIndex,
                        chunk.ChunkX,
                        chunk.ChunkY,
                        position.X,
                        position.Y,
                        definition.Width,
                        definition.Height,
                        $"{definition.name}_{definition.Type}"
                    );

                    occupiedAreas.Add(
                        new SpawnArea(
                            floorIndex,
                            chunk.ChunkX,
                            chunk.ChunkY,
                            position.X,
                            position.Y,
                            definition.Width,
                            definition.Height
                        )
                    );

                    return true;
                }
            }

            Debug.LogWarning(
                $"Stair '{definition.name}' " +
                $"could not find valid position."
            );

            return false;
        }

        //==================================================
        // Apply Stair Data
        //==================================================

        private void ApplyStairData(
            int floorIndex,
            int targetFloor,
            ChunkData chunk,
            int x,
            int y,
            StairDefinition definition)
        {
            CellData lowerCell =
                chunk.Grid.GetCell(x, y);

            lowerCell.AddSpecial(definition);

            lowerCell.SetReplacedBySpecial(true);

            if (definition.Type ==
                SpecialRoomType.StairUp)
            {
                // Stair Up:
                //
                // Current floor:
                // stair occupies cell.
                //
                // Upper floor:
                // floor must exist under stair
                // according to prefab convention.

                ApplyAdjacentStairCell(
                    targetFloor,
                    chunk.ChunkX,
                    chunk.ChunkY,
                    x,
                    y,
                    definition
                );
            }
            else
            {
                // Stair Down:
                //
                // Current floor:
                // stair occupies cell.
                //
                // Lower floor:
                // ceiling connection is required.

                ApplyAdjacentStairCell(
                    targetFloor,
                    chunk.ChunkX,
                    chunk.ChunkY,
                    x,
                    y,
                    definition
                );
            }
        }

        //==================================================
        // Adjacent Stair Cell
        //==================================================

        private void ApplyAdjacentStairCell(
            int floorIndex,
            int chunkX,
            int chunkY,
            int x,
            int y,
            StairDefinition definition)
        {
            if (!IsValidFloor(floorIndex))
                return;

            FloorData floor =
                world.Floors[floorIndex];

            ChunkData chunk =
                FindChunk(
                    floor,
                    chunkX,
                    chunkY
                );

            if (chunk == null)
                return;

            CellData cell =
                chunk.Grid.GetCell(x, y);

            cell.AddSpecial(definition);
        }

        //==================================================
        // Occupancy
        //==================================================

        private bool CanOccupy(
            int floorIndex,
            int chunkX,
            int chunkY,
            int startX,
            int startY,
            int width,
            int height)
        {
            FloorData floor =
                world.Floors[floorIndex];

            ChunkData chunk =
                FindChunk(
                    floor,
                    chunkX,
                    chunkY
                );

            if (chunk == null)
                return false;

            GridData grid =
                chunk.Grid;

            // Check footprint bounds.
            if (!grid.IsInside(
                    startX,
                    startY))
            {
                return false;
            }

            if (!grid.IsInside(
                    startX + width - 1,
                    startY + height - 1))
            {
                return false;
            }

            // Check special replacement.
            for (int x = startX;
                 x < startX + width;
                 x++)
            {
                for (int y = startY;
                     y < startY + height;
                     y++)
                {
                    CellData cell =
                        grid.GetCell(x, y);

                    if (cell.ReplacedBySpecial)
                    {
                        return false;
                    }
                }
            }

            // Check previously spawned areas.
            SpawnArea candidate =
                new SpawnArea(
                    floorIndex,
                    chunkX,
                    chunkY,
                    startX,
                    startY,
                    width,
                    height
                );

            foreach (
                SpawnArea area
                in occupiedAreas)
            {
                if (candidate.Overlaps(area))
                {
                    return false;
                }
            }

            return true;
        }

        //==================================================
        // Candidate Positions
        //==================================================

        private List<GridPosition>
            GetCandidatePositions(
                GridData grid,
                int width,
                int height)
        {
            List<GridPosition> result =
                new List<GridPosition>();

            for (int x = 0;
                 x <= grid.GridWidth - width;
                 x++)
            {
                for (int y = 0;
                     y <= grid.GridHeight - height;
                     y++)
                {
                    result.Add(
                        new GridPosition(x, y)
                    );
                }
            }

            return result;
        }

        //==================================================
        // Spawn Prefab
        //==================================================

        private void SpawnPrefab(
            GameObject prefab,
            int floorIndex,
            int chunkX,
            int chunkY,
            int cellX,
            int cellY,
            int width,
            int height,
            string objectName)
        {
            if (prefab == null)
                return;

            float chunkWidth =
                GetChunkWorldWidth();

            float chunkHeight =
                GetChunkWorldHeight();

            float localX =
                (cellX + width * 0.5f)
                * cellSize;

            float localZ =
                (cellY + height * 0.5f)
                * cellSize;

            float worldX =
                chunkX * chunkWidth +
                localX;

            float worldZ =
                chunkY * chunkHeight +
                localZ;

            float worldY =
                floorIndex *
                floorHeight;

            Vector3 position =
                new Vector3(
                    worldX,
                    worldY,
                    worldZ
                );

            GameObject instance =
                Instantiate(
                    prefab,
                    position,
                    prefab.transform.rotation,
                    spawnParent
                );

            if (instance != null)
            {
                instance.name =
                    objectName;
            }
        }

        //==================================================
        // Chunk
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
        // Floor
        //==================================================

        private bool IsValidFloor(
            int floorIndex)
        {
            return
                floorIndex >= 0 &&
                floorIndex < world.Floors.Count;
        }

        //==================================================
        // Chunk Size
        //==================================================

        private float GetChunkWorldWidth()
        {
            if (world.Floors.Count == 0)
                return 0f;

            FloorData floor =
                world.Floors[0];

            if (floor.Chunks.Count == 0)
                return 0f;

            return
                floor.Chunks[0].Grid.GridWidth *
                cellSize;
        }

        private float GetChunkWorldHeight()
        {
            if (world.Floors.Count == 0)
                return 0f;

            FloorData floor =
                world.Floors[0];

            if (floor.Chunks.Count == 0)
                return 0f;

            return
                floor.Chunks[0].Grid.GridHeight *
                cellSize;
        }

        //==================================================
        // Shuffle
        //==================================================

        private void Shuffle<T>(
            List<T> list)
        {
            for (int i = list.Count - 1;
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
        // Grid Position
        //==================================================

        private struct GridPosition
        {
            public int X;
            public int Y;

            public GridPosition(
                int x,
                int y)
            {
                X = x;
                Y = y;
            }
        }

        //==================================================
        // Spawn Area
        //==================================================

        private struct SpawnArea
        {
            public int Floor;
            public int ChunkX;
            public int ChunkY;

            public int X;
            public int Y;

            public int Width;
            public int Height;

            public SpawnArea(
                int floor,
                int chunkX,
                int chunkY,
                int x,
                int y,
                int width,
                int height)
            {
                Floor = floor;

                ChunkX = chunkX;
                ChunkY = chunkY;

                X = x;
                Y = y;

                Width = width;
                Height = height;
            }

            public bool Overlaps(
                SpawnArea other)
            {
                if (Floor != other.Floor)
                    return false;

                if (ChunkX != other.ChunkX)
                    return false;

                if (ChunkY != other.ChunkY)
                    return false;

                bool separated =
                    X + Width <= other.X ||
                    other.X + other.Width <= X ||
                    Y + Height <= other.Y ||
                    other.Y + other.Height <= Y;

                return !separated;
            }
        }
    }
}