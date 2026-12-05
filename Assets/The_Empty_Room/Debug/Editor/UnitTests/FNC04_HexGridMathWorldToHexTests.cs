#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC04_HexGridMathWorldToHexTests
    {
        [SetUp]
        public void SetUp()
        {
            HexGridMath.hexSize = 2f;
        }

        [Test]
        [Description("[FNC04_UTC01] Converts world origin (0,0,0) to axial coordinates (0,0)")]
        public void FNC04_UTC01_WorldToHex_Normal_Origin()
        {
            Vector2Int hex = HexGridMath.WorldToHex(Vector3.zero);
            Assert.AreEqual(Vector2Int.zero, hex);
        }

        [Test]
        [Description("[FNC04_UTC02] Converts positive Z offset to axial row coordinate")]
        public void FNC04_UTC02_WorldToHex_Normal_PositiveZ()
        {
            Vector3 pos = new Vector3(0f, 0f, 3f);
            Vector2Int hex = HexGridMath.WorldToHex(pos);
            Assert.AreEqual(1, hex.y, "Positive Z displacement should advance axial R coordinate.");
        }

        [Test]
        [Description("[FNC04_UTC03] Converts positive X offset to axial column coordinate")]
        public void FNC04_UTC03_WorldToHex_Normal_PositiveX()
        {
            Vector3 pos = new Vector3(3.464f, 0f, 0f); // approx 2 * sqrt(3)
            Vector2Int hex = HexGridMath.WorldToHex(pos);
            Assert.AreEqual(1, hex.x, "Positive X displacement should advance axial Q coordinate.");
        }

        [Test]
        [Description("[FNC04_UTC04] Handles extreme negative world coordinates gracefully")]
        public void FNC04_UTC04_WorldToHex_Abnormal_ExtremeNegative()
        {
            Vector3 pos = new Vector3(-500f, 0f, -500f);
            Vector2Int hex = HexGridMath.WorldToHex(pos);
            Assert.IsNotNull(hex);
            Assert.Less(hex.x, 0);
            Assert.Less(hex.y, 0);
        }

        [Test]
        [Description("[FNC04_UTC05] Validates coordinates very close to cell origin")]
        public void FNC04_UTC05_WorldToHex_Boundary_EpsilonOffset()
        {
            Vector3 pos = new Vector3(0.001f, 0f, 0.001f);
            Vector2Int hex = HexGridMath.WorldToHex(pos);
            Assert.AreEqual(Vector2Int.zero, hex);
        }
    }
}
#endif

