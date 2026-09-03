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
        // Spawn All
        //==================================================

        public void Spawn(
            WorldData world)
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

            foreach (
                FloorData floor
                in world.Floors)
            {
                if (floor == null)
                    continue;

                foreach (
                    ChunkData chunk
                    in floor.Chunks)
                {
                    if (chunk == null)
                        continue;

                    SpawnChunk(
                        chunk,
                        floor.FloorIndex
                    );
                }
            }
        }

        //==================================================
        // Spawn Chunk
        //==================================================

        private void SpawnChunk(
            ChunkData chunk,
            int floorIndex)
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

            foreach (
                RoomData room
                in chunk.Grid.Rooms)
            {
                if (room == null)
                    continue;

                if (!room.IsStoryRoom)
                    continue;

                storyRoomCount++;

                SpawnRoom(
                    room,
                    chunk,
                    floorIndex
                );
            }

            Debug.Log(
                "[STORY SPAWN] " +
                $"Chunk ({chunk.ChunkX}," +
                $"{chunk.ChunkY}) " +
                $"StoryRooms={storyRoomCount}"
            );
        }

        //==================================================
        // Spawn Room
        //==================================================

        private void SpawnRoom(
            RoomData room,
            ChunkData chunk,
            int floorIndex)
        {
            StoryRoomDefinition definition =
                room.StoryRoomDefinition;

            if (definition == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"RoomId={room.RoomId}: " +
                    "StoryRoomDefinition is null."
                );

                return;
            }

            if (definition.Prefab == null)
            {
                Debug.LogError(
                    "[STORY SPAWN] " +
                    $"StoryRoom '{definition.Id}': " +
                    "Prefab is null."
                );

                return;
            }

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
            // READ ACTUAL ROOM FOOTPRINT
            //
            // IMPORTANT:
            //
            // We intentionally calculate the footprint from
            // the actual CellData stored inside RoomData.
            //
            // This guarantees that the prefab is centered on
            // the cells that were actually replaced/deleted.
            //==================================================

            int minCellX = int.MaxValue;
            int maxCellX = int.MinValue;

            int minCellY = int.MaxValue;
            int maxCellY = int.MinValue;

            int validCellCount = 0;

            foreach (
                CellData cell
                in room.Cells)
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
            // CHECK AGAINST ROOM METADATA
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
            // LOCAL CELL-SPACE CENTER
            //
            // Each cell occupies:
            //
            // X:
            // [cellX * cellSize,
            //  (cellX + 1) * cellSize]
            //
            // Therefore the center of all occupied cells is:
            //
            // (min + max + 1) / 2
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
            // LOCAL WORLD CENTER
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
            // PREFAB AUTHORED ROTATION
            //
            // Keep X and Y from the prefab.
            //
            // Ignore prefab Z.
            //
            // StoryRoom convention:
            //
            // X = prefab X
            // Y = prefab Y
            // Z = 0 or 180
            //
            // This prevents an authored Z=90 from causing
            // the 5x3 room footprint to rotate incorrectly.
            //==================================================

            Vector3 prefabEuler =
                definition.Prefab
                    .transform
                    .eulerAngles;

            //==================================================
            // RANDOM Z ROTATION
            //
            // ONLY:
            //
            // 0°
            // 180°
            //
            // Never 90° or 270°.
            //==================================================

            int rotationIndex =
                Random.Range(0, 2);

            float rotationZ =
                rotationIndex == 0
                    ? 0f
                    : 180f;

            Quaternion finalRotation =
                Quaternion.Euler(
                    prefabEuler.x,
                    prefabEuler.y,
                    rotationZ
                );

            //==================================================
            // DEBUG BEFORE INSTANTIATE
            //==================================================

            Debug.Log(
                "[STORY SPAWN] " +
                "----------------------------------------"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"RoomId={room.RoomId} " +
                $"Definition='{definition.Id}'"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Chunk=({chunk.ChunkX}," +
                $"{chunk.ChunkY}) " +
                $"Floor={floorIndex}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Room Origin Metadata=" +
                $"({room.OriginX}," +
                $"{room.OriginY})"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Room Size Metadata=" +
                $"{room.Width}x" +
                $"{room.Height}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Actual Cell Bounds=" +
                $"X[{minCellX}..{maxCellX}] " +
                $"Y[{minCellY}..{maxCellY}]"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Actual Cell Count=" +
                $"{validCellCount}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Actual Footprint=" +
                $"{actualWidth}x" +
                $"{actualHeight}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Room Center Cell Space=" +
                $"({roomCenterCellX}," +
                $"{roomCenterCellY})"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Room Center Local World=" +
                $"({roomCenterLocalX},0," +
                $"{roomCenterLocalZ})"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Chunk World Origin=" +
                $"({chunkWorldX},0," +
                $"{chunkWorldZ})"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Expected FINAL WORLD POSITION=" +
                $"{worldPosition}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"Prefab Authored Euler=" +
                $"({prefabEuler.x}," +
                $"{prefabEuler.y}," +
                $"{prefabEuler.z})"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"FINAL ROTATION=" +
                $"({finalRotation.eulerAngles.x}," +
                $"{finalRotation.eulerAngles.y}," +
                $"{finalRotation.eulerAngles.z})"
            );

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
            // true = preserve WORLD transform.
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
            // This is intentionally repeated after parenting.
            //
            // Even though SetParent(..., true) should preserve
            // the world transform, explicitly assigning it here
            // guarantees that a parent transform cannot change
            // the StoryRoom position/rotation.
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

            Debug.Log(
                "[STORY SPAWN] " +
                $"ACTUAL INSTANCE POSITION=" +
                $"{actualPosition}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"ACTUAL INSTANCE ROTATION=" +
                $"{actualEuler}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                $"POSITION ERROR=" +
                $"{actualPosition - worldPosition}"
            );

            Debug.Log(
                "[STORY SPAWN] " +
                "----------------------------------------"
            );
        }
    }
}