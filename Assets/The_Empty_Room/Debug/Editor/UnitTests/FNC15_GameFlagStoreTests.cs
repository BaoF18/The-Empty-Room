#if false // Commented out old unit tests
using NUnit.Framework;
using UnityEngine;
using TER.Flags;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC15_GameFlagStoreTests
    {
        private GameObject storeObject;
        private GameFlagStore store;

        [SetUp]
        public void SetUp()
        {
            storeObject = new GameObject("TestGameFlagStore");
            store = storeObject.AddComponent<GameFlagStore>();
        }

        [TearDown]
        public void TearDown()
        {
            if (storeObject != null)
                Object.DestroyImmediate(storeObject);
        }

        [Test]
        [Description("[FNC15_UTC01] Sets flag and validates existence in store")]
        public void FNC15_UTC01_Set_Normal_SetsFlagSuccessfully()
        {
            store.Set("flag_puzzle_solved");
            Assert.IsTrue(store.Has("flag_puzzle_solved"));
        }

        [Test]
        [Description("[FNC15_UTC02] Triggers FlagSet event when new flag is set")]
        public void FNC15_UTC02_Set_Normal_TriggersFlagSetEvent()
        {
            string receivedFlag = null;
            GameFlagStore.FlagSet += f => receivedFlag = f;

            store.Set("flag_door_unlocked");
            Assert.AreEqual("flag_door_unlocked", receivedFlag);
        }

        [Test]
        [Description("[FNC15_UTC03] Sets multiple distinct flags without collision")]
        public void FNC15_UTC03_Set_Normal_MultipleDistinctFlags()
        {
            store.Set("flag_a");
            store.Set("flag_b");
            Assert.IsTrue(store.Has("flag_a"));
            Assert.IsTrue(store.Has("flag_b"));
            Assert.AreEqual(2, store.Flags.Count);
        }

        [Test]
        [Description("[FNC15_UTC04] Setting null or empty flag does nothing")]
        public void FNC15_UTC04_Set_Abnormal_NullOrEmptyIgnored()
        {
            Assert.DoesNotThrow(() =>
            {
                store.Set(null);
                store.Set(string.Empty);
            });
            Assert.AreEqual(0, store.Flags.Count);
        }

        [Test]
        [Description("[FNC15_UTC05] Setting existing flag is idempotent and preserves count")]
        public void FNC15_UTC05_Set_Boundary_DuplicateSetIdempotent()
        {
            store.Set("flag_repeat");
            store.Set("flag_repeat");
            Assert.AreEqual(1, store.Flags.Count);
        }
    }
}
#endif

