using System;
using System.Collections.Generic;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Generates special rooms into logical WorldData.
    ///
    /// Current responsibility:
    /// - Story Rooms
    ///
    /// Story Room priority:
    /// - Definitions are processed from first to last.
    /// - Earlier definitions always have priority.
    /// - A later Story Room cannot occupy cells already used
    ///   by an earlier Story Room.
    ///
    /// Position rules:
    /// - RandomPosition = true:
    ///     Search random valid cells.
    ///
    /// - RandomPosition = false:
    ///     Use exactly CellX / CellY.
    ///
    /// Chunk rules:
    /// - RandomChunk = true:
    ///     Search chunks randomly.
    ///
    /// - RandomChunk = false:
    ///     Use exactly ChunkX / ChunkY.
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

            random =
                new System.Random(seed);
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

            Debug.Log(
                "=== STORY ROOM GENERATION ==="
            );

            //==================================================
            // IMPORTANT:
            //
            // Do NOT shuffle definitions.
            //
            // List order = priority.
            //
            // Index 0 has highest priority.
            // Index 1 comes after index 0.
            // etc.
            //==================================================

            for (
                int definitionIndex = 0;
                definitionIndex < definitions.Count;
                definitionIndex++)
            {
                StoryRoomDefinition definition =
                    definitions[definitionIndex];

                if (definition == null)
                    continue;

                if (!definition.IsValid())
                {
                    Debug.LogWarning(
                        $"SpecialRoomGenerator: " +
                        $"Invalid StoryRoomDefinition " +
                        $"'{definition.name}'."
                    );

                    continue;
                }

                if (definition.Type !=
                    SpecialRoomType.StoryRoom)
                {
                    continue;
                }

                if (definition.Prefab == null)
                {
                    Debug.LogWarning(
                        $"StoryRoom '{definition.Id}': " +
                        $"Prefab is not assigned."
                    );

                    continue;
                }

                GenerateStoryRoom(
                    world,
                    definition,
                    definitionIndex
                );
            }
        }

        //==================================================
        // Generate One Story Room Definition
        //==================================================

        private void GenerateStoryRoom(
            WorldData world,
            StoryRoomDefinition definition,
            int definitionIndex)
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
                        $"for another " +
                        $"{definition.Width}x" +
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
                $"StoryRoom Priority={definitionIndex} " +
                $"'{definition.Id}': " +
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

            //==================================================
            // 1. Get candidate chunks
            //==================================================

            List<ChunkData> candidateChunks =
                GetCandidateChunks(
                    floor,
                    definition
                );

            if (candidateChunks.Count == 0)
                return false;

            //==================================================
            // 2. Random Chunk
            //
            // Only shuffle when RandomChunk = true.
            //
            // If false:
            // exactly one chunk is returned.
            //==================================================

            if (definition.RandomChunk)
            {
                Shuffle(candidateChunks);
            }

            //==================================================
            // 3. Search chunks
            //==================================================

            foreach (
                ChunkData chunk
                in candidateChunks)
            {
                if (chunk == null)
                    continue;

                GridData grid =
                    chunk.Grid;

                if (grid == null)
                    continue;

                //==================================================
                // 4. Fixed Position
                //
                // RandomPosition = false
                //
                // Do NOT generate all positions.
                //
                // Use exactly CellX / CellY.
                //==================================================

                if (!definition.RandomPosition)
                {
                    int fixedX =
                        definition.CellX;

                    int fixedY =
                        definition.CellY;

                    if (!CanPlaceStoryRoom(
                            grid,
                            fixedX,
                            fixedY,
                            definition.Width,
                            definition.Height))
                    {
                        Debug.LogWarning(
                            $"StoryRoom '{definition.Id}' " +
                            $"cannot spawn at fixed position " +
                            $"Floor={definition.TargetFloor}, " +
                            $"Chunk=({chunk.ChunkX}," +
                            $"{chunk.ChunkY}), " +
                            $"Cell=({fixedX}," +
                            $"{fixedY}), " +
                            $"Size={definition.Width}x" +
                            $"{definition.Height}."
                        );

                        continue;
                    }

                    selectedChunk = chunk;
                    selectedX = fixedX;
                    selectedY = fixedY;

                    return true;
                }

                //==================================================
                // 5. Random Position
                //==================================================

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

                // Randomize cell order.
                Shuffle(positions);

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

            if (floor == null)
                return result;

            foreach (
                ChunkData chunk
                in floor.Chunks)
            {
                if (chunk == null)
                    continue;

                //==================================================
                // Random Chunk = false
                //
                // Only the selected chunk is allowed.
                //==================================================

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
        // Can Place Story Room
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

            if (startX < 0 ||
                startY < 0)
            {
                return false;
            }

            //==================================================
            // Check right boundary
            //==================================================

            if (startX + width >
                grid.GridWidth)
            {
                return false;
            }

            //==================================================
            // Check top boundary
            //==================================================

            if (startY + height >
                grid.GridHeight)
            {
                return false;
            }

            //==================================================
            // Check every cell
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

                    //==================================================
                    // This cell has already been occupied by
                    // another special room.
                    //
                    // Because definitions are processed from
                    // first -> last, this automatically gives
                    // earlier definitions priority.
                    //==================================================

                    if (cell.ReplacedBySpecial)
                        return false;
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
            // Story Room Metadata
            //==================================================

            room.SetStoryRoomDefinition(
                definition
            );

            room.SetOrigin(
                startX,
                startY
            );

            room.SetSize(
                definition.Width,
                definition.Height
            );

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

                    cell.SetReplacedBySpecial(
                        true
                    );

                    cell.AddSpecial(
                        definition
                    );

                    if (definition.ReplaceFloorAndCeiling)
                    {
                        cell.Floor = null;
                        cell.Ceiling = null;
                    }

                    room.AddCell(
                        cell
                    );
                }
            }

            grid.AddRoom(
                room
            );

            //==================================================
            // Remove Internal Walls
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
                        roomCells.Add(
                            cell
                        );
                    }
                }
            }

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

                //==================================================
                // Both cells belong to this Story Room.
                // Therefore this wall is internal.
                //==================================================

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
            if (world == null)
                return null;

            foreach (
                FloorData floor
                in world.Floors)
            {
                if (floor == null)
                    continue;

                if (floor.FloorIndex ==
                    floorIndex)
                {
                    return floor;
                }
            }

            return null;
        }

        //==================================================
        // Get Floor Index
        //
        // Used only for debug.
        //==================================================

        private int GetFloorIndex(
            ChunkData targetChunk)
        {
            return -1;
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