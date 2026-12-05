#if false // Commented out old unit tests
using System;
using NUnit.Framework;
using TER.Data;
using TER.Utilities;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC01_GridUtilityTests
    {
        private GridData grid;

        [SetUp]
        public void SetUp()
        {
            grid = new GridData(10, 10);
        }

        [Test]
        [Description("[FNC01_UTC01] Validates coordinate strictly inside grid bounds")]
        public void FNC01_UTC01_IsInsideGrid_Normal_InsideBounds()
        {
            bool result = GridUtility.IsInsideGrid(grid, 5, 5);
            Assert.IsTrue(result, "Coordinate (5,5) should be inside 10x10 grid.");
        }

        [Test]
        [Description("[FNC01_UTC02] Validates origin corner coordinate (0,0)")]
        public void FNC01_UTC02_IsInsideGrid_Normal_OriginCell()
        {
            bool result = GridUtility.IsInsideGrid(grid, 0, 0);
            Assert.IsTrue(result, "Origin (0,0) should be inside 10x10 grid.");
        }

        [Test]
        [Description("[FNC01_UTC03] Validates maximum valid inner coordinate (9,9)")]
        public void FNC01_UTC03_IsInsideGrid_Normal_MaxBoundCell()
        {
            bool result = GridUtility.IsInsideGrid(grid, 9, 9);
            Assert.IsTrue(result, "Coordinate (9,9) should be inside 10x10 grid.");
        }

        [Test]
        [Description("[FNC01_UTC04] Validates abnormal negative coordinates")]
        public void FNC01_UTC04_IsInsideGrid_Abnormal_NegativeCoordinates()
        {
            bool result = GridUtility.IsInsideGrid(grid, -1, -5);
            Assert.IsFalse(result, "Negative coordinates must return false.");
        }

        [Test]
        [Description("[FNC01_UTC05] Validates boundary coordinate equal to grid dimension (10,10)")]
        public void FNC01_UTC05_IsInsideGrid_Boundary_ExactDimensionBorder()
        {
            bool result = GridUtility.IsInsideGrid(grid, 10, 10);
            Assert.IsFalse(result, "Coordinate equal to width/height must return false.");
        }
    }
}
#endif

