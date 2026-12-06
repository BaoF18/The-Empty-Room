using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.EnemyAI;
using TER.Items;
using TER.Radar;
using TMPro;
using UnityEngine;
using HotbarInventory = TER.TDKHOA.Items.Inventory;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F07_RadarTests
    {
        private readonly List<Object> createdObjects = new();
        private GameObject playerGo;
        private HotbarInventory hotbar;
        private RadarScreenState screenState;
        private ItemDefinition radarItem;
        private ItemDefinition otherItem;

        [SetUp]
        public void SetUp()
        {
            playerGo = new GameObject("TestPlayer_F07");
            createdObjects.Add(playerGo);

            hotbar = playerGo.AddComponent<HotbarInventory>();
            screenState = playerGo.AddComponent<RadarScreenState>();

            radarItem = ScriptableObject.CreateInstance<ItemDefinition>();
            radarItem.Id = RadarHoldGate.DefaultItemId; // "R1"
            radarItem.DisplayName = "Radar";
            createdObjects.Add(radarItem);

            otherItem = ScriptableObject.CreateInstance<ItemDefinition>();
            otherItem.Id = "flashlight";
            otherItem.DisplayName = "Flashlight";
            createdObjects.Add(otherItem);
        }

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
        [Description("[TC-045] Normal: RadarScreenState cycles Menu -> Distance -> Map and activates only for Id == 'R1'")]
        public void TC045_RadarScreenState_CyclesAndRequiresR1()
        {
            Assert.IsFalse(screenState.TrySelect(RadarScreen.Distance), "Should fail when no item is held.");

            hotbar.TryAdd(otherItem);
            hotbar.SelectSlot(0);
            Assert.IsFalse(screenState.TrySelect(RadarScreen.Distance), "Should fail when holding non-R1 item.");

            hotbar.TryAdd(radarItem);
            hotbar.SelectSlot(1);

            Assert.AreEqual(RadarScreen.Menu, screenState.Current);
            Assert.IsTrue(screenState.TrySelect(RadarScreen.Distance));
            Assert.AreEqual(RadarScreen.Distance, screenState.Current);
            Assert.IsTrue(screenState.TrySelect(RadarScreen.Map));
            Assert.AreEqual(RadarScreen.Map, screenState.Current);
            Assert.IsTrue(screenState.TrySelect(RadarScreen.Menu));
            Assert.AreEqual(RadarScreen.Menu, screenState.Current);
        }

        [Test]
        [Description("[TC-046] Boundary: RadarSystem distance color thresholds at 8.01m (White), 8.0m (Yellow), 3.0m (Red)")]
        public void TC046_RadarSystem_DistanceColorThresholds()
        {
            var radarGo = new GameObject("TestRadarSystem");
            createdObjects.Add(radarGo);
            radarGo.transform.position = Vector3.zero;

            var radar = radarGo.AddComponent<RadarSystem>();

            var numGo = new GameObject("Num");
            createdObjects.Add(numGo);
            numGo.transform.SetParent(radarGo.transform, false);
            var numText = numGo.AddComponent<TextMeshProUGUI>();

            var enemyGo = new GameObject("TestStaticDistanceEnemy");
            createdObjects.Add(enemyGo);
            enemyGo.AddComponent<StaticDistanceEnemy>();

            var autoLink = typeof(RadarSystem).GetMethod("AutoLinkUI", BindingFlags.Instance | BindingFlags.NonPublic);
            var pingMethod = typeof(RadarSystem).GetMethod("PingDistanceToPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
            var pingTimerField = typeof(RadarSystem).GetField("pingTimer", BindingFlags.Instance | BindingFlags.NonPublic);
            var intervalField = typeof(RadarSystem).GetField("currentPingInterval", BindingFlags.Instance | BindingFlags.NonPublic);

            autoLink.Invoke(radar, null);

            // 8.01m -> White
            enemyGo.transform.position = new Vector3(0f, 0f, 8.01f);
            intervalField.SetValue(radar, 0.1f);
            pingTimerField.SetValue(radar, 1f);
            pingMethod.Invoke(radar, null);
            Assert.AreEqual(Color.white, numText.color, "Distance 8.01m should display White.");

            // 8.0m -> Yellow
            enemyGo.transform.position = new Vector3(0f, 0f, 8.0f);
            pingTimerField.SetValue(radar, 1f);
            pingMethod.Invoke(radar, null);
            Assert.AreEqual(Color.yellow, numText.color, "Distance 8.0m should display Yellow.");

            // 3.0m -> Red
            enemyGo.transform.position = new Vector3(0f, 0f, 3.0f);
            pingTimerField.SetValue(radar, 1f);
            pingMethod.Invoke(radar, null);
            Assert.AreEqual(Color.red, numText.color, "Distance 3.0m should display Red.");
        }

        [Test]
        [Description("[TC-047] Abnormal: RadarDisplay stays disabled when holding non-R1 item or null")]
        public void TC047_RadarHoldGate_DisabledForNonR1OrNull()
        {
            hotbar.SelectSlot(-1);
            Assert.IsFalse(RadarHoldGate.IsHoldingRadar(hotbar), "Should return false when holding null.");

            hotbar.TryAdd(otherItem);
            hotbar.SelectSlot(0);
            Assert.IsFalse(RadarHoldGate.IsHoldingRadar(hotbar), "Should return false when holding non-R1 item.");
        }

        [Test]
        [Description("[TC-048] Rejected input: Pressing R to scan while on Menu or Map screen is rejected")]
        public void TC048_RadarSystem_RejectsScanWhenNotOnDistanceScreen()
        {
            var radarGo = new GameObject("TestRadarReject");
            createdObjects.Add(radarGo);
            var radar = radarGo.AddComponent<RadarSystem>();

            var numGo = new GameObject("Num");
            createdObjects.Add(numGo);
            numGo.transform.SetParent(radarGo.transform, false);
            numGo.AddComponent<TextMeshProUGUI>();
            numGo.SetActive(false); // Menu or Map screen: Distance Num UI is inactive

            bool broadcastFired = false;
            void OnBroadcast(bool active, Vector3 pos)
            {
                if (active) broadcastFired = true;
            }

            RadarSystem.OnRadarSignalBroadcast += OnBroadcast;
            try
            {
                var isHoldingMethod = typeof(RadarSystem).GetMethod("IsHoldingAndOnRadarScreen", BindingFlags.Instance | BindingFlags.NonPublic);
                bool canScan = (bool)isHoldingMethod.Invoke(radar, null);

                Assert.IsFalse(canScan, "IsHoldingAndOnRadarScreen must return false when Distance screen UI is inactive.");
                Assert.IsFalse(radar.IsRadarActive, "Radar must remain inactive.");
                Assert.IsFalse(broadcastFired, "OnRadarSignalBroadcast(true) must not be emitted.");
            }
            finally
            {
                RadarSystem.OnRadarSignalBroadcast -= OnBroadcast;
            }
        }
    }
}

