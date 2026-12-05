using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.TaskSystem;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F08_MissionAndTaskTests
    {
        private readonly List<Object> createdObjects = new();
        private GameObject managerGo;
        private MissionManager missionManager;
        private MissionCatalog catalog;
        private MissionEventChannel eventChannel;

        private int prevTaskOrder;
        private bool hasPrevTaskOrder;

        [SetUp]
        public void SetUp()
        {
            hasPrevTaskOrder = PlayerPrefs.HasKey(TaskManager.SAVE_KEY_TASK_ORDER);
            prevTaskOrder = PlayerPrefs.GetInt(TaskManager.SAVE_KEY_TASK_ORDER, 0);

            managerGo = new GameObject("TestMissionManager_F08");
            createdObjects.Add(managerGo);
            missionManager = managerGo.AddComponent<MissionManager>();
            catalog = CreateSO<MissionCatalog>();
            eventChannel = CreateSO<MissionEventChannel>();

            var so = new SerializedObject(missionManager);
            so.FindProperty("catalog").objectReferenceValue = catalog;
            so.FindProperty("eventChannel").objectReferenceValue = eventChannel;
            so.FindProperty("logStateChanges").boolValue = false;
            so.FindProperty("skipEarlierMissionsOnComplete").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            if (hasPrevTaskOrder)
                PlayerPrefs.SetInt(TaskManager.SAVE_KEY_TASK_ORDER, prevTaskOrder);
            else
                PlayerPrefs.DeleteKey(TaskManager.SAVE_KEY_TASK_ORDER);
            PlayerPrefs.Save();

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private T CreateSO<T>() where T : ScriptableObject
        {
            var instance = ScriptableObject.CreateInstance<T>();
            createdObjects.Add(instance);
            return instance;
        }

        private MissionDefinition CreateMission(
            string id,
            MissionCategory category,
            MissionActivation activation,
            params string[] requiredSignals)
        {
            var def = CreateSO<MissionDefinition>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("title").stringValue = id;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("activation").enumValueIndex = (int)activation;
            so.FindProperty("showInJournal").boolValue = true;

            var sigProp = so.FindProperty("requiredSignals");
            sigProp.ClearArray();
            if (requiredSignals != null)
            {
                for (int i = 0; i < requiredSignals.Length; i++)
                {
                    sigProp.InsertArrayElementAtIndex(i);
                    sigProp.GetArrayElementAtIndex(i).stringValue = requiredSignals[i];
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        private void InitCatalogAndStart(params MissionDefinition[] definitions)
        {
            var catSo = new SerializedObject(catalog);
            var listProp = catSo.FindProperty("missions");
            listProp.ClearArray();
            for (int i = 0; i < definitions.Length; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            }
            catSo.ApplyModifiedPropertiesWithoutUndo();

            InvokePrivate(missionManager, "OnDisable");
            InvokePrivate(missionManager, "OnEnable");
            InvokePrivate(missionManager, "Awake");
            InvokePrivate(missionManager, "Start");
        }

        private static void InvokePrivate(object target, string methodName)
        {
            var m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            m?.Invoke(target, null);
        }

        [Test]
        [Description("[TC-052] Normal: Completing Main Mission 5 skips earlier Main missions (2..4) and focuses Mission 6")]
        public void TC052_MissionManager_CompletingMain5_SkipsEarlierMainsAndFocusesMain6()
        {
            var m2 = CreateMission("m2", MissionCategory.Main, MissionActivation.OnStart);
            var m3 = CreateMission("m3", MissionCategory.Main, MissionActivation.AutoActive, "sig_3");
            var m4 = CreateMission("m4", MissionCategory.Main, MissionActivation.AutoActive, "sig_4");
            var m5 = CreateMission("m5", MissionCategory.Main, MissionActivation.AutoActive, "sig_5");
            var m6 = CreateMission("m6", MissionCategory.Main, MissionActivation.AutoActive, "mission.completed.m5");

            InitCatalogAndStart(m2, m3, m4, m5, m6);

            var skippedIds = new List<string>();
            int completedPopupCount = 0;
            missionManager.OnMissionStateChanged += (p, reason) =>
            {
                if (reason == MissionStateChangeReason.Skipped)
                    skippedIds.Add(p.MissionId);
            };
            missionManager.OnMissionCompleted += _ => completedPopupCount++;

            missionManager.ReceiveSignal("sig_5");
            Assert.AreEqual(MissionState.Active, missionManager.GetProgress("m5").State);

            missionManager.CompleteMission("m5");

            Assert.AreEqual(1, completedPopupCount, "Only Mission 5 should fire completion popup, not skipped missions.");
            Assert.AreEqual(MissionState.Completed, missionManager.GetProgress("m5").State);
            CollectionAssert.AreEquivalent(new[] { "m2", "m3", "m4" }, skippedIds);
            Assert.AreEqual("m6", missionManager.GetDefaultFocusMission().MissionId);
        }

        [Test]
        [Description("[TC-053] Boundary: Completing a Main mission does NOT skip Side missions with lower SortOrder")]
        public void TC053_MissionManager_CompletingMain_DoesNotSkipSideMissions()
        {
            var side = CreateMission("side_1", MissionCategory.Side, MissionActivation.OnStart);
            var main = CreateMission("main_2", MissionCategory.Main, MissionActivation.OnStart);

            InitCatalogAndStart(side, main);
            missionManager.CompleteMission("main_2");

            Assert.AreEqual(MissionState.Completed, missionManager.GetProgress("main_2").State);
            Assert.AreEqual(MissionState.Active, missionManager.GetProgress("side_1").State, "Side mission must remain Active and not be skipped.");
        }

        [Test]
        [Description("[TC-054] Abnormal: Default/unassigned MissionProgress state is non-terminal; Failed state is terminal")]
        public void TC054_MissionProgress_DefaultNonTerminal_FailedTerminal()
        {
            var progress = new MissionProgress("mission_test");
            Assert.AreEqual(MissionState.Locked, progress.State);
            Assert.IsFalse(progress.IsTerminal, "Default Locked state must be non-terminal.");

            progress.State = MissionState.Failed;
            Assert.IsTrue(progress.IsTerminal, "Failed state must be terminal.");
        }

        [Test]
        [Description("[TC-055] Rejected input: Emitting unknown or empty mission signal does not corrupt MissionManager state")]
        public void TC055_MissionManager_UnknownOrEmptySignal_DoesNotCorruptState()
        {
            var m1 = CreateMission("m1", MissionCategory.Main, MissionActivation.OnStart);
            InitCatalogAndStart(m1);

            Assert.DoesNotThrow(() =>
            {
                eventChannel.Raise(string.Empty);
                eventChannel.Raise(null);
                eventChannel.Raise("unknown_signal_xyz");
            });

            Assert.AreEqual(MissionState.Active, missionManager.GetProgress("m1").State);
        }

        [Test]
        [Description("[TC-056] Missing permission: Legacy TaskManager blocks out-of-order task completion when requiredPreviousOrder unmet")]
        public void TC056_LegacyTaskManager_BlocksOutOfOrderJump()
        {
            PlayerPrefs.DeleteKey(TaskManager.SAVE_KEY_TASK_ORDER);
            var taskGo = new GameObject("TestLegacyTaskManager");
            createdObjects.Add(taskGo);
            var taskMgr = taskGo.AddComponent<TaskManager>();

            var task1 = CreateSO<TaskData>();
            task1.taskOrder = 1;
            task1.requiredPreviousOrder = 0;
            task1.taskTitle = "Task 1";
            task1.subTasks = new List<SubTaskData> { new SubTaskData() };

            var task3 = CreateSO<TaskData>();
            task3.taskOrder = 3;
            task3.requiredPreviousOrder = 2;
            task3.taskTitle = "Task 3";
            task3.subTasks = new List<SubTaskData> { new SubTaskData() };

            Assert.IsTrue(taskMgr.AssignTask(task1));
            Assert.AreEqual(1, taskMgr.CurrentTaskOrder);

            bool assignedOutOfOrder = taskMgr.AssignTask(task3);
            Assert.IsFalse(assignedOutOfOrder, "Task 3 requiring previous order 2 must be rejected when CurrentTaskOrder is 1.");
            Assert.AreEqual(1, taskMgr.CurrentTaskOrder);
        }

        [Test]
        [Description("[TC-116] TR-05: MissionProgress Locked -> Active -> Completed via MissionEventChannel")]
        public void TC116_MissionProgress_LockedToActiveToCompleted()
        {
            var m1 = CreateMission("m_tr05", MissionCategory.Main, MissionActivation.AutoActive, "sig_unlock");
            InitCatalogAndStart(m1);
            Assert.AreEqual(MissionState.Locked, missionManager.GetProgress("m_tr05").State);

            eventChannel.Raise("sig_unlock");
            Assert.AreEqual(MissionState.Active, missionManager.GetProgress("m_tr05").State);

            missionManager.CompleteMission("m_tr05");
            Assert.AreEqual(MissionState.Completed, missionManager.GetProgress("m_tr05").State);
        }

        [Test]
        [Description("[TC-117] TR-06: MissionProgress Completed -> Active (invalid) is rejected and stays Completed")]
        public void TC117_MissionProgress_CompletedDoesNotRevertToActive()
        {
            var m1 = CreateMission("m_tr06", MissionCategory.Main, MissionActivation.OnStart);
            var so = new SerializedObject(m1);
            var sigProp = so.FindProperty("requiredSignals");
            sigProp.ClearArray();
            sigProp.InsertArrayElementAtIndex(0);
            sigProp.GetArrayElementAtIndex(0).stringValue = "sig_unlock";
            so.ApplyModifiedPropertiesWithoutUndo();

            InitCatalogAndStart(m1);
            missionManager.CompleteMission("m_tr06");
            Assert.AreEqual(MissionState.Completed, missionManager.GetProgress("m_tr06").State);

            // Re-emitting signal must not revert Completed back to Active
            eventChannel.Raise("sig_unlock");
            Assert.AreEqual(MissionState.Completed, missionManager.GetProgress("m_tr06").State);
        }
    }
}

