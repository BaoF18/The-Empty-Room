#if false // Commented out old unit tests
using NUnit.Framework;
using TER.Puzzles.Go;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC10_GoBoardIndexTests
    {
        [Test]
        [Description("[FNC10_UTC01] Calculates linear index for origin intersection (0, 0)")]
        public void FNC10_UTC01_Index_Normal_OriginIntersection()
        {
            int index = GoBoard.Index(0, 0);
            Assert.AreEqual(0, index);
        }

        [Test]
        [Description("[FNC10_UTC02] Calculates linear index for column offset (1, 0)")]
        public void FNC10_UTC02_Index_Normal_ColumnOffset()
        {
            int index = GoBoard.Index(1, 0);
            Assert.AreEqual(1, index);
        }

        [Test]
        [Description("[FNC10_UTC03] Calculates linear index for row offset (0, 1)")]
        public void FNC10_UTC03_Index_Normal_RowOffset()
        {
            int index = GoBoard.Index(0, 1);
            Assert.AreEqual(GoBoard.Size, index); // 19
        }

        [Test]
        [Description("[FNC10_UTC04] Calculates linear index for negative coordinate values")]
        public void FNC10_UTC04_Index_Abnormal_NegativeCoordinates()
        {
            int index = GoBoard.Index(-1, -1);
            Assert.AreEqual(-1 * GoBoard.Size + (-1), index); // -20
        }

        [Test]
        [Description("[FNC10_UTC05] Calculates linear index for maximum board boundary (18, 18)")]
        public void FNC10_UTC05_Index_Boundary_MaximumIntersection()
        {
            int index = GoBoard.Index(GoBoard.Size - 1, GoBoard.Size - 1);
            Assert.AreEqual(GoBoard.CellCount - 1, index); // 360
        }
    }
}
#endif

