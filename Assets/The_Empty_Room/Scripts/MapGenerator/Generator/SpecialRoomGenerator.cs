using System;
using System.Collections.Generic;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Generates special rooms into the logical WorldData.
    ///
    /// Current responsibility:
    /// - Story Rooms
    ///
    /// Stair generation will be added later.
    /// </summary>
    public class SpecialRoomGenerator
    {
        //==================================================
        // Settings
        //==================================================

        private readonly float cellSize;
        private readonly float floorHeight;
        private readonly System.Random random;

        //==================================================
        // Constructor
        //==================================================

        public SpecialRoomGenerator(
            int seed,
            float cellSize,
            float floorHeight)
        {
            this.cellSize = cellSize;
            this.floorHeight = floorHeight;

            random = new System.Random(seed);
        }

        //==================================================
        // Story Rooms
        //==================================================

        public void GenerateStoryRooms(
            WorldData world,
            IReadOnlyList<StoryRoomDefinition> definitions)
        {
            if (world == null)
            {
                Debug.LogError(
                    "SpecialRoomGenerator: WorldData is null."
                );

                return;
            }

            if (definitions == null)
                return;

            foreach (
                StoryRoomDefinition definition
                in definitions)
            {
                if (definition == null)
                    continue;

                if (!definition.IsValid())
                {
                    Debug.LogWarning(
                        $"SpecialRoomGenerator: " +
                        $"Invalid StoryRoomDefinition '{definition.name}'."
                    );

                    continue;
                }

                if (definition.Type !=
                    SpecialRoomType.StoryRoom)
                {
                    continue;
                }

                GenerateStoryRoom(
                    world,
                    definition
                );
            }
        }

        //==================================================
        // Generate One Story Room Definition
        //==================================================

        private void GenerateStoryRoom(
            WorldData world,
            StoryRoomDefinition definition)
        {
            FloorData floor =
                FindFloor(
                    world,
                    definition.TargetFloor
                );

            if (floor == null)
            {
                Debug.LogWarning(
                    $"StoryRoom '{definition.Id}': " +
                    $"Floor {definition.TargetFloor} " +
                    $"does not exist."
                );

                return;
            }

            int spawnCount;

            // SpawnOnlyOnce means exactly one attempt.
            if (definition.SpawnOnlyOnce)
            {
                spawnCount = 1;
            }
            else
            {
                spawnCount =
                    random.Next(
                        definition.MinSpawnCount,
                        definition.MaxSpawnCount + 1
                    );
            }

            int spawned = 0;

            for (
                int i = 0;
                i < spawnCount;
                i++)
            {
                if (!TryFindStoryRoomPosition(
                        floor,
                        definition,
                        out ChunkData chunk,
                        out int startX,
                        out int startY))
                {
                    Debug.LogWarning(
                        $"StoryRoom '{definition.Id}': " +
                        $"No valid position remains " +
                        $"for another {definition.Width}x" +
                        $"{definition.Height} room."
                    );

                    break;
                }

                ApplyStoryRoom(
                    chunk,
                    startX,
                    startY,
                    definition
                );

                spawned++;
            }

            Debug.Log(
                $"StoryRoom '{definition.Id}': " +
                $"Spawned {spawned}/{spawnCount}."
            );
        }

        //==================================================
        // Find Position
        //==================================================

        private bool TryFindStoryRoomPosition(
            FloorData floor,
            StoryRoomDefinition definition,
            out ChunkData selectedChunk,
            out int selectedX,
            out int selectedY)
        {
            selectedChunk = null;
            selectedX = 0;
            selectedY = 0;

            List<ChunkData> candidateChunks =
                GetCandidateChunks(
                    floor,
                    definition
                );

            if (candidateChunks.Count == 0)
                return false;

            // Random chunk order.
            Shuffle(candidateChunks);

            foreach (
                ChunkData chunk
                in candidateChunks)
            {
                GridData grid =
                    chunk.Grid;

                // Room must completely fit inside
                // this chunk.
                int maxX =
                    grid.GridWidth -
                    definition.Width;

                int maxY =
                    grid.GridHeight -
                    definition.Height;

                if (maxX < 0 ||
                    maxY < 0)
                {
                    continue;
                }

                List<Vector2Int> positions =
                    new List<Vector2Int>();

                for (
                    int x = 0;
                    x <= maxX;
                    x++)
                {
                    for (
                        int y = 0;
                        y <= maxY;
                        y++)
                    {
                        positions.Add(
                            new Vector2Int(
                                x,
                                y
                            )
                        );
                    }
                }

                // RandomPosition controls whether
                // candidate positions are shuffled.
                if (definition.RandomPosition)
                {
                    Shuffle(positions);
                }

                foreach (
                    Vector2Int position
                    in positions)
                {
                    if (!CanPlaceStoryRoom(
                            grid,
                            position.x,
                            position.y,
                            definition.Width,
                            definition.Height))
                    {
                        continue;
                    }

                    selectedChunk = chunk;
                    selectedX = position.x;
                    selectedY = position.y;

                    return true;
                }
            }

            return false;
        }

        //==================================================
        // Candidate Chunks
        //==================================================

        private List<ChunkData> GetCandidateChunks(
            FloorData floor,
            StoryRoomDefinition definition)
        {
            List<ChunkData> result =
                new List<ChunkData>();

            foreach (
                ChunkData chunk
                in floor.Chunks)
            {
                if (!definition.RandomChunk)
                {
                    if (chunk.ChunkX !=
                        definition.ChunkX)
                    {
                        continue;
                    }

                    if (chunk.ChunkY !=
                        definition.ChunkY)
                    {
                        continue;
                    }
                }

                result.Add(chunk);
            }

            return result;
        }

        //==================================================
        // Can Place
        //==================================================

        private bool CanPlaceStoryRoom(
            GridData grid,
            int startX,
            int startY,
            int width,
            int height)
        {
            if (grid == null)
                return false;

            if (width <= 0 ||
                height <= 0)
            {
                return false;
            }

            //==================================================
            // Bounds
            //==================================================

            if (startX < 0 ||
                startY < 0)
            {
                return false;
            }

            if (startX + width >
                grid.GridWidth)
            {
                return false;
            }

            if (startY + height >
                grid.GridHeight)
            {
                return false;
            }

            //==================================================
            // Existing Special Rooms
            //==================================================

            for (
                int x = startX;
                x < startX + width;
                x++)
            {
                for (
                    int y = startY;
                    y < startY + height;
                    y++)
                {
                    CellData cell =
                        grid.GetCell(
                            x,
                            y
                        );

                    if (cell == null)
                        return false;

                    // This is the important rule:
                    //
                    // A Story Room cannot occupy
                    // a cell already occupied by
                    // another special room.
                    if (cell.ReplacedBySpecial)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        //==================================================
        // Apply Story Room
        //==================================================

        private void ApplyStoryRoom(
            ChunkData chunk,
            int startX,
            int startY,
            StoryRoomDefinition definition)
        {
            if (chunk == null)
                return;

            GridData grid =
                chunk.Grid;

            if (grid == null)
                return;

            //==================================================
            // Create RoomData
            //==================================================

            RoomData room =
                new RoomData(
                    GetNextRoomId(grid)
                );

            room.IsStoryRoom = true;

            //==================================================
            // Apply To Cells
            //==================================================

            for (
                int x = startX;
                x < startX + definition.Width;
                x++)
            {
                for (
                    int y = startY;
                    y < startY + definition.Height;
                    y++)
                {
                    CellData cell =
                        grid.GetCell(
                            x,
                            y
                        );

                    if (cell == null)
                        continue;

                    // Mark cell as occupied by
                    // a special room.
                    cell.SetReplacedBySpecial(true);

                    // This cell belongs to this
                    // Story Room.
                    cell.AddSpecial(
                        definition
                    );

                    // Story Room can optionally
                    // replace normal floor/ceiling.
                    if (definition.ReplaceFloorAndCeiling)
                    {
                        cell.Floor = null;
                        cell.Ceiling = null;
                    }

                    // Add cell to RoomData.
                    room.AddCell(cell);
                }
            }

            grid.AddRoom(room);

            //==================================================
            // Walls
            //==================================================

            if (definition.RemoveInternalWalls)
            {
                RemoveInternalWalls(
                    grid,
                    startX,
                    startY,
                    definition.Width,
                    definition.Height
                );
            }

            //==================================================
            // Debug
            //==================================================

            Debug.Log(
                $"StoryRoom '{definition.Id}' " +
                $"placed at " +
                $"Chunk ({chunk.ChunkX}," +
                $"{chunk.ChunkY}) " +
                $"Cell ({startX},{startY}) " +
                $"Size {definition.Width}x" +
                $"{definition.Height}."
            );
        }

        //==================================================
        // Remove Internal Walls
        //==================================================

        private void RemoveInternalWalls(
            GridData grid,
            int startX,
            int startY,
            int width,
            int height)
        {
            HashSet<CellData> roomCells =
                new HashSet<CellData>();

            //==================================================
            // Build Cell Set
            //==================================================

            for (
                int x = startX;
                x < startX + width;
                x++)
            {
                for (
                    int y = startY;
                    y < startY + height;
                    y++)
                {
                    CellData cell =
                        grid.GetCell(
                            x,
                            y
                        );

                    if (cell != null)
                    {
                        roomCells.Add(cell);
                    }
                }
            }

            //==================================================
            // Remove Only Internal Walls
            //==================================================

            foreach (
                WallData wall
                in grid.Walls)
            {
                if (wall == null)
                    continue;

                if (!wall.Exists)
                    continue;

                bool cellAInside =
                    roomCells.Contains(
                        wall.CellA
                    );

                bool cellBInside =
                    roomCells.Contains(
                        wall.CellB
                    );

                // IMPORTANT:
                //
                // Both cells must belong to the
                // Story Room.
                //
                // Therefore:
                //
                // inside + inside = remove
                //
                // inside + outside = keep
                //
                // outside + outside = keep
                if (cellAInside &&
                    cellBInside)
                {
                    wall.Exists = false;
                    wall.IsBuilt = false;
                    wall.IsResolved = false;
                }
            }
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
        // Next Room ID
        //==================================================

        private int GetNextRoomId(
            GridData grid)
        {
            int highest = -1;

            foreach (
                RoomData room
                in grid.Rooms)
            {
                if (room == null)
                    continue;

                if (room.RoomId > highest)
                {
                    highest = room.RoomId;
                }
            }

            return highest + 1;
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
                    random.Next(
                        i + 1
                    );

                T temp =
                    list[i];

                list[i] =
                    list[j];

                list[j] =
                    temp;
            }
        }
    }
}