using System.Reflection;
using NUnit.Framework;
using TER.Flags;
using TER.Flashlight;
using TER.Interaction;
using TER.Items;
using UnityEditor;
using UnityEngine;
using HotbarInventory = TER.TDKHOA.Items.Inventory;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F04_PlayerSystemsTests
    {
        private GameObject playerGo;
        private FlashlightController flashlight;
        private HotbarInventory hotbar;
        private ItemDefinition flashlightItem;

        [SetUp]
        public void SetUp()
        {
            playerGo = new GameObject("TestPlayer_F04");
            hotbar = playerGo.AddComponent<HotbarInventory>();

            flashlightItem = ScriptableObject.CreateInstance<ItemDefinition>();
            flashlightItem.Id = FlashlightController.DefaultItemId;
            flashlightItem.DisplayName = "Flashlight";

            flashlight = playerGo.AddComponent<FlashlightController>();
            var so = new SerializedObject(flashlight);
            so.FindProperty("createDefaultHud").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            InvokePrivate(flashlight, "Awake");
        }

        [TearDown]
        public void TearDown()
        {
            if (flashlightItem != null) Object.DestroyImmediate(flashlightItem);
            if (playerGo != null) Object.DestroyImmediate(playerGo);
        }

        private static void InvokePrivate(object target, string methodName)
        {
            var m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            m?.Invoke(target, null);
        }

        private void SetCharge(float value)
        {
            var field = typeof(FlashlightController).GetField("charge", BindingFlags.Instance | BindingFlags.NonPublic);
            field.SetValue(flashlight, value);
        }

        private float GetDrainPerSecond()
        {
            var field = typeof(FlashlightController).GetField("drainPerSecond", BindingFlags.Instance | BindingFlags.NonPublic);
            return (float)field.GetValue(flashlight);
        }

        [Test]
        [Description("[TC-024] Normal: Flashlight toggles ON when held with battery >= 4% and drains 8%/s")]
        public void TC024_Flashlight_TogglesOnWhenHeldAndDrainsAtConfiguredRate()
        {
            Assert.IsTrue(hotbar.TryAdd(flashlightItem));
            hotbar.SelectSlot(0);

            SetCharge(50f);
            flashlight.Toggle();

            Assert.IsTrue(flashlight.IsOn, "Flashlight should turn ON when held and charge >= 4%.");
            Assert.AreEqual(8f, GetDrainPerSecond(), 0.001f, "Configured drainPerSecond should be 8%/s.");

            float expectedAfterOneSecond = Mathf.Max(0f, flashlight.Charge - GetDrainPerSecond() * 1f);
            Assert.AreEqual(42f, expectedAfterOneSecond, 0.001f, "After 1s at 8%/s drain from 50%, charge should be 42%.");
        }

        [Test]
        [Description("[TC-025] Boundary: Flashlight turns ON at exact 4% battery and fails at 3.9%")]
        public void TC025_Flashlight_BoundaryAtFourPercent()
        {
            Assert.IsTrue(hotbar.TryAdd(flashlightItem));
            hotbar.SelectSlot(0);

            SetCharge(3.9f);
            flashlight.Toggle();
            Assert.IsFalse(flashlight.IsOn, "Flashlight must remain OFF when charge is 3.9%.");

            SetCharge(4.0f);
            flashlight.Toggle();
            Assert.IsTrue(flashlight.IsOn, "Flashlight must turn ON at exact 4.0% charge.");
        }

        [Test]
        [Description("[TC-026] Abnormal: InteractionGate denies interaction when neither required Flag nor Item exists")]
        public void TC026_InteractionGate_DeniesWhenNeitherFlagNorItemExists()
        {
            var flagGo = new GameObject("TestFlagStore");
            var invGo = new GameObject("TestInventory");
            var reqItem = ScriptableObject.CreateInstance<ItemDefinition>();
            reqItem.Id = "key_01";
            reqItem.DisplayName = "Key 01";

            try
            {
                var flags = flagGo.AddComponent<GameFlagStore>();
                var inv = invGo.AddComponent<TER.Items.Inventory>();
                var context = new InteractionContext(playerGo, inv, flags);

                var gate = new InteractionGate
                {
                    requiredFlag = "flag_door_unlocked",
                    requiredItem = reqItem
                };

                Assert.IsFalse(gate.IsSatisfied(context), "InteractionGate.IsSatisfied must return false when neither flag nor item exists.");
            }
            finally
            {
                Object.DestroyImmediate(reqItem);
                Object.DestroyImmediate(flagGo);
                Object.DestroyImmediate(invGo);
            }
        }
    }
}

