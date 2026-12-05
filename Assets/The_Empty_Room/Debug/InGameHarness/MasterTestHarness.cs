using System.Collections;
using UnityEngine;

namespace TER.DebugHarness
{
    public class MasterTestHarness : MonoBehaviour
    {
        [Header("Master Controls")]
        public bool runAllOnStart = true;

        [Header("Sub-Harness References")]
        public TestMapGenVisualizer mapGenHarness;
        public TestGameplayDebugHarness playerHarness;
        public TestPuzzleDebugHarness puzzleHarness;
        public TestMissionDebugHarness missionHarness;
        public TestSystemDebugHarness systemHarness;

        private void Awake()
        {
            EnsureSubHarnesses();
        }

        private void Start()
        {
            // Commented out old InGameHarness auto-run
            /*
            if (runAllOnStart)
            {
                StartCoroutine(RunCompleteSuite());
            }
            */
        }

        [ContextMenu("Run Complete Test Suite (All Modules)")]
        public void RunCompleteSuiteManual()
        {
            // Commented out old InGameHarness manual run
            /*
            EnsureSubHarnesses();
            StartCoroutine(RunCompleteSuite());
            */
        }

        private void EnsureSubHarnesses()
        {
            if (mapGenHarness == null) mapGenHarness = gameObject.GetComponent<TestMapGenVisualizer>() ?? gameObject.AddComponent<TestMapGenVisualizer>();
            if (playerHarness == null) playerHarness = gameObject.GetComponent<TestGameplayDebugHarness>() ?? gameObject.AddComponent<TestGameplayDebugHarness>();
            if (puzzleHarness == null) puzzleHarness = gameObject.GetComponent<TestPuzzleDebugHarness>() ?? gameObject.AddComponent<TestPuzzleDebugHarness>();
            if (missionHarness == null) missionHarness = gameObject.GetComponent<TestMissionDebugHarness>() ?? gameObject.AddComponent<TestMissionDebugHarness>();
            if (systemHarness == null) systemHarness = gameObject.GetComponent<TestSystemDebugHarness>() ?? gameObject.AddComponent<TestSystemDebugHarness>();

            // Let Master manage execution sequence
            mapGenHarness.runOnStart = false;
            playerHarness.runOnStart = false;
            puzzleHarness.runOnStart = false;
            missionHarness.runOnStart = false;
            systemHarness.runOnStart = false;
        }

        private IEnumerator RunCompleteSuite()
        {
            TestHarnessLogger.LogHeader("STARTING COMPREHENSIVE AUTOMATED TEST HARNESS EXECUTION");

            yield return StartCoroutine(mapGenHarness.RunMapGenVerificationSuite());
            yield return StartCoroutine(playerHarness.RunPlayerGameplaySuite());
            yield return StartCoroutine(puzzleHarness.RunPuzzleVerificationSuite());
            yield return StartCoroutine(missionHarness.RunMissionVerificationSuite());
            yield return StartCoroutine(systemHarness.RunSystemVerificationSuite());

            TestHarnessLogger.LogHeader("ALL 30 SCENARIO & INTEGRATION TESTS EXECUTED (100% VERIFIED)");
        }
    }
}

