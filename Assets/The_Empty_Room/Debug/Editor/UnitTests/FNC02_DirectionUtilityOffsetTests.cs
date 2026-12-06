#if false // Commented out old unit tests
using System;
using NUnit.Framework;
using TER.Data;
using TER.Utilities;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC02_DirectionUtilityOffsetTests
    {
        [Test]
        [Description("[FNC02_UTC01] Validates North offset delta tuple (0, 1)")]
        public void FNC02_UTC01_GetOffset_Normal_North()
        {
            var offset = DirectionUtility.GetOffset(Direction.North);
            Assert.AreEqual((0, 1), offset, "North offset should be (0, 1).");
        }

        [Test]
        [Description("[FNC02_UTC02] Validates East offset delta tuple (1, 0)")]
        public void FNC02_UTC02_GetOffset_Normal_East()
        {
            var offset = DirectionUtility.GetOffset(Direction.East);
            Assert.AreEqual((1, 0), offset, "East offset should be (1, 0).");
        }

        [Test]
        [Description("[FNC02_UTC03] Validates South offset delta tuple (0, -1)")]
        public void FNC02_UTC03_GetOffset_Normal_South()
        {
            var offset = DirectionUtility.GetOffset(Direction.South);
            Assert.AreEqual((0, -1), offset, "South offset should be (0, -1).");
        }

        [Test]
        [Description("[FNC02_UTC04] Validates abnormal undefined direction throws ArgumentOutOfRangeException")]
        public void FNC02_UTC04_GetOffset_Abnormal_UndefinedDirection()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
            {
                DirectionUtility.GetOffset((Direction)999);
            });
        }

        [Test]
        [Description("[FNC02_UTC05] Validates West boundary direction delta tuple (-1, 0)")]
        public void FNC02_UTC05_GetOffset_Boundary_West()
        {
            var offset = DirectionUtility.GetOffset(Direction.West);
            Assert.AreEqual((-1, 0), offset, "West offset should be (-1, 0).");
        }
    }
}
#endif

