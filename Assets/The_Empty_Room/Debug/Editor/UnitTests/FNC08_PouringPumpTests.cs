#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Puzzles.Pouring;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC08_PouringPumpTests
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
        [Description("[FNC08_UTC01] Transfers 5L from Vessel A to Vessel B up to capacity")]
        public void FNC08_UTC01_Pump_Normal_FillTargetToCapacity()
        {
            int transferred = state.Pump(definition, "A", "B");
            Assert.AreEqual(5, transferred);
            Assert.AreEqual(3, state.GetAmount("A"));
            Assert.AreEqual(5, state.GetAmount("B"));
        }

        [Test]
        [Description("[FNC08_UTC02] Transfers remainder from Vessel A to Vessel C")]
        public void FNC08_UTC02_Pump_Normal_TransferRemainder()
        {
            state.Pump(definition, "A", "B"); // A=3, B=5
            int transferred = state.Pump(definition, "A", "C"); // A=0, C=3
            Assert.AreEqual(3, transferred);
            Assert.AreEqual(0, state.GetAmount("A"));
            Assert.AreEqual(3, state.GetAmount("C"));
        }

        [Test]
        [Description("[FNC08_UTC03] Partial fill when source amount is less than target capacity")]
        public void FNC08_UTC03_Pump_Normal_PartialFill()
        {
            state.Pump(definition, "A", "C"); // A=5, C=3
            state.Pump(definition, "C", "B"); // C=0, B=3 (B cap 5, takes 3)
            Assert.AreEqual(3, state.GetAmount("B"));
            Assert.AreEqual(0, state.GetAmount("C"));
        }

        [Test]
        [Description("[FNC08_UTC04] Pumping from empty vessel transfers 0")]
        public void FNC08_UTC04_Pump_Abnormal_EmptySourceVessel()
        {
            int transferred = state.Pump(definition, "B", "C");
            Assert.AreEqual(0, transferred);
            Assert.AreEqual(0, state.GetAmount("B"));
            Assert.AreEqual(0, state.GetAmount("C"));
        }

        [Test]
        [Description("[FNC08_UTC05] Pumping into full vessel transfers 0")]
        public void FNC08_UTC05_Pump_Boundary_TargetAlreadyFull()
        {
            state.Pump(definition, "A", "B"); // B is full (5L)
            int transferred = state.Pump(definition, "A", "B");
            Assert.AreEqual(0, transferred);
            Assert.AreEqual(3, state.GetAmount("A"));
            Assert.AreEqual(5, state.GetAmount("B"));
        }
    }
}
#endif

