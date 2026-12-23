using System.Collections.Generic;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Generator
{
    public class StoryRoomPrefabSpawner
    {
        //==================================================
        // Settings
        //==================================================

        private readonly float cellSize;
        private readonly float floorHeight;
        private readonly Transform parent;

        //==================================================
        // Constructor
        //==================================================

        public StoryRoomPrefabSpawner(
            float cellSize,
            float floorHeight,
            Transform parent)
        {
            this.cellSize = cellSize;
            this.floorHeight = floorHeight;
            this.parent = parent;
        }

        //==================================================
        // Spawn All Story Rooms
        //==================================================

        public void Spawn(WorldData world)
        {
            if (world == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] WorldData is null."
                );

                return;
            }

            Debug.Log(
                "[STORY SPAWN] " +
                $"World Floors={world.Floors.Count}"
            );

            foreach (FloorData floor in world.Floors)
            {
                if (floor == null)
                    continue;

                foreach (ChunkData chunk in floor.Chunks)
                {
                    if (chunk == null)
                        continue;

                    SpawnChunk(
                        chunk,
                        floor.FloorIndex,
                        world.Seed
                    );
                }
            }
        }

        //==================================================
        // Spawn Chunk
        //==================================================

        private void SpawnChunk(
            ChunkData chunk,
            int floorIndex,
            int worldSeed)
        {
            if (chunk.Grid == null)
                return;

            Debug.Log(
                "[STORY SPAWN] " +
                $"Scanning Chunk " +
                $"({chunk.ChunkX},{chunk.ChunkY}) " +
                $"Floor={floorIndex} " +
                $"Grid=" +
                $"{chunk.Grid.GridWidth}x" +
                $"{chunk.Grid.GridHeight}"
            );

            int storyRoomCount = 0;

            foreach (RoomData room in chunk.Grid.Rooms)
            {
                if (room == null)
                    continue;

                if (!room.IsStoryRoom)
                    continue;

                storyRoomCount++;

                SpawnRoom(
                    room,
                    chunk,
                    floorIndex,
                    worldSeed
                );
            }

        }

        //==================================================
        // Spawn Room
        //==================================================

        private void SpawnRoom(
            RoomData room,
            ChunkData chunk,
            int floorIndex,
            int worldSeed)
        {
            StoryRoomDefinition definition =
                room.StoryRoomDefinition;

            //==================================================
            // VALIDATE DEFINITION
            //==================================================

            if (definition == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"RoomId={room.RoomId}: " +
                    "StoryRoomDefinition is null."
                );

                return;
            }

            //==================================================
            // VALIDATE PREFAB
            //==================================================

            if (definition.Prefab == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"StoryRoom '{definition.Id}': " +
                    "Prefab is null."
                );

                return;
            }

            //==================================================
            // VALIDATE CELLS
            //==================================================

            if (
                room.Cells == null ||
                room.Cells.Count == 0)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"StoryRoom '{definition.Id}' " +
                    $"RoomId={room.RoomId}: " +
                    "RoomData contains no cells."
                );

                return;
            }

            //==================================================
            // FIND ACTUAL CELL BOUNDS
            //==================================================

            int minCellX = int.MaxValue;
            int maxCellX = int.MinValue;

            int minCellY = int.MaxValue;
            int maxCellY = int.MinValue;

            int validCellCount = 0;

            foreach (CellData cell in room.Cells)
            {
                if (cell == null)
                    continue;

                validCellCount++;

                if (cell.CellX < minCellX)
                    minCellX = cell.CellX;

                if (cell.CellX > maxCellX)
                    maxCellX = cell.CellX;

                if (cell.CellY < minCellY)
                    minCellY = cell.CellY;

                if (cell.CellY > maxCellY)
                    maxCellY = cell.CellY;
            }

            //==================================================
            // VALIDATE CELL RESULT
            //==================================================

            if (validCellCount == 0)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"StoryRoom '{definition.Id}' " +
                    $"RoomId={room.RoomId}: " +
                    "No valid CellData."
                );

                return;
            }

            //==================================================
            // ACTUAL FOOTPRINT SIZE
            //==================================================

            int actualWidth =
                maxCellX -
                minCellX +
                1;

            int actualHeight =
                maxCellY -
                minCellY +
                1;

            //==================================================
            // CHECK ROOM METADATA
            //==================================================

            if (
                actualWidth != room.Width ||
                actualHeight != room.Height)
            {
                Debug.LogWarning(
                    "[STORY SPAWN] " +
                    $"Room footprint mismatch. " +
                    $"RoomId={room.RoomId} " +
                    $"Metadata={room.Width}x" +
                    $"{room.Height} " +
                    $"ActualCells={actualWidth}x" +
                    $"{actualHeight}"
                );
            }

            //==================================================
            // ROOM CENTER IN CELL SPACE
            //
            // Example:
            //
            // Cells X = 2,3,4
            //
            // Center =
            //
            // (2 + 4 + 1) / 2
            // = 3.5
            //
            // This represents the physical center of
            // the occupied cell area.
            //==================================================

            float roomCenterCellX =
                (
                    minCellX +
                    maxCellX +
                    1
                ) * 0.5f;

            float roomCenterCellY =
                (
                    minCellY +
                    maxCellY +
                    1
                ) * 0.5f;

            //==================================================
            // ROOM CENTER IN LOCAL WORLD SPACE
            //==================================================

            float roomCenterLocalX =
                roomCenterCellX *
                cellSize;

            float roomCenterLocalZ =
                roomCenterCellY *
                cellSize;

            //==================================================
            // CHUNK WORLD SIZE
            //==================================================

            float chunkWorldWidth =
                chunk.Grid.GridWidth *
                cellSize;

            float chunkWorldHeight =
                chunk.Grid.GridHeight *
                cellSize;

            //==================================================
            // CHUNK WORLD ORIGIN
            //==================================================

            float chunkWorldX =
                chunk.ChunkX *
                chunkWorldWidth;

            float chunkWorldZ =
                chunk.ChunkY *
                chunkWorldHeight;

            //==================================================
            // FLOOR WORLD Y
            //==================================================

            float worldY =
                floorIndex *
                floorHeight;

            //==================================================
            // FINAL WORLD POSITION
            //==================================================

            Vector3 worldPosition =
                new Vector3(
                    chunkWorldX +
                    roomCenterLocalX,

                    worldY,

                    chunkWorldZ +
                    roomCenterLocalZ
                );

            //==================================================
            // READ PREFAB ORIGINAL ROTATION
            //
            // IMPORTANT:
            //
            // This is the rotation authored on the prefab.
            //
            // We DO NOT overwrite its Y.
            //
            // Random rotation will be ADDED to this Y.
            //==================================================

            Vector3 prefabEuler =
                definition.Prefab
                    .transform
                    .eulerAngles;

            //==================================================
            // DETERMINE RANDOM ROTATION
            //==================================================
            //
            // RECTANGULAR ROOM
            //
            // Example:
            //
            // 5 x 3
            //
            // Allowed:
            //
            // Original Y
            // Original Y + 180
            //
            // NOT:
            //
            // Original Y + 90
            // Original Y + 270
            //
            //==================================================
            //
            // SQUARE ROOM
            //
            // Example:
            //
            // 3 x 3
            //
            // Allowed:
            //
            // Original Y
            // Original Y + 90
            // Original Y + 180
            // Original Y + 270
            //
            //==================================================

            int rotationIndex = 0;

            if (!definition.LockRotation)
            {
                // Derive a deterministic per-room seed from worldSeed so Host and Clients
                // always spawn StoryRooms (and nested ChestSpawn prefabs) at identical transforms.
                int roomRotationSeed = unchecked(
                    worldSeed
                    ^ (floorIndex * 1000003)
                    ^ (chunk.ChunkX * 73856093)
                    ^ (chunk.ChunkY * 19349663)
                    ^ (room.RoomId * 83492791)
                );
                System.Random rotationRandom = new System.Random(roomRotationSeed);

                if (actualWidth == actualHeight)
                {
                    //==============================================
                    // SQUARE
                    //==============================================

                    rotationIndex =
                        rotationRandom.Next(0, 4);
                }
                else
                {
                    //==============================================
                    // RECTANGULAR
                    //==============================================
                    //
                    // ONLY:
                    //
                    // 0
                    // 180
                    //
                    //==============================================

                    rotationIndex =
                        rotationRandom.Next(0, 2);
                }
            }

            float randomRotationY =
                rotationIndex * 180f;

            //==================================================
            // FINAL ROTATION
            //
            // IMPORTANT:
            //
            // Random Y is ADDED to prefab Y.
            //
            // Example prefab:
            //
            // X = 270
            // Y = 30
            // Z = 0
            //
            // Rectangular room:
            //
            // Random = 0
            //
            // Final:
            //
            // X = 270
            // Y = 30
            // Z = 0
            //
            // OR
            //
            // Random = 180
            //
            // Final:
            //
            // X = 270
            // Y = 210
            // Z = 0
            //
            //==================================================

            float finalRotationY =
                prefabEuler.y +
                randomRotationY;

            Quaternion finalRotation =
                Quaternion.Euler(
                    prefabEuler.x,
                    finalRotationY,
                    prefabEuler.z
                );

            //==================================================
            // DEBUG BEFORE INSTANTIATE
            //==================================================

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    "----------------------------------------"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"RoomId={room.RoomId} " +
            //    $"Definition='{definition.Id}'"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Chunk=({chunk.ChunkX}," +
            //    $"{chunk.ChunkY}) " +
            //    $"Floor={floorIndex}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Room Origin Metadata=" +
            //    $"({room.OriginX}," +
            //    $"{room.OriginY})"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Room Size Metadata=" +
            //    $"{room.Width}x" +
            //    $"{room.Height}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Actual Cell Bounds=" +
            //    $"X[{minCellX}..{maxCellX}] " +
            //    $"Y[{minCellY}..{maxCellY}]"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Actual Cell Count=" +
            //    $"{validCellCount}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Actual Footprint=" +
            //    $"{actualWidth}x" +
            //    $"{actualHeight}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Room Center Cell Space=" +
            //    $"({roomCenterCellX}," +
            //    $"{roomCenterCellY})"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Room Center Local World=" +
            //    $"({roomCenterLocalX},0," +
            //    $"{roomCenterLocalZ})"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Chunk World Origin=" +
            //    $"({chunkWorldX},0," +
            //    $"{chunkWorldZ})"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Expected FINAL WORLD POSITION=" +
            //    $"{worldPosition}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Prefab Authored Euler=" +
            //    $"({prefabEuler.x}," +
            //    $"{prefabEuler.y}," +
            //    $"{prefabEuler.z})"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Random Rotation Y=" +
            //    $"{randomRotationY}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"Final Rotation Y=" +
            //    $"{finalRotationY}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"FINAL ROTATION=" +
            //    $"{finalRotation.eulerAngles}"
            //);

            //==================================================
            // INSTANTIATE
            //
            // Instantiate directly in WORLD SPACE.
            //==================================================

            GameObject instance =
                Object.Instantiate(
                    definition.Prefab,
                    worldPosition,
                    finalRotation
                );

            if (instance == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"Failed to instantiate " +
                    $"StoryRoom '{definition.Id}'."
                );

                return;
            }

            //==================================================
            // SET PARENT
            //
            // true = preserve world transform.
            //==================================================

            if (parent != null)
            {
                instance.transform.SetParent(
                    parent,
                    true
                );
            }

            //==================================================
            // FORCE FINAL WORLD TRANSFORM
            //
            // Parent transform cannot alter the intended
            // world position and rotation.
            //==================================================

            instance.transform.SetPositionAndRotation(
                worldPosition,
                finalRotation
            );

            //==================================================
            // NAME
            //==================================================

            instance.name =
                $"{definition.name}" +
                $"_Floor{floorIndex}" +
                $"_Chunk{chunk.ChunkX}_{chunk.ChunkY}" +
                $"_Cell{minCellX}_{minCellY}" +
                $"_Room{room.RoomId}";

            //==================================================
            // VERIFY ACTUAL TRANSFORM
            //==================================================

            Vector3 actualPosition =
                instance.transform.position;

            Vector3 actualEuler =
                instance.transform.eulerAngles;

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"ACTUAL INSTANCE POSITION=" +
            //    $"{actualPosition}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"ACTUAL INSTANCE ROTATION=" +
            //    $"{actualEuler}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    $"POSITION ERROR=" +
            //    $"{actualPosition - worldPosition}"
            //);

            //Debug.Log(
            //    "[STORY SPAWN] " +
            //    "----------------------------------------"
            //);
        }
    }
}