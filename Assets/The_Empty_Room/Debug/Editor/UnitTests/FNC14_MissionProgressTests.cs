#if false // Commented out old unit tests
using NUnit.Framework;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC14_MissionProgressTests
    {
        [Test]
        [Description("[FNC14_UTC01] Initial mission state is Locked and not terminal")]
        public void FNC14_UTC01_get_IsTerminal_Normal_LockedStateNotTerminal()
        {
            MissionProgress progress = new MissionProgress("mission_01");
            Assert.AreEqual(MissionState.Locked, progress.State);
            Assert.IsFalse(progress.IsTerminal);
        }

        [Test]
        [Description("[FNC14_UTC02] Active mission state is not terminal")]
        public void FNC14_UTC02_get_IsTerminal_Normal_ActiveNotTerminal()
        {
            MissionProgress progress = new MissionProgress("mission_01");
            progress.State = MissionState.Active;
            Assert.IsFalse(progress.IsTerminal);
        }

        [Test]
        [Description("[FNC14_UTC03] Completed mission state is terminal")]
        public void FNC14_UTC03_get_IsTerminal_Normal_CompletedIsTerminal()
        {
            MissionProgress progress = new MissionProgress("mission_01");
            progress.State = MissionState.Completed;
            Assert.IsTrue(progress.IsTerminal);
        }

        [Test]
        [Description("[FNC14_UTC04] Default state without explicit assignment is not terminal")]
        public void FNC14_UTC04_get_IsTerminal_Abnormal_DefaultUnassignedNotTerminal()
        {
            MissionProgress progress = new MissionProgress(string.Empty);
            Assert.IsFalse(progress.IsTerminal);
        }

        [Test]
        [Description("[FNC14_UTC05] Failed mission state is terminal")]
        public void FNC14_UTC05_get_IsTerminal_Boundary_FailedIsTerminal()
        {
            MissionProgress progress = new MissionProgress("mission_01");
            progress.State = MissionState.Failed;
            Assert.IsTrue(progress.IsTerminal);
        }
    }
}
#endif

