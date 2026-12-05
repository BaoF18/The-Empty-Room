#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Puzzles.Pouring;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC07_PouringCanPumpTests
    {
        private PouringPuzzleDefinition definition;
        private PouringPuzzleState state;

        [SetUp]
        public void SetUp()
        {
            definition = ScriptableObject.CreateInstance<PouringPuzzleDefinition>();
            definition.Vessels = new PouringVesselConfig[]
            {
                new PouringVesselConfig { Id = "A", Capacity = 8, StartAmount = 8 },
                new PouringVesselConfig { Id = "B", Capacity = 5, StartAmount = 0 },
                new PouringVesselConfig { Id = "C", Capacity = 3, StartAmount = 0 }
            };
            state = new PouringPuzzleState();
            state.ResetFrom(definition);
        }

        [TearDown]
        public void TearDown()
        {
            if (definition != null)
                Object.DestroyImmediate(definition);
        }

        [Test]
        [Description("[FNC07_UTC01] Validates water transfer from full vessel A to empty vessel B")]
        public void FNC07_UTC01_CanPump_Normal_ValidTransfer()
        {
            bool can = state.CanPump(definition, "A", "B");
            Assert.IsTrue(can, "Should be able to pump from A (8L) to B (0L / cap 5).");
        }

        [Test]
        [Description("[FNC07_UTC02] Prevents transfer from empty vessel B to vessel C")]
        public void FNC07_UTC02_CanPump_Normal_FromEmptyVessel()
        {
            bool can = state.CanPump(definition, "B", "C");
            Assert.IsFalse(can, "Cannot pump from an empty vessel.");
        }

        [Test]
        [Description("[FNC07_UTC03] Prevents self-transfer within the same vessel")]
        public void FNC07_UTC03_CanPump_Normal_SameVessel()
        {
            bool can = state.CanPump(definition, "A", "A");
            Assert.IsFalse(can, "Cannot pump to the same vessel.");
        }

        [Test]
        [Description("[FNC07_UTC04] Handles non-existent vessel ID safely")]
        public void FNC07_UTC04_CanPump_Abnormal_NonExistentVessel()
        {
            bool can = state.CanPump(definition, "A", "NonExistentVessel");
            Assert.IsFalse(can, "Non-existent vessel should return false.");
        }

        [Test]
        [Description("[FNC07_UTC05] Prevents pump when target vessel is completely full")]
        public void FNC07_UTC05_CanPump_Boundary_TargetVesselFull()
        {
            state.Pump(definition, "A", "B"); // B is now 5L (full)
            bool can = state.CanPump(definition, "A", "B");
            Assert.IsFalse(can, "Cannot pump to a completely full vessel.");
        }
    }
}
#endif

