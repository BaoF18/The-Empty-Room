#if false // Commented out old unit tests
using NUnit.Framework;
using TER.Puzzles.Go;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC11_GoBoardTryPlayTests
    {
        private GoBoard board;

        [SetUp]
        public void SetUp()
        {
            board = new GoBoard();
        }

        [Test]
        [Description("[FNC11_UTC01] Validates playing a legal stone at star-point (3, 3)")]
        public void FNC11_UTC01_TryPlay_Normal_LegalStarPoint()
        {
            int move = GoBoard.Index(3, 3);
            bool legal = board.TryPlay(move, GoBoard.Black);
            Assert.IsTrue(legal, "Playing on an empty star point must be legal.");
        }

        [Test]
        [Description("[FNC11_UTC02] Validates pass move as legal")]
        public void FNC11_UTC02_TryPlay_Normal_PassMove()
        {
            bool legal = board.TryPlay(GoBoard.Pass, GoBoard.Black);
            Assert.IsTrue(legal, "Pass move must always be legal.");
        }

        [Test]
        [Description("[FNC11_UTC03] Validates playing stone at board center tengen (9, 9)")]
        public void FNC11_UTC03_TryPlay_Normal_CenterTengen()
        {
            int move = GoBoard.Index(9, 9);
            bool legal = board.TryPlay(move, GoBoard.Black);
            Assert.IsTrue(legal, "Playing at center tengen must be legal.");
        }

        [Test]
        [Description("[FNC11_UTC04] Prevents playing with empty or invalid color code")]
        public void FNC11_UTC04_TryPlay_Abnormal_InvalidColor()
        {
            int move = GoBoard.Index(3, 3);
            bool legal = board.TryPlay(move, GoBoard.Empty);
            Assert.IsFalse(legal, "Cannot play stone with empty color.");
        }

        [Test]
        [Description("[FNC11_UTC05] Prevents playing onto an already occupied board intersection")]
        public void FNC11_UTC05_TryPlay_Boundary_OccupiedIntersection()
        {
            int move = GoBoard.Index(3, 3);
            board.Commit(move, GoBoard.Black);

            bool legal = board.TryPlay(move, GoBoard.White);
            Assert.IsFalse(legal, "Cannot play onto an occupied intersection.");
        }
    }
}
#endif

