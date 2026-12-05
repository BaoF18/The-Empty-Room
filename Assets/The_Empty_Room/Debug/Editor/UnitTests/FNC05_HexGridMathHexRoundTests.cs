#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC05_HexGridMathHexRoundTests
    {
        [Test]
        [Description("[FNC05_UTC01] Rounds zero coordinates (0f, 0f) to (0, 0)")]
        public void FNC05_UTC01_HexRound_Normal_ZeroCoordinates()
        {
            Vector2Int rounded = HexGridMath.HexRound(0f, 0f);
            Assert.AreEqual(Vector2Int.zero, rounded);
        }

        [Test]
        [Description("[FNC05_UTC02] Rounds positive floating points (1.2f, 2.1f) to integer hex (1, 2)")]
        public void FNC05_UTC02_HexRound_Normal_PositiveFractional()
        {
            Vector2Int rounded = HexGridMath.HexRound(1.2f, 2.1f);
            Assert.AreEqual(new Vector2Int(1, 2), rounded);
        }

        [Test]
        [Description("[FNC05_UTC03] Rounds negative floating points (-1.9f, 0.1f) correctly")]
        public void FNC05_UTC03_HexRound_Normal_NegativeFractional()
        {
            Vector2Int rounded = HexGridMath.HexRound(-1.9f, 0.1f);
            Assert.AreEqual(new Vector2Int(-2, 0), rounded);
        }

        [Test]
        [Description("[FNC05_UTC04] Handles large coordinate magnitudes without overflow")]
        public void FNC05_UTC04_HexRound_Abnormal_LargeCoordinates()
        {
            Vector2Int rounded = HexGridMath.HexRound(1000.2f, -500.4f);
            Assert.AreEqual(new Vector2Int(1000, -500), rounded);
        }

        [Test]
        [Description("[FNC05_UTC05] Validates boundary rounding threshold at 0.49")]
        public void FNC05_UTC05_HexRound_Boundary_ThresholdUnderHalf()
        {
            Vector2Int rounded = HexGridMath.HexRound(0.49f, 0.49f);
            Assert.AreEqual(Vector2Int.zero, rounded);
        }
    }
}
#endif

