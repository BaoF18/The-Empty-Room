using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Items;
using UnityEngine;
using HotbarInventory = TER.TDKHOA.Items.Inventory;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F06_InventoryTests
    {
        private readonly List<Object> createdObjects = new();
        private GameObject invGo;
        private TER.Items.Inventory baseInventory;
        private HotbarInventory hotbarInventory;

        [SetUp]
        public void SetUp()
        {
            invGo = new GameObject("TestInventory_F06");
            createdObjects.Add(invGo);
            baseInventory = invGo.AddComponent<TER.Items.Inventory>();

            var hotbarGo = new GameObject("TestHotbar_F06");
            createdObjects.Add(hotbarGo);
            hotbarInventory = hotbarGo.AddComponent<HotbarInventory>();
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

        private ItemDefinition CreateItem(string id)
        {
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.Id = id;
            item.DisplayName = id;
            createdObjects.Add(item);
            return item;
        }

        [Test]
        [Description("[TC-038] Normal: Inventory adds valid item, verifies containment by ID and fires OnItemAdded")]
        public void TC038_Inventory_AddValidItem_VerifiesIdAndFiresEventOnce()
        {
            var item = CreateItem("item_key_01");
            int eventCount = 0;
            ItemDefinition lastAdded = null;
            baseInventory.OnItemAdded += added =>
            {
                eventCount++;
                lastAdded = added;
            };

            baseInventory.Add(item);

            Assert.AreEqual(1, eventCount, "OnItemAdded should fire exactly once.");
            Assert.AreSame(item, lastAdded);
            Assert.IsTrue(baseInventory.HasId("item_key_01"), "HasId should return true for added item ID.");
        }

        [Test]
        [Description("[TC-039] Boundary: 6-slot hotbar rejects 7th item when full; re-selecting active slot unequips to -1")]
        public void TC039_Hotbar_RejectsSeventhItemAndReselectUnequips()
        {
            for (int i = 0; i < HotbarInventory.MaxItems; i++)
            {
                Assert.IsTrue(hotbarInventory.TryAdd(CreateItem($"slot_{i}")), $"Slot {i} should be added.");
            }

            Assert.IsTrue(hotbarInventory.IsFull);
            Assert.IsFalse(hotbarInventory.TryAdd(CreateItem("slot_7")), "7th item must be rejected when 6-slot hotbar is full.");
            Assert.AreEqual(HotbarInventory.MaxItems, hotbarInventory.Items.Count);

            hotbarInventory.SelectSlot(2);
            Assert.AreEqual(2, hotbarInventory.SelectedSlot);

            var handleSlotMethod = typeof(HotbarInventory).GetMethod("HandleSlotKeyPressed", BindingFlags.Instance | BindingFlags.NonPublic);
            handleSlotMethod.Invoke(hotbarInventory, new object[] { 2 });

            Assert.AreEqual(-1, hotbarInventory.SelectedSlot, "Re-selecting active slot must unequip to -1.");
        }

        [Test]
        [Description("[TC-040] Abnormal: Adding null item does not throw and preserves inventory count")]
        public void TC040_Inventory_AddNullItem_DoesNotThrowAndPreservesCount()
        {
            baseInventory.Add(CreateItem("existing_item"));
            Assert.DoesNotThrow(() => baseInventory.Add(null));
            Assert.AreEqual(1, baseInventory.Items.Count);
        }
    }
}

