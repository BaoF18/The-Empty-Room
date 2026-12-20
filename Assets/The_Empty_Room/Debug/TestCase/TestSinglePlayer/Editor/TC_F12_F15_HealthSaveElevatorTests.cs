using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TER.Flags;
using TER.Interaction;
using TER.Items;
using TER.SaveSystem;
using TER.TDKHOA.SaveSystem;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F12_F15_HealthSaveElevatorTests
    {
        private readonly List<Object> createdObjects = new();
        private readonly List<string> tempDirectoriesToDelete = new();
        private readonly List<string> tempFilesToDelete = new();
        private string tempAccountA;
        private string tempAccountB;
        private string tempSaveFileName;

        [SetUp]
        public void SetUp()
        {
            string runId = System.Guid.NewGuid().ToString("N").Substring(0, 8);
            tempAccountA = $"test_user_a_{runId}";
            tempAccountB = $"test_user_b_{runId}";
            tempSaveFileName = $"test_gamesave_{runId}.ter";

            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
            tempDirectoriesToDelete.Add(SaveAccountScope.GetAccountRootDirectory());

            SaveAccountScope.SetTestAccountKeyOverride(tempAccountB);
            tempDirectoriesToDelete.Add(SaveAccountScope.GetAccountRootDirectory());

            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
        }

        [TearDown]
        public void TearDown()
        {
            SaveAccountScope.ClearTestAccountKeyOverride();
            LocalSaveSystem.ResetPendingLoadState();
            MultiplayerLocalSaveSystem.ClearPendingLoad();

            for (int i = 0; i < tempFilesToDelete.Count; i++)
            {
                if (!string.IsNullOrEmpty(tempFilesToDelete[i]) && File.Exists(tempFilesToDelete[i]))
                {
                    File.Delete(tempFilesToDelete[i]);
                }
            }
            tempFilesToDelete.Clear();

            for (int i = 0; i < tempDirectoriesToDelete.Count; i++)
            {
                if (!string.IsNullOrEmpty(tempDirectoriesToDelete[i]) && Directory.Exists(tempDirectoriesToDelete[i]))
                {
                    Directory.Delete(tempDirectoriesToDelete[i], recursive: true);
                }
            }
            tempDirectoriesToDelete.Clear();

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        [Test]
        [Description("[TC-083] Rejected input: HealthComponent ignores damage during GrantRespawnSafety shield or ignoreFurtherDamage")]
        public void TC083_HealthComponent_IgnoresDamageDuringShieldOrIgnoreFlag()
        {
            var go = new GameObject("TestHealth_TC083");
            createdObjects.Add(go);
            var health = go.AddComponent<HealthComponent>();

            var awake = typeof(HealthComponent).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
            awake.Invoke(health, null);

            float initialHp = health.CurrentHealth;
            Assert.Greater(initialHp, 0f);

            // 1. GrantRespawnSafety shield
            health.GrantRespawnSafety(6f);
            Assert.IsTrue(health.IsRespawnProtected);
            health.TakeDamage(50f);
            Assert.AreEqual(initialHp, health.CurrentHealth, "Damage must be ignored while respawn safety shield is active.");

            // 2. Clear shield and set ignoreFurtherDamage
            health.ClearRespawnSafety();
            Assert.IsFalse(health.IsRespawnProtected);
            health.ignoreFurtherDamage = true;
            health.TakeDamage(50f);
            Assert.AreEqual(initialHp, health.CurrentHealth, "Damage must be ignored when ignoreFurtherDamage is true.");
        }

        [Test]
        [Description("[TC-101] Normal: LocalSaveSystem AES encrypts & decrypts Scene, Seed, Position and Inventory IDs accurately")]
        public void TC101_LocalSaveSystem_AesEncryptsAndDecryptsAccurately()
        {
            var saveGo = new GameObject("TestLocalSave_TC101");
            createdObjects.Add(saveGo);
            var saveSystem = saveGo.AddComponent<LocalSaveSystem>();

            var encryptMethod = typeof(LocalSaveSystem).GetMethod("EncryptAES", BindingFlags.Instance | BindingFlags.NonPublic);
            var decryptMethod = typeof(LocalSaveSystem).GetMethod("DecryptAES", BindingFlags.Instance | BindingFlags.NonPublic);

            var original = new LocalSaveData
            {
                SceneName = "Level_01",
                MapSeed = 2026,
                PlayerPosition = new Vector3(12.5f, 1.0f, -8.25f),
                InventoryItemIDs = new List<string> { "flashlight", "R1", "key_01" }
            };

            string originalJson = JsonUtility.ToJson(original);
            byte[] encrypted = (byte[])encryptMethod.Invoke(saveSystem, new object[] { originalJson });

            Assert.IsNotNull(encrypted);
            Assert.Greater(encrypted.Length, 0);
            string rawUtf8 = System.Text.Encoding.UTF8.GetString(encrypted);
            Assert.IsFalse(rawUtf8.Contains("Level_01"), "Encrypted bytes must not contain plaintext SceneName.");

            string decryptedJson = (string)decryptMethod.Invoke(saveSystem, new object[] { encrypted });
            LocalSaveData restored = JsonUtility.FromJson<LocalSaveData>(decryptedJson);

            Assert.AreEqual(original.SceneName, restored.SceneName);
            Assert.AreEqual(original.MapSeed, restored.MapSeed);
            Assert.AreEqual(original.PlayerPosition, restored.PlayerPosition);
            CollectionAssert.AreEqual(original.InventoryItemIDs, restored.InventoryItemIDs);
        }

        [Test]
        [Description("[TC-102] Boundary: SaveManager.ResetProgress clears minigame/coin PlayerPrefs while preserving Audio & Mouse settings")]
        public void TC102_SaveManager_ResetProgressPreservesAudioAndMouseSettings()
        {
            string[] globalFloatKeys = { "Audio_Master", "MouseSens" };
            var hadFloat = new Dictionary<string, bool>();
            var floatBackup = new Dictionary<string, float>();

            foreach (string key in globalFloatKeys)
            {
                hadFloat[key] = PlayerPrefs.HasKey(key);
                floatBackup[key] = PlayerPrefs.GetFloat(key, 1f);
            }

            try
            {
                SaveAccountScope.SetInt(SaveManager.Keys.TV_PARKING_COMPLETED, 1);
                SaveAccountScope.SetInt(SaveManager.Keys.SAFE_BOX_UNLOCKED, 1);
                SaveAccountScope.SetInt(SaveManager.Keys.LIVE_OR_DIE_WIN, 1);
                SaveAccountScope.SetInt(SaveManager.Keys.PLAYER_COINS, 99);
                PlayerPrefs.SetFloat("Audio_Master", 0.65f);
                PlayerPrefs.SetFloat("MouseSens", 2.4f);
                PlayerPrefs.Save();

                SaveManager.ResetAllGameProgress(resetCoins: true, defaultCoinAmount: 30);

                Assert.IsFalse(SaveAccountScope.HasKey(SaveManager.Keys.TV_PARKING_COMPLETED));
                Assert.IsFalse(SaveAccountScope.HasKey(SaveManager.Keys.SAFE_BOX_UNLOCKED));
                Assert.IsFalse(SaveAccountScope.HasKey(SaveManager.Keys.LIVE_OR_DIE_WIN));
                Assert.AreEqual(30, SaveAccountScope.GetInt(SaveManager.Keys.PLAYER_COINS));

                Assert.AreEqual(0.65f, PlayerPrefs.GetFloat("Audio_Master"), 0.001f, "Audio_Master must be preserved.");
                Assert.AreEqual(2.4f, PlayerPrefs.GetFloat("MouseSens"), 0.001f, "MouseSens must be preserved.");
            }
            finally
            {
                SaveAccountScope.DeleteKey(SaveManager.Keys.TV_PARKING_COMPLETED);
                SaveAccountScope.DeleteKey(SaveManager.Keys.SAFE_BOX_UNLOCKED);
                SaveAccountScope.DeleteKey(SaveManager.Keys.LIVE_OR_DIE_WIN);
                SaveAccountScope.DeleteKey(SaveManager.Keys.DTH_REMOVE_STARTING_KEYS);
                SaveAccountScope.DeleteKey(SaveManager.Keys.CURRENT_TASK_ORDER);
                SaveAccountScope.DeleteKey(SaveManager.Keys.PLAYER_COINS);

                foreach (string key in globalFloatKeys)
                {
                    if (!hadFloat[key])
                        PlayerPrefs.DeleteKey(key);
                    else
                        PlayerPrefs.SetFloat(key, floatBackup[key]);
                }
                PlayerPrefs.Save();
            }
        }

        [Test]
        [Description("[TC-103] Abnormal: Corrupted or missing gamesave.ter handled gracefully without throwing unhandled exception")]
        public void TC103_LocalSaveSystem_CorruptedOrMissingFile_HandledGracefully()
        {
            var saveGo = new GameObject("TestLocalSaveCorrupt_TC103");
            createdObjects.Add(saveGo);
            var saveSystem = saveGo.AddComponent<LocalSaveSystem>();

            var so = new SerializedObject(saveSystem);
            so.FindProperty("saveFileName").stringValue = tempSaveFileName;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 1. Missing file
            Assert.IsFalse(saveSystem.HasValidSaveFile(), "Missing save file must return false without throwing.");

            // 2. Corrupted bytes inside the account-scoped Single save path
            string scopedPath = SaveAccountScope.GetSingleSaveFilePath(tempSaveFileName);
            Directory.CreateDirectory(Path.GetDirectoryName(scopedPath));
            File.WriteAllBytes(scopedPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02 });
            Assert.DoesNotThrow(() =>
            {
                bool valid = saveSystem.HasValidSaveFile();
                Assert.IsFalse(valid, "Corrupted save file must return false cleanly.");
            });
        }

        [Test]
        [Description("Account-Scoped Save: Account A saves Single & Multi Slot 1 -> Account B sees neither and cannot load")]
        public void AccountScopedSave_Isolation_AccountACannotBeSeenByAccountB()
        {
            LocalSaveSystem saveSystem = CreateTempLocalSaveSystem();

            // Account A saves Singleplayer and Multiplayer Slot 1
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
            Assert.IsTrue(saveSystem.SaveDataForCurrentAccount(new LocalSaveData
            {
                SceneName = "Level_29",
                MapSeed = 777111,
                PlayerPosition = new Vector3(1f, 2f, 3f),
                InventoryItemIDs = new List<string> { "flashlight", "key_01" }
            }));

            Assert.IsTrue(MultiplayerLocalSaveSystem.SaveSlot(1, CreateSampleMultiSave("Room_A", "Level_0_Net"), out _));
            Assert.IsTrue(saveSystem.HasValidSaveFile());

            // Switch to Account B -> must see zero saves from Account A
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountB);
            Assert.IsFalse(saveSystem.HasValidSaveFile(), "Account B must not see Account A's Singleplayer save.");
            Assert.IsFalse(saveSystem.TryLoadValidatedSave(out _), "Account B must not load Account A's Singleplayer save.");

            List<MultiplayerSaveSlotSummary> slotsForB = MultiplayerLocalSaveSystem.GetAllSlotSummaries();
            int existingForB = 0;
            for (int i = 0; i < slotsForB.Count; i++)
            {
                if (slotsForB[i].Exists) existingForB++;
            }

            Assert.AreEqual(0, existingForB, "Account B must see 0 saved Multiplayer rooms.");
            Assert.IsFalse(MultiplayerLocalSaveSystem.TryLoadSlot(1, out _), "Account B must not load Slot 1.");
        }

        [Test]
        [Description("Account-Scoped Save: Manually copying Account A's .ter files into Account B's folder is rejected by ownerUserId")]
        public void AccountScopedSave_CopiedFilesFromAToB_RejectedByOwnerUserId()
        {
            LocalSaveSystem saveSystem = CreateTempLocalSaveSystem();

            // Account A creates valid Single & Multi saves
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
            Assert.IsTrue(saveSystem.SaveDataForCurrentAccount(new LocalSaveData
            {
                SceneName = "Level_0",
                MapSeed = 424242,
                InventoryItemIDs = new List<string> { "flashlight" }
            }));
            string singlePathA = SaveAccountScope.GetSingleSaveFilePath(tempSaveFileName);

            Assert.IsTrue(MultiplayerLocalSaveSystem.SaveSlot(1, CreateSampleMultiSave("Stolen_Room", "Level_29_Net"), out _));
            string multiPathA = MultiplayerLocalSaveSystem.GetSlotFilePath(1);

            // Manually copy Account A's encrypted files directly into Account B's directories
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountB);
            string singlePathB = SaveAccountScope.GetSingleSaveFilePath(tempSaveFileName);
            string multiPathB = MultiplayerLocalSaveSystem.GetSlotFilePath(1);
            Directory.CreateDirectory(Path.GetDirectoryName(singlePathB));
            Directory.CreateDirectory(Path.GetDirectoryName(multiPathB));
            File.Copy(singlePathA, singlePathB, overwrite: true);
            File.Copy(multiPathA, multiPathB, overwrite: true);

            // Account B must reject both copied files due to ownerUserId mismatch
            Assert.IsFalse(saveSystem.HasValidSaveFile(), "Copied Singleplayer .ter must be rejected when ownerUserId mismatches.");
            Assert.IsFalse(saveSystem.TryLoadValidatedSave(out _));
            Assert.IsFalse(MultiplayerLocalSaveSystem.TryLoadSlot(1, out _), "Copied Multiplayer .ter must be rejected when ownerUserId mismatches.");
        }

        [Test]
        [Description("Account-Scoped Save: Returning to Account A restores both Singleplayer and Multiplayer Slot 1 cleanly")]
        public void AccountScopedSave_SwitchBackToAccountA_LoadsSingleAndMultiSlot1()
        {
            LocalSaveSystem saveSystem = CreateTempLocalSaveSystem();

            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
            string expectedOwner = SaveAccountScope.GetCurrentAccountKey();
            Assert.IsTrue(saveSystem.SaveDataForCurrentAccount(new LocalSaveData
            {
                SceneName = "Level_29",
                MapSeed = 555666,
                PlayerPosition = new Vector3(4f, 1f, -2f),
                InventoryItemIDs = new List<string> { "flashlight", "medkit" }
            }));
            Assert.IsTrue(MultiplayerLocalSaveSystem.SaveSlot(1, CreateSampleMultiSave("Squad_Alpha", "Level_29_Net"), out _));

            // Switch to Account B and then back to Account A
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountB);
            Assert.IsFalse(saveSystem.HasValidSaveFile());

            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);
            Assert.IsTrue(saveSystem.HasValidSaveFile());
            Assert.IsTrue(saveSystem.TryLoadValidatedSave(out LocalSaveData restoredSingle));
            Assert.AreEqual(expectedOwner, restoredSingle.ownerUserId);
            Assert.AreEqual("Level_29", restoredSingle.SceneName);
            Assert.AreEqual(555666, restoredSingle.MapSeed);
            CollectionAssert.AreEqual(new[] { "flashlight", "medkit" }, restoredSingle.InventoryItemIDs);

            Assert.IsTrue(MultiplayerLocalSaveSystem.TryLoadSlot(1, out MultiplayerSaveData restoredMulti));
            Assert.AreEqual(expectedOwner, restoredMulti.ownerUserId);
            Assert.AreEqual("Squad_Alpha", restoredMulti.RoomName);
            Assert.AreEqual("Level_29_Net", restoredMulti.SceneName);
            Assert.AreEqual(2, restoredMulti.Seats.Count);
        }

        [Test]
        [Description("Account-Scoped Save: Multiplayer enforces max 4 slots and never deletes authsession.ter")]
        public void AccountScopedSave_MaxFourMultiSlotsAndPreservesAuthSession()
        {
            LocalSaveSystem saveSystem = CreateTempLocalSaveSystem();
            SaveAccountScope.SetTestAccountKeyOverride(tempAccountA);

            // Simulate authsession.ter in persistentDataPath root
            string mockAuthSessionPath = Path.Combine(Application.persistentDataPath, $"authsession_unittest_{System.Guid.NewGuid():N}.ter");
            const string mockAuthContent = "ENCRYPTED_AUTH_SESSION_BYTES";
            File.WriteAllText(mockAuthSessionPath, mockAuthContent);
            tempFilesToDelete.Add(mockAuthSessionPath);

            // Fill slots 1..4
            for (int slot = 1; slot <= MultiplayerLocalSaveSystem.MaxMultiSaveSlots; slot++)
            {
                Assert.IsTrue(MultiplayerLocalSaveSystem.SaveSlot(slot, CreateSampleMultiSave($"Room_{slot}", "Level_0_Net"), out _));
            }

            // Slot 5 must be rejected and no 5th file created
            Assert.IsFalse(MultiplayerLocalSaveSystem.SaveSlot(5, CreateSampleMultiSave("Room_5", "Level_0_Net"), out _));
            string[] savedMultiFiles = Directory.GetFiles(MultiplayerLocalSaveSystem.SaveDirectoryPath, "*.ter");
            Assert.AreEqual(4, savedMultiFiles.Length, "Multiplayer save directory must never contain more than 4 .ter files.");

            // Delete all saves and verify authsession file remains completely untouched
            saveSystem.DeleteSaveFile();
            for (int slot = 1; slot <= MultiplayerLocalSaveSystem.MaxMultiSaveSlots; slot++)
            {
                MultiplayerLocalSaveSystem.DeleteSlot(slot);
            }

            Assert.IsTrue(File.Exists(mockAuthSessionPath), "Auth session file must never be deleted by save operations.");
            Assert.AreEqual(mockAuthContent, File.ReadAllText(mockAuthSessionPath));
        }

        private LocalSaveSystem CreateTempLocalSaveSystem()
        {
            var saveGo = new GameObject("TestAccountLocalSave");
            createdObjects.Add(saveGo);
            var saveSystem = saveGo.AddComponent<LocalSaveSystem>();

            var so = new SerializedObject(saveSystem);
            so.FindProperty("saveFileName").stringValue = tempSaveFileName;
            so.ApplyModifiedPropertiesWithoutUndo();
            return saveSystem;
        }

        private static MultiplayerSaveData CreateSampleMultiSave(string roomName, string sceneName)
        {
            return new MultiplayerSaveData
            {
                RoomName = roomName,
                SceneName = sceneName,
                MapSeed = 12345,
                FloorIndex = 1,
                RoundCount = 3,
                Seats = new List<MultiplayerSeatSaveData>
                {
                    new MultiplayerSeatSaveData
                    {
                        SeatIndex = 0,
                        OriginalPlayerName = "HostA",
                        InventoryItemIds = new List<string> { "flashlight", "medkit" }
                    },
                    new MultiplayerSeatSaveData
                    {
                        SeatIndex = 1,
                        OriginalPlayerName = "ClientB",
                        InventoryItemIds = new List<string> { "bomb_normal" }
                    }
                }
            };
        }

        [Test]
        [Description("[TC-105] Missing permission: ElevatorTransition SP blocks scene transition when InteractionGate requirement is unmet")]
        public void TC105_ElevatorTransition_BlocksWhenGateUnmet()
        {
            var elevatorGo = new GameObject("TestElevator_TC105");
            createdObjects.Add(elevatorGo);
            var elevator = elevatorGo.AddComponent<ElevatorTransition>();

            var reqItem = ScriptableObject.CreateInstance<ItemDefinition>();
            reqItem.Id = "elevator_key";
            reqItem.DisplayName = "Elevator Key";
            createdObjects.Add(reqItem);

            var so = new SerializedObject(elevator);
            so.FindProperty("locked").boolValue = true;
            so.FindProperty("requirePlayerInsideToDepart").boolValue = false;
            so.FindProperty("targetSceneName").stringValue = "NextLevel";
            var reqProp = so.FindProperty("requirement");
            reqProp.FindPropertyRelative("requiredItem").objectReferenceValue = reqItem;
            reqProp.FindPropertyRelative("requiredFlag").stringValue = "elevator_repaired";
            so.ApplyModifiedPropertiesWithoutUndo();

            var playerGo = new GameObject("TestPlayer_TC105");
            createdObjects.Add(playerGo);
            var inv = playerGo.AddComponent<TER.Items.Inventory>();
            var flags = playerGo.AddComponent<GameFlagStore>();
            var context = new InteractionContext(playerGo, inv, flags);

            elevator.Interact(context);

            var soAfter = new SerializedObject(elevator);
            Assert.IsTrue(soAfter.FindProperty("locked").boolValue, "Elevator must remain locked when requirement is unmet.");

            var isTransitioningField = typeof(ElevatorTransition).GetField("isTransitioning", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse((bool)isTransitioningField.GetValue(elevator), "Elevator must not begin transition when gate is unmet.");
        }
    }
}

