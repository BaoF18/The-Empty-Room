using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TER.Auth;
using TER.Definitions;
using TER.Generator;
using TER.Player.Networking;
using TER.Services;
using TER.TDKHOA.SaveSystem;
using UnityEngine;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for Non-Functional Requirements (NFR-01, NFR-02 delta-gating, NFR-03).
    /// Calls real Unity classes: WorldGenerator, FloorRoundRules, PlayerNetworkSync.MovementSyncData,
    /// AuthManager, and LocalSaveSystem.
    /// </summary>
    [TestFixture]
    public class TC_NFR_MultiplayerTests
    {
        private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        [Test]
        [Description("[TC-124] [NFR-01] MapGen reaches WorldGenerator.IsReady within <= 60s for Multiplayer recipe layout")]
        public void TC124_NFR01_WorldGenerator_ReachesIsReadyWithin60sMpBudget()
        {
            var genGo = new GameObject("TestWorldGenerator_TC124");
            createdObjects.Add(genGo);
            var worldGen = genGo.AddComponent<WorldGenerator>();

            var wallDef = ScriptableObject.CreateInstance<WallDefinition>();
            var floorDef = ScriptableObject.CreateInstance<FloorDefinition>();
            var ceilingDef = ScriptableObject.CreateInstance<CeilingDefinition>();
            createdObjects.Add(wallDef);
            createdObjects.Add(floorDef);
            createdObjects.Add(ceilingDef);

            SetPrivateField(worldGen, "seed", 10107);
            SetPrivateField(worldGen, "floorCount", 1);
            SetPrivateField(worldGen, "chunkCountX", 2);
            SetPrivateField(worldGen, "chunkCountY", 2);
            SetPrivateField(worldGen, "defaultWall", wallDef);
            SetPrivateField(worldGen, "defaultFloor", floorDef);
            SetPrivateField(worldGen, "defaultCeiling", ceilingDef);

            FloorRoundRules rules = FloorRoundRules.CreateDefault();
            FloorRecipe mpRecipe = rules.Evaluate(GameDifficulty.Medium, roundIndex: 0, roundCount: 2, runSeed: 100);
            worldGen.ApplyLayout(mpRecipe.ChunkSize, mpRecipe.LoopChance);

            var safeGenMethod = typeof(WorldGenerator).GetMethod("SafeGenerateWorld", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(safeGenMethod, "WorldGenerator.SafeGenerateWorld must exist.");

            var sw = Stopwatch.StartNew();
            IEnumerator routine = (IEnumerator)safeGenMethod.Invoke(worldGen, null);
            while (routine != null && routine.MoveNext())
            {
            }
            sw.Stop();

            Assert.IsTrue(worldGen.IsReady, "WorldGenerator.IsReady must become true after generation.");
            Assert.IsNotNull(worldGen.World, "WorldData must be generated.");
            Assert.AreEqual(1, worldGen.World.Floors.Count);
            Assert.LessOrEqual(sw.Elapsed.TotalSeconds, 60.0, $"MP map generation exceeded 60s budget ({sw.Elapsed.TotalSeconds:F2}s).");
        }

        [Test]
        [Description("[TC-126] [NFR-03] Security Audit: JWT 401 guard, UTC JWT expiry parsing, AES-256 authsession & AES gamesave.ter")]
        public void TC126_NFR03_SecurityAudit_Jwt401AndAesEncryptedStorage()
        {
            // 1. JWT 401 guard
            var isUnauthorized = typeof(AuthManager).GetMethod("IsUnauthorized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(isUnauthorized);
            Assert.IsTrue((bool)isUnauthorized.Invoke(null, new object[] { 401L, null }));
            Assert.IsTrue((bool)isUnauthorized.Invoke(null, new object[] { 0L, "HTTP 401 Unauthorized" }));
            Assert.IsFalse((bool)isUnauthorized.Invoke(null, new object[] { 200L, null }));

            // 2. AES-256 authsession.ter encryption (random IV + unreadable ciphertext)
            var encryptSession = typeof(AuthManager).GetMethod("EncryptSessionBytes", BindingFlags.Static | BindingFlags.NonPublic);
            var decryptSession = typeof(AuthManager).GetMethod("DecryptSessionBytes", BindingFlags.Static | BindingFlags.NonPublic);
            const string rawSession = "{\"userId\":\"quyen_01\",\"token\":\"jwt.sensitive.secret\"}";
            byte[] encA = (byte[])encryptSession.Invoke(null, new object[] { Encoding.UTF8.GetBytes(rawSession) });
            byte[] encB = (byte[])encryptSession.Invoke(null, new object[] { Encoding.UTF8.GetBytes(rawSession) });

            Assert.IsFalse(Encoding.UTF8.GetString(encA).Contains("jwt.sensitive.secret"), "authsession.ter must not expose plaintext JWT.");
            CollectionAssert.AreNotEqual(encA, encB, "Random 16-byte IV must produce distinct ciphertext for identical plaintexts.");
            Assert.AreEqual(rawSession, Encoding.UTF8.GetString((byte[])decryptSession.Invoke(null, new object[] { encA })));

            // 3. JWT UTC exp parsing
            var readJwtExp = typeof(AuthManager).GetMethod("TryReadJwtExpiryUtcUnix", BindingFlags.Static | BindingFlags.NonPublic);
            long expectedExp = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds();
            string payloadB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{{\"exp\":{expectedExp}}}"))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            long parsedExp = (long)readJwtExp.Invoke(null, new object[] { $"eyJhbGciOiJIUzI1NiJ9.{payloadB64}.sig" });
            Assert.AreEqual(expectedExp, parsedExp);

            // 4. AES gamesave.ter encryption (LocalSaveSystem)
            var saveGo = new GameObject("TestLocalSave_TC126");
            createdObjects.Add(saveGo);
            var saveSystem = saveGo.AddComponent<LocalSaveSystem>();

            var encryptAes = typeof(LocalSaveSystem).GetMethod("EncryptAES", BindingFlags.Instance | BindingFlags.NonPublic);
            var decryptAes = typeof(LocalSaveSystem).GetMethod("DecryptAES", BindingFlags.Instance | BindingFlags.NonPublic);
            string saveJson = JsonUtility.ToJson(new LocalSaveData
            {
                SceneName = "Level_29",
                MapSeed = 77777,
                PlayerPosition = new Vector3(4f, 1f, -3f),
                InventoryItemIDs = new List<string> { "flashlight", "medkit" }
            });
            byte[] saveCipher = (byte[])encryptAes.Invoke(saveSystem, new object[] { saveJson });
            Assert.IsFalse(Encoding.UTF8.GetString(saveCipher).Contains("Level_29"), "gamesave.ter must contain unreadable AES ciphertext.");
            Assert.AreEqual(saveJson, (string)decryptAes.Invoke(saveSystem, new object[] { saveCipher }));
        }

        [Test]
        [Description("[NFR-02] Bandwidth Optimization: PlayerNetworkSync caps syncInterval at 20Hz (0.05s) and MovementSyncData suppresses stationary jitter")]
        public void NFR02_NetworkSync_Enforces20HzIntervalAndZeroStationaryDelta()
        {
            var netGo = new GameObject("TestPlayerNetSync_NFR02");
            createdObjects.Add(netGo);
            var sync = netGo.AddComponent<PlayerNetworkSync>();

            var syncIntervalField = typeof(PlayerNetworkSync).GetField("syncInterval", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(syncIntervalField);
            float syncInterval = (float)syncIntervalField.GetValue(sync);
            Assert.GreaterOrEqual(syncInterval, 0.05f - 0.0001f, "Network sync rate must not exceed 20Hz (syncInterval >= 0.05s).");

            var baseline = new PlayerNetworkSync.MovementSyncData
            {
                Position = new Vector3(10f, 1f, 5f),
                Yaw = 90f,
                PitchCompressed = 1000,
                AnimSpeedTier = 0,
                StateFlags = 1
            };

            // Tiny sub-threshold jitter -> Equals() returns true so 0 packets are emitted when stationary
            var stationaryJitter = new PlayerNetworkSync.MovementSyncData
            {
                Position = new Vector3(10.005f, 1f, 5.005f),
                Yaw = 90.2f,
                PitchCompressed = 1020,
                AnimSpeedTier = 0,
                StateFlags = 1
            };
            Assert.IsTrue(baseline.Equals(stationaryJitter), "Stationary sub-threshold jitter must emit 0 network updates.");

            // Real movement delta -> Equals() returns false so update is emitted
            var moved = baseline;
            moved.Position = new Vector3(10.25f, 1f, 5f);
            Assert.IsFalse(baseline.Equals(moved), "Meaningful player movement must trigger a network sync update.");
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Expected private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }
    }
}

