#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC12_TerminalNodeTests
    {
        private GameObject nodeObject;
        private TerminalNode node;

        [SetUp]
        public void SetUp()
        {
            nodeObject = new GameObject("TestTerminalNode");
            Image img = nodeObject.AddComponent<Image>();
            node = nodeObject.AddComponent<TerminalNode>();
            node.nodeImage = img;
        }

        [TearDown]
        public void TearDown()
        {
            if (nodeObject != null)
                Object.DestroyImmediate(nodeObject);
        }

        [Test]
        [Description("[FNC12_UTC01] Initializes terminal node origin coordinates (0, 0)")]
        public void FNC12_UTC01_Initialize_Normal_OriginCoordinates()
        {
            node.Initialize(0, 0);
            Assert.AreEqual(0, node.row);
            Assert.AreEqual(0, node.col);
            Assert.IsFalse(node.isVisited);
        }

        [Test]
        [Description("[FNC12_UTC02] Initializes node with positive grid coordinates (3, 4)")]
        public void FNC12_UTC02_Initialize_Normal_PositiveCoordinates()
        {
            node.Initialize(3, 4);
            Assert.AreEqual(3, node.row);
            Assert.AreEqual(4, node.col);
        }

        [Test]
        [Description("[FNC12_UTC03] Resets visited state when re-initialized")]
        public void FNC12_UTC03_Initialize_Normal_ResetsVisitedState()
        {
            node.Initialize(1, 1);
            node.MarkVisited();
            Assert.IsTrue(node.isVisited);

            node.Initialize(1, 1);
            Assert.IsFalse(node.isVisited, "Re-initialization must reset isVisited to false.");
        }

        [Test]
        [Description("[FNC12_UTC04] Handles negative coordinates without throwing")]
        public void FNC12_UTC04_Initialize_Abnormal_NegativeCoordinates()
        {
            Assert.DoesNotThrow(() =>
            {
                node.Initialize(-1, -1);
            });
            Assert.AreEqual(-1, node.row);
            Assert.AreEqual(-1, node.col);
        }

        [Test]
        [Description("[FNC12_UTC05] Initializes boundary maximum grid index (9, 9)")]
        public void FNC12_UTC05_Initialize_Boundary_MaxCoordinates()
        {
            node.Initialize(9, 9);
            Assert.AreEqual(9, node.row);
            Assert.AreEqual(9, node.col);
        }
    }
}
#endif

