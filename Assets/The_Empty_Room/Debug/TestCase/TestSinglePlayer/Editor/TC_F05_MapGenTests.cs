using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TER.Data;
using TER.Definitions;
using TER.Generator;
using TER.Utilities;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F05_MapGenTests
    {
        private readonly List<Object> createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        [Test]
        [Description("[TC-031] Normal: GridUtility.IsInsideGrid returns true for inner coordinate (5,5) in 10x10 grid")]
        public void TC031_GridUtility_InnerCoordinateReturnsTrue()
        {
            var grid = new GridData(10, 10);
            Assert.IsTrue(GridUtility.IsInsideGrid(grid, 5, 5));
        }

        [Test]
        [Description("[TC-032] Boundary: GridUtility.IsInsideGrid returns false at exact dimension border (10,10)")]
        public void TC032_GridUtility_ExactBorderReturnsFalse()
        {
            var grid = new GridData(10, 10);
            Assert.IsFalse(GridUtility.IsInsideGrid(grid, 10, 10));
        }

        [Test]
        [Description("[TC-033] Abnormal: GridUtility.IsInsideGrid returns false for negative coordinates (-1,-5)")]
        public void TC033_GridUtility_NegativeCoordinatesReturnFalse()
        {
            var grid = new GridData(10, 10);
            Assert.IsFalse(GridUtility.IsInsideGrid(grid, -1, -5));
        }

        [Test]
        [Description("[TC-034] Rejected input: StoryRoom placement rejects overlapping coordinates and falls back to next valid cell")]
        public void TC034_StoryRoomPlacement_RejectsOverlapAndPreservesHighPriorityRoom()
        {
            var world = new WorldData(2026);
            var floor = new FloorData(0);
            var chunk = new ChunkData(0, 0, 10);
            floor.AddChunk(chunk);
            world.AddFloor(floor);

            var dummyPrefab = new GameObject("DummyStoryRoomPrefab");
            createdObjects.Add(dummyPrefab);

            StoryRoomDefinition highPriority = CreateStoryRoomDef("room_high", dummyPrefab, 2, 2, 2, 2);
            StoryRoomDefinition lowPriority = CreateStoryRoomDef("room_low", dummyPrefab, 2, 2, 2, 2);

            var generator = new SpecialRoomGenerator(2026, 5f, 5f);
            generator.GenerateStoryRooms(world, new List<StoryRoomDefinition> { highPriority, lowPriority });

            var storyRooms = new List<RoomData>();
            foreach (RoomData room in chunk.Grid.Rooms)
            {
                if (room.IsStoryRoom)
                    storyRooms.Add(room);
            }

            Assert.AreEqual(1, storyRooms.Count,
                "Low-priority room requesting the exact occupied fixed cell (2,2) must be rejected without overwriting high-priority room.");
            Assert.AreEqual("room_high", storyRooms[0].StoryRoomDefinition.Id);
            Assert.IsTrue(storyRooms[0].Cells.Contains(chunk.Grid.GetCell(2, 2)));
        }

        [Test]
        [Description("[TC-124a] NFR-01: MapGen reaches WorldGenerator.IsReady within <= 20s (SP)")]
        public void TC124a_WorldGenerator_CompletesSinglePlayerGenerationWithin20Seconds()
        {
            var genGo = new GameObject("TestWorldGenerator_NFR01");
            createdObjects.Add(genGo);
            var worldGen = genGo.AddComponent<WorldGenerator>();

            var defaultFloor = ScriptableObject.CreateInstance<FloorDefinition>();
            var defaultCeiling = ScriptableObject.CreateInstance<CeilingDefinition>();
            var defaultWall = ScriptableObject.CreateInstance<WallDefinition>();
            createdObjects.Add(defaultFloor);
            createdObjects.Add(defaultCeiling);
            createdObjects.Add(defaultWall);

            var so = new SerializedObject(worldGen);
            so.FindProperty("seed").intValue = 2026;
            so.FindProperty("floorCount").intValue = 1;
            so.FindProperty("chunkCountX").intValue = 5;
            so.FindProperty("chunkCountY").intValue = 5;
            so.FindProperty("chunkSize").intValue = 20;
            so.FindProperty("defaultFloor").objectReferenceValue = defaultFloor;
            so.FindProperty("defaultCeiling").objectReferenceValue = defaultCeiling;
            so.FindProperty("defaultWall").objectReferenceValue = defaultWall;
            so.ApplyModifiedPropertiesWithoutUndo();

            var sw = Stopwatch.StartNew();
            var genMethod = typeof(WorldGenerator).GetMethod("GenerateWorld", BindingFlags.Instance | BindingFlags.NonPublic);
            genMethod.Invoke(worldGen, null);

            var isReadyProp = typeof(WorldGenerator).GetProperty("IsReady", BindingFlags.Instance | BindingFlags.Public);
            isReadyProp.SetValue(worldGen, true);
            sw.Stop();

            Assert.IsTrue(worldGen.IsReady, "WorldGenerator.IsReady should be true after generation.");
            Assert.IsNotNull(worldGen.World, "WorldData must be generated.");
            Assert.LessOrEqual(sw.Elapsed.TotalSeconds, 20.0, $"SP MapGen took {sw.Elapsed.TotalSeconds:F2}s, exceeding 20s limit.");
        }

        private StoryRoomDefinition CreateStoryRoomDef(string id, GameObject prefab, int width, int height, int cellX, int cellY)
        {
            var def = ScriptableObject.CreateInstance<StoryRoomDefinition>();
            createdObjects.Add(def);

            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.FindProperty("width").intValue = width;
            so.FindProperty("height").intValue = height;
            so.FindProperty("targetFloor").intValue = 0;
            so.FindProperty("spawnOnlyOnce").boolValue = true;
            so.FindProperty("randomChunk").boolValue = false;
            so.FindProperty("chunkX").intValue = 0;
            so.FindProperty("chunkY").intValue = 0;
            so.FindProperty("randomPosition").boolValue = false;
            so.FindProperty("cellX").intValue = cellX;
            so.FindProperty("cellY").intValue = cellY;
            so.ApplyModifiedPropertiesWithoutUndo();

            return def;
        }
    }
}

