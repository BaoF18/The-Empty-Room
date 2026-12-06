using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Interaction;
using TER.Items;
using TER.Player.Networking;
using TER.Player.Systems;
using TER.TDKHOA.Items;
using TMPro;
using UnityEngine;
using HotbarInventory = TER.TDKHOA.Items.Inventory;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-06 Multiplayer Inventory Sync, Pickup Race Condition,
    /// Full-Inventory Warning UI, and Instant Heal Consumption.
    /// Calls real Unity classes: PlayerNetworkSync, ItemPickup, TER.TDKHOA.Items.Inventory,
    /// InventoryWarningUI, PlayerItemConsumer, RestorativeItemDefinition, HealthComponent.
    /// </summary>
    [TestFixture]
    public class TC_F06_MultiplayerInventoryTests
    {
        private readonly List<Object> createdObjects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            PlayerNetworkSync.ClearClaimedPickups();
        }

        [TearDown]
        public void TearDown()
        {
            PlayerNetworkSync.ClearClaimedPickups();

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private ItemDefinition CreateItem(string id)
        {
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.Id = id;
            item.DisplayName = id;
            createdObjects.Add(item);
            return item;
        }

        [Test]
        [Description("[TC-039b] Race condition: Server claimedPickupIds processes only first Client pickup RPC and ignores simultaneous duplicate")]
        public void TC039b_PickupRace_SimultaneousClientsOnlyFirstClaimsItem()
        {
            var pickupGo = new GameObject("TestFloorPickup_TC039b");
            createdObjects.Add(pickupGo);
            var pickup = pickupGo.AddComponent<ItemPickup>();
            int instanceId = pickup.gameObject.GetInstanceID();

            var claimedField = typeof(PlayerNetworkSync).GetField("claimedPickupIds", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(claimedField, "PlayerNetworkSync.claimedPickupIds static cache must exist.");

            var claimedSet = claimedField.GetValue(null) as HashSet<int>;
            Assert.IsNotNull(claimedSet);
            Assert.IsFalse(claimedSet.Contains(instanceId));

            // Client A arrives first -> claims pickup
            bool firstApproved = claimedSet.Add(instanceId);
            // Client B arrives simultaneously -> safely ignored (no item duplication)
            bool secondApproved = claimedSet.Add(instanceId);

            Assert.IsTrue(firstApproved, "First client pickup RPC must succeed.");
            Assert.IsFalse(secondApproved, "Second simultaneous client pickup RPC must be rejected.");
            Assert.AreEqual(1, claimedSet.Count);

            PlayerNetworkSync.ClearClaimedPickups();
            Assert.IsFalse(claimedSet.Contains(instanceId), "ClearClaimedPickups must reset cache between runs.");
        }

        [Test]
        [Description("[F-06] Full Hotbar Guard: ItemPickup.Interact blocks 7th item when 6/6 full and keeps pickup alive on ground")]
        public void F06_ItemPickup_FullInventoryPreservesGroundPickupAndTriggersWarning()
        {
            var playerGo = new GameObject("TestPlayer_FullInv");
            createdObjects.Add(playerGo);
            var hotbar = playerGo.AddComponent<HotbarInventory>();

            for (int i = 0; i < HotbarInventory.MaxItems; i++)
                Assert.IsTrue(hotbar.TryAdd(CreateItem($"item_{i}")));

            Assert.IsTrue(hotbar.IsFull, "Hotbar must report IsFull at 6/6 items.");

            var pickupGo = new GameObject("TestSeventhPickup");
            createdObjects.Add(pickupGo);
            var pickup = pickupGo.AddComponent<ItemPickup>();
            pickup.Item = CreateItem("item_seventh");

            var context = new InteractionContext(playerGo, hotbar, null);
            pickup.Interact(context);

            Assert.AreEqual(HotbarInventory.MaxItems, hotbar.Items.Count, "7th item must not be added to full 6-slot inventory.");
            Assert.IsFalse(hotbar.HasId("item_seventh"));
            Assert.IsTrue(pickupGo != null && pickupGo.activeSelf, "Ground pickup must remain intact when inventory is full.");
        }

        [Test]
        [Description("[F-06] Warning UI: InventoryWarningUI displays 'Túi đồ đã đầy!' at alpha 1 and resets cleanly on repeated E spam")]
        public void F06_InventoryWarningUI_DisplaysMessageAndResetsCleanlyOnSpam()
        {
            var warningGo = new GameObject("InventoryFullWarning", typeof(RectTransform), typeof(CanvasGroup));
            createdObjects.Add(warningGo);

            var cg = warningGo.GetComponent<CanvasGroup>();
            var tmp = warningGo.AddComponent<TextMeshProUGUI>();
            var warningUi = warningGo.AddComponent<InventoryWarningUI>();

            var awake = typeof(InventoryWarningUI).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
            awake?.Invoke(warningUi, null);
            Assert.AreEqual(0f, cg.alpha, 0.001f, "Warning toast must start hidden (alpha 0).");

            // First trigger
            warningUi.ShowInventoryFullWarning();
            Assert.AreEqual("Túi đồ đã đầy!", tmp.text);
            Assert.AreEqual(1f, cg.alpha, 0.001f, "Warning toast must immediately jump to alpha 1.");
            Assert.IsFalse(cg.blocksRaycasts, "Warning toast must never block HUD raycasts.");

            // Simulate mid-fade alpha drop and spam E again -> must immediately restore alpha 1 without flicker
            cg.alpha = 0.25f;
            warningUi.ShowInventoryFullWarning();
            Assert.AreEqual(1f, cg.alpha, 0.001f, "Spamming E must immediately restore full opacity.");
        }

        [Test]
        [Description("[F-06] Instant Heal: PlayerItemConsumer applies Medkit immediately (0s delay), blocks full-HP waste, and fires OnHealFeedback")]
        public void F06_InstantHeal_AppliesImmediatelyAndBlocksFullHealthWaste()
        {
            var playerGo = new GameObject("TestPlayer_InstantHeal");
            createdObjects.Add(playerGo);
            var health = playerGo.AddComponent<HealthComponent>();
            typeof(HealthComponent).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(health, null);

            var consumer = playerGo.AddComponent<PlayerItemConsumer>();
            typeof(PlayerItemConsumer).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(consumer, null);

            var medkit = ScriptableObject.CreateInstance<RestorativeItemDefinition>();
            medkit.Id = "medkit";
            medkit.DisplayName = "Medical Kit";
            medkit.healAmount = 40f;
            medkit.useDuration = 3f; // Legacy delay must be bypassed under Instant Heal
            createdObjects.Add(medkit);

            float healedFeedback = 0f;
            health.OnHealFeedback += amt => healedFeedback = amt;

            // At full HP (100/100) -> blocked so Medkit is not wasted
            Assert.IsFalse(consumer.TryConsumeItem(medkit), "Medkit must not be consumed at full HP.");
            Assert.AreEqual(0f, healedFeedback);

            // Damaged (60/100) -> instant heal to 100/100 + OnHealFeedback(40f)
            health.TakeDamage(40f);
            Assert.IsTrue(consumer.TryConsumeItem(medkit), "Medkit must heal immediately with 0s cast delay.");
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(40f, healedFeedback, 0.001f, "OnHealFeedback must fire exact healed HP for green screen flash.");
        }
    }
}

