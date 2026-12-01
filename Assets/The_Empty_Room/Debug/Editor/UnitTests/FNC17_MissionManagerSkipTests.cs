using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC17_MissionManagerSkipTests
    {
        private readonly List<Object> createdObjects = new();
        private GameObject managerObject;
        private MissionManager manager;
        private MissionCatalog catalog;
        private MissionEventChannel eventChannel;

        [SetUp]
        public void SetUp()
        {
            managerObject = new GameObject("TestMissionManager");
            manager = managerObject.AddComponent<MissionManager>();
            catalog = CreateSO<MissionCatalog>();
            eventChannel = CreateSO<MissionEventChannel>();

            var serialized = new SerializedObject(manager);
            serialized.FindProperty("catalog").objectReferenceValue = catalog;
            serialized.FindProperty("eventChannel").objectReferenceValue = eventChannel;
            serialized.FindProperty("logStateChanges").boolValue = false;
            serialized.FindProperty("skipEarlierMissionsOnComplete").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            if (managerObject != null)
                Object.DestroyImmediate(managerObject);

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
            int sortOrder,
            MissionActivation activation,
            params string[] requiredSignals)
        {
            var def = CreateSO<MissionDefinition>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("title").stringValue = id;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("sortOrder").intValue = sortOrder;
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

            InvokePrivate("OnDisable");
            InvokePrivate("OnEnable");
            InvokePrivate("Awake");
            InvokePrivate("Start");
        }

        private void InvokePrivate(string methodName)
        {
            var method = typeof(MissionManager).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing method {methodName}");
            method.Invoke(manager, null);
        }

        [Test]
        [Description("[FNC17_UTC01] Completing Mission 5 skips earlier Main missions (2..4) without completion popups and focuses Mission 6")]
        public void FNC17_UTC01_CompleteMission5_SkipsEarlierMainMissionsAndUnlocksMission6()
        {
            var m2 = CreateMission("mission_2", MissionCategory.Main, 2, MissionActivation.OnStart);
            var m3 = CreateMission("mission_3", MissionCategory.Main, 3, MissionActivation.AutoActive, "sig.m3");
            var m4 = CreateMission("mission_4", MissionCategory.Main, 4, MissionActivation.AutoActive, "sig.m4");
            var m5 = CreateMission("mission_5", MissionCategory.Main, 5, MissionActivation.AutoActive, "sig.m5");
            var m6 = CreateMission("mission_6", MissionCategory.Main, 6, MissionActivation.AutoActive, "mission.completed.mission_5");

            InitCatalogAndStart(m2, m3, m4, m5, m6);

            var skippedIds = new List<string>();
            var completedEvents = new List<string>();
            manager.OnMissionStateChanged += (p, reason) =>
            {
                if (reason == MissionStateChangeReason.Skipped)
                    skippedIds.Add(p.MissionId);
            };
            manager.OnMissionCompleted += p => completedEvents.Add(p.MissionId);

            manager.ReceiveSignal("sig.m5");
            Assert.AreEqual(MissionState.Active, manager.GetProgress("mission_5").State);

            manager.CompleteMission("mission_5");

            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_2").State);
            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_3").State);
            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_4").State);
            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_5").State);
            Assert.AreEqual(MissionState.Active, manager.GetProgress("mission_6").State);

            CollectionAssert.AreEquivalent(new[] { "mission_2", "mission_3", "mission_4" }, skippedIds);
            CollectionAssert.AreEqual(new[] { "mission_5" }, completedEvents);
            Assert.AreEqual("mission_6", manager.GetDefaultFocusMission().MissionId);
        }

        [Test]
        [Description("[FNC17_UTC02] Completing a Main mission does not skip Side missions with lower SortOrder")]
        public void FNC17_UTC02_CompleteMission5_DoesNotSkipSideMissions()
        {
            var side1 = CreateMission("side_1", MissionCategory.Side, 1, MissionActivation.OnStart);
            var main5 = CreateMission("mission_5", MissionCategory.Main, 5, MissionActivation.OnStart);

            InitCatalogAndStart(side1, main5);
            manager.CompleteMission("mission_5");

            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_5").State);
            Assert.AreEqual(MissionState.Active, manager.GetProgress("side_1").State);
        }

        [Test]
        [Description("[FNC17_UTC03] SkipMission marks target skipped and emits completion signal for next mission")]
        public void FNC17_UTC03_SkipMission_MarksSkippedAndUnlocksNext()
        {
            var m1 = CreateMission("mission_1", MissionCategory.Main, 1, MissionActivation.OnStart);
            var m2 = CreateMission("mission_2", MissionCategory.Main, 2, MissionActivation.AutoActive, "mission.completed.mission_1");

            InitCatalogAndStart(m1, m2);

            bool completedEventFired = false;
            manager.OnMissionCompleted += _ => completedEventFired = true;

            manager.SkipMission("mission_1");

            Assert.IsFalse(completedEventFired);
            Assert.AreEqual(MissionState.Completed, manager.GetProgress("mission_1").State);
            Assert.AreEqual(MissionState.Active, manager.GetProgress("mission_2").State);
        }
    }
}
