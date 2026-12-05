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
        private string tempSaveFileName;
        private string tempSaveFullPath;

        [SetUp]
        public void SetUp()
        {
            tempSaveFileName = $"test_gamesave_{System.Guid.NewGuid():N}.ter";
            tempSaveFullPath = Path.Combine(Application.persistentDataPath, tempSaveFileName);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(tempSaveFullPath) && File.Exists(tempSaveFullPath))
            {
                File.Delete(tempSaveFullPath);
            }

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
            string[] keysToBackup =
            {
                SaveManager.Keys.TV_PARKING_COMPLETED,
                SaveManager.Keys.SAFE_BOX_UNLOCKED,
                SaveManager.Keys.LIVE_OR_DIE_WIN,
                SaveManager.Keys.DTH_REMOVE_STARTING_KEYS,
                SaveManager.Keys.CURRENT_TASK_ORDER,
                SaveManager.Keys.PLAYER_COINS,
                "Audio_Master",
                "MouseSens"
            };

            var hadKey = new Dictionary<string, bool>();
            var intBackup = new Dictionary<string, int>();
            var floatBackup = new Dictionary<string, float>();

            foreach (string key in keysToBackup)
            {
                hadKey[key] = PlayerPrefs.HasKey(key);
                if (key == "Audio_Master" || key == "MouseSens")
                    floatBackup[key] = PlayerPrefs.GetFloat(key, 1f);
                else
                    intBackup[key] = PlayerPrefs.GetInt(key, 0);
            }

            try
            {
                PlayerPrefs.SetInt(SaveManager.Keys.TV_PARKING_COMPLETED, 1);
                PlayerPrefs.SetInt(SaveManager.Keys.SAFE_BOX_UNLOCKED, 1);
                PlayerPrefs.SetInt(SaveManager.Keys.LIVE_OR_DIE_WIN, 1);
                PlayerPrefs.SetInt(SaveManager.Keys.PLAYER_COINS, 99);
                PlayerPrefs.SetFloat("Audio_Master", 0.65f);
                PlayerPrefs.SetFloat("MouseSens", 2.4f);
                PlayerPrefs.Save();

                SaveManager.ResetAllGameProgress(resetCoins: true, defaultCoinAmount: 30);

                Assert.IsFalse(PlayerPrefs.HasKey(SaveManager.Keys.TV_PARKING_COMPLETED));
                Assert.IsFalse(PlayerPrefs.HasKey(SaveManager.Keys.SAFE_BOX_UNLOCKED));
                Assert.IsFalse(PlayerPrefs.HasKey(SaveManager.Keys.LIVE_OR_DIE_WIN));
                Assert.AreEqual(30, PlayerPrefs.GetInt(SaveManager.Keys.PLAYER_COINS));

                Assert.AreEqual(0.65f, PlayerPrefs.GetFloat("Audio_Master"), 0.001f, "Audio_Master must be preserved.");
                Assert.AreEqual(2.4f, PlayerPrefs.GetFloat("MouseSens"), 0.001f, "MouseSens must be preserved.");
            }
            finally
            {
                foreach (string key in keysToBackup)
                {
                    if (!hadKey[key])
                        PlayerPrefs.DeleteKey(key);
                    else if (floatBackup.TryGetValue(key, out float fv))
                        PlayerPrefs.SetFloat(key, fv);
                    else if (intBackup.TryGetValue(key, out int iv))
                        PlayerPrefs.SetInt(key, iv);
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

            // 2. Corrupted bytes
            File.WriteAllBytes(tempSaveFullPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02 });
            Assert.DoesNotThrow(() =>
            {
                bool valid = saveSystem.HasValidSaveFile();
                Assert.IsFalse(valid, "Corrupted save file must return false cleanly.");
            });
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

