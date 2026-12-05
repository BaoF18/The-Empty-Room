using NUnit.Framework;
using TER.Puzzles.Go;
using TER.Puzzles.Pouring;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F10_PuzzleLogicTests
    {
        private PouringPuzzleDefinition pouringDef;
        private PouringPuzzleState pouringState;

        [SetUp]
        public void SetUp()
        {
            pouringDef = ScriptableObject.CreateInstance<PouringPuzzleDefinition>();
            pouringDef.Vessels = new PouringVesselConfig[]
            {
                new PouringVesselConfig { Id = "A", Capacity = 8, StartAmount = 8 },
                new PouringVesselConfig { Id = "B", Capacity = 5, StartAmount = 0 },
                new PouringVesselConfig { Id = "C", Capacity = 3, StartAmount = 0 }
            };
            pouringState = new PouringPuzzleState();
            pouringState.ResetFrom(pouringDef);
        }

        [TearDown]
        public void TearDown()
        {
            if (pouringDef != null)
                Object.DestroyImmediate(pouringDef);
        }

        [Test]
        [Description("[TC-066] Normal: PouringPuzzleSession.Pump transfers 5L from A(8L) to B(0/5L) up to capacity")]
        public void TC066_Pouring_PumpTransfers5LFromAToB()
        {
            int transferred = pouringState.Pump(pouringDef, "A", "B");

            Assert.AreEqual(5, transferred);
            Assert.AreEqual(3, pouringState.GetAmount("A"));
            Assert.AreEqual(5, pouringState.GetAmount("B"));
        }

        [Test]
        [Description("[TC-067] Boundary: PouringPuzzleSession.Pump transfers 0 when target vessel is already full")]
        public void TC067_Pouring_PumpReturnsZeroWhenTargetFull()
        {
            pouringState.Pump(pouringDef, "A", "B"); // A=3, B=5 (full)
            int transferred = pouringState.Pump(pouringDef, "A", "B");

            Assert.AreEqual(0, transferred);
            Assert.AreEqual(3, pouringState.GetAmount("A"));
            Assert.AreEqual(5, pouringState.GetAmount("B"));
        }

        [Test]
        [Description("[TC-068] Abnormal: GoBoard.TryPlay rejects empty/invalid color or occupied intersection")]
        public void TC068_GoBoard_RejectsInvalidColorAndOccupiedIntersection()
        {
            var board = new GoBoard();
            int pos = GoBoard.Index(3, 3);

            Assert.IsFalse(board.TryPlay(pos, GoBoard.Empty), "Empty color must be rejected.");

            Assert.IsTrue(board.TryPlay(pos, GoBoard.Black));
            board.Commit(pos, GoBoard.Black);

            Assert.IsFalse(board.TryPlay(pos, GoBoard.White), "Occupied intersection must be rejected.");
        }

        [Test]
        [Description("[TC-069] Rejected input: GoBoard rejects suicide move and immediate Ko repetition (Zobrist hash)")]
        public void TC069_GoBoard_RejectsSuicideAndImmediateKo()
        {
            // 1. Suicide check in corner (0,0)
            var suicideBoard = new GoBoard();
            suicideBoard.Commit(GoBoard.Index(1, 0), GoBoard.White);
            suicideBoard.Commit(GoBoard.Index(0, 1), GoBoard.White);
            Assert.IsFalse(suicideBoard.TryPlay(GoBoard.Index(0, 0), GoBoard.Black), "Suicide move at (0,0) must be rejected.");

            // 2. Ko repetition check
            var koBoard = new GoBoard();
            koBoard.Commit(GoBoard.Index(2, 1), GoBoard.Black);
            koBoard.Commit(GoBoard.Index(1, 2), GoBoard.Black);
            koBoard.Commit(GoBoard.Index(2, 3), GoBoard.Black);

            koBoard.Commit(GoBoard.Index(3, 1), GoBoard.White);
            koBoard.Commit(GoBoard.Index(4, 2), GoBoard.White);
            koBoard.Commit(GoBoard.Index(3, 3), GoBoard.White);
            koBoard.Commit(GoBoard.Index(2, 2), GoBoard.White);

            // Black captures White stone at (2,2) by playing (3,2)
            Assert.IsTrue(koBoard.TryPlay(GoBoard.Index(3, 2), GoBoard.Black));
            koBoard.Commit(GoBoard.Index(3, 2), GoBoard.Black);

            // Immediate White recapture at (2,2) violates Ko rule
            Assert.IsFalse(koBoard.TryPlay(GoBoard.Index(2, 2), GoBoard.White), "Immediate Ko repetition must be rejected.");
        }
    }
}

