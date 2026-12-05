#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Puzzles.Pouring;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC06_PouringResetFromTests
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
        }

        [TearDown]
        public void TearDown()
        {
            if (definition != null)
                Object.DestroyImmediate(definition);
        }

        [Test]
        [Description("[FNC06_UTC01] Initializes vessel A starting amount to 8L")]
        public void FNC06_UTC01_ResetFrom_Normal_VesselAStartAmount()
        {
            state.ResetFrom(definition);
            Assert.AreEqual(8, state.GetAmount("A"));
        }

        [Test]
        [Description("[FNC06_UTC02] Initializes vessel B starting amount to 0L")]
        public void FNC06_UTC02_ResetFrom_Normal_VesselBStartAmount()
        {
            state.ResetFrom(definition);
            Assert.AreEqual(0, state.GetAmount("B"));
        }

        [Test]
        [Description("[FNC06_UTC03] Initializes vessel C starting amount to 0L")]
        public void FNC06_UTC03_ResetFrom_Normal_VesselCStartAmount()
        {
            state.ResetFrom(definition);
            Assert.AreEqual(0, state.GetAmount("C"));
        }

        [Test]
        [Description("[FNC06_UTC04] Handles null definition gracefully without exception")]
        public void FNC06_UTC04_ResetFrom_Abnormal_NullDefinition()
        {
            Assert.DoesNotThrow(() =>
            {
                state.ResetFrom(null);
            });
            Assert.AreEqual(0, state.GetAmount("A"));
        }

        [Test]
        [Description("[FNC06_UTC05] Clamps starting amount exceeding capacity to capacity")]
        public void FNC06_UTC05_ResetFrom_Boundary_StartAmountExceedsCapacity()
        {
            definition.Vessels[1].StartAmount = 99; // Cap is 5
            state.ResetFrom(definition);
            Assert.AreEqual(5, state.GetAmount("B"), "StartAmount should be clamped to Capacity (5).");
        }
    }
}
#endif

