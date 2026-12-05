#if false // Commented out old unit tests
using System;
using NUnit.Framework;
using TER.Data;
using TER.Utilities;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC03_DirectionUtilityDirectionTests
    {
        [Test]
        [Description("[FNC03_UTC01] Calculates East direction from adjacent cells")]
        public void FNC03_UTC01_GetDirection_Normal_East()
        {
            CellData from = new CellData(0, 0);
            CellData to = new CellData(1, 0);
            Direction dir = DirectionUtility.GetDirection(from, to);
            Assert.AreEqual(Direction.East, dir);
        }

        [Test]
        [Description("[FNC03_UTC02] Calculates North direction from adjacent cells")]
        public void FNC03_UTC02_GetDirection_Normal_North()
        {
            CellData from = new CellData(0, 0);
            CellData to = new CellData(0, 1);
            Direction dir = DirectionUtility.GetDirection(from, to);
            Assert.AreEqual(Direction.North, dir);
        }

        [Test]
        [Description("[FNC03_UTC03] Calculates West direction from adjacent cells")]
        public void FNC03_UTC03_GetDirection_Normal_West()
        {
            CellData from = new CellData(1, 0);
            CellData to = new CellData(0, 0);
            Direction dir = DirectionUtility.GetDirection(from, to);
            Assert.AreEqual(Direction.West, dir);
        }

        [Test]
        [Description("[FNC03_UTC04] Non-adjacent cells throw InvalidOperationException")]
        public void FNC03_UTC04_GetDirection_Abnormal_NonAdjacentCells()
        {
            CellData from = new CellData(0, 0);
            CellData to = new CellData(5, 5);
            Assert.Throws<InvalidOperationException>(() =>
            {
                DirectionUtility.GetDirection(from, to);
            });
        }

        [Test]
        [Description("[FNC03_UTC05] Calculates South direction from adjacent boundary cells")]
        public void FNC03_UTC05_GetDirection_Boundary_South()
        {
            CellData from = new CellData(0, 1);
            CellData to = new CellData(0, 0);
            Direction dir = DirectionUtility.GetDirection(from, to);
            Assert.AreEqual(Direction.South, dir);
        }
    }
}
#endif

