#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Puzzles.Pouring;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC09_PouringIsWinTests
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
            definition.WinRules = new PouringWinRule[]
            {
                new PouringWinRule { VesselId = "A", Amount = 4 },
                new PouringWinRule { VesselId = "B", Amount = 4 }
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
        [Description("[FNC09_UTC01] Evaluates initial state as not won")]
        public void FNC09_UTC01_IsWin_Normal_InitialStateNotWon()
        {
            Assert.IsFalse(state.IsWin(definition));
        }

        [Test]
        [Description("[FNC09_UTC02] Evaluates valid target distribution (4L, 4L) as won")]
        public void FNC09_UTC02_IsWin_Normal_TargetDistributionWon()
        {
            // Solve water pouring puzzle to achieve A=4, B=4
            // 1. A -> B (A=3, B=5, C=0)
            state.Pump(definition, "A", "B");
            // 2. B -> C (A=3, B=2, C=3)
            state.Pump(definition, "B", "C");
            // 3. C -> A (A=6, B=2, C=0)
            state.Pump(definition, "C", "A");
            // 4. B -> C (A=6, B=0, C=2)
            state.Pump(definition, "B", "C");
            // 5. A -> B (A=1, B=5, C=2)
            state.Pump(definition, "A", "B");
            // 6. B -> C (A=1, B=4, C=3)
            state.Pump(definition, "B", "C");
            // 7. C -> A (A=4, B=4, C=0)
            state.Pump(definition, "C", "A");

            Assert.AreEqual(4, state.GetAmount("A"));
            Assert.AreEqual(4, state.GetAmount("B"));
            Assert.IsTrue(state.IsWin(definition), "Puzzle state (4L, 4L) must evaluate to Win.");
        }

        [Test]
        [Description("[FNC09_UTC03] Evaluates intermediate state as not won")]
        public void FNC09_UTC03_IsWin_Normal_IntermediateStateNotWon()
        {
            state.Pump(definition, "A", "B"); // A=3, B=5
            Assert.IsFalse(state.IsWin(definition));
        }

        [Test]
        [Description("[FNC09_UTC04] Handles null or empty win rules returning false")]
        public void FNC09_UTC04_IsWin_Abnormal_NullWinRules()
        {
            definition.WinRules = null;
            Assert.IsFalse(state.IsWin(definition));
        }

        [Test]
        [Description("[FNC09_UTC05] Evaluates state where only 1 of 2 win rules is met as not won")]
        public void FNC09_UTC05_IsWin_Boundary_PartialRuleMatch()
        {
            // Set A=4, B=3 (rule requires B=4)
            // Manual adjustment by setting directly in state through sequence
            state.Pump(definition, "A", "B"); // A=3, B=5
            state.Pump(definition, "B", "C"); // A=3, B=2, C=3
            state.Pump(definition, "C", "A"); // A=6, B=2, C=0
            state.Pump(definition, "B", "C"); // A=6, B=0, C=2
            state.Pump(definition, "A", "B"); // A=1, B=5, C=2
            state.Pump(definition, "B", "C"); // A=1, B=4, C=3 -> Here B=4, but A=1
            Assert.AreEqual(1, state.GetAmount("A"));
            Assert.AreEqual(4, state.GetAmount("B"));
            Assert.IsFalse(state.IsWin(definition), "Partial rule fulfillment must not trigger win.");
        }
    }
}
#endif

