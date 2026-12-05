#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Items;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC13_InventoryTests
    {
        private GameObject invObject;
        private Inventory inventory;
        private ItemDefinition testItem;

        [SetUp]
        public void SetUp()
        {
            invObject = new GameObject("TestInventory");
            inventory = invObject.AddComponent<Inventory>();

            testItem = ScriptableObject.CreateInstance<ItemDefinition>();
            testItem.Id = "item_key_card";
            testItem.DisplayName = "Key Card";
        }

        [TearDown]
        public void TearDown()
        {
            if (testItem != null)
                Object.DestroyImmediate(testItem);
            if (invObject != null)
                Object.DestroyImmediate(invObject);
        }

        [Test]
        [Description("[FNC13_UTC01] Adds item to inventory and verifies containment")]
        public void FNC13_UTC01_Add_Normal_ValidItemIncrementsCount()
        {
            inventory.Add(testItem);
            Assert.AreEqual(1, inventory.Items.Count);
            Assert.IsTrue(inventory.Has(testItem));
        }

        [Test]
        [Description("[FNC13_UTC02] Triggers OnItemAdded event on addition")]
        public void FNC13_UTC02_Add_Normal_TriggersEvent()
        {
            ItemDefinition receivedItem = null;
            inventory.OnItemAdded += item => receivedItem = item;

            inventory.Add(testItem);
            Assert.AreEqual(testItem, receivedItem);
        }

        [Test]
        [Description("[FNC13_UTC03] Verifies item existence by ID string")]
        public void FNC13_UTC03_Add_Normal_HasIdVerifiesCorrectly()
        {
            inventory.Add(testItem);
            Assert.IsTrue(inventory.HasId("item_key_card"));
        }

        [Test]
        [Description("[FNC13_UTC04] Adding null does not throw and preserves count")]
        public void FNC13_UTC04_Add_Abnormal_NullItemIgnored()
        {
            Assert.DoesNotThrow(() =>
            {
                inventory.Add(null);
            });
            Assert.AreEqual(0, inventory.Items.Count);
        }

        [Test]
        [Description("[FNC13_UTC05] Querying non-existent or empty ID returns false")]
        public void FNC13_UTC05_Add_Boundary_NonExistentIdReturnsFalse()
        {
            inventory.Add(testItem);
            Assert.IsFalse(inventory.HasId("non_existent_id"));
            Assert.IsFalse(inventory.HasId(string.Empty));
        }
    }
}
#endif

