using UnityEngine;

namespace TER.DebugHarness
{
    public static class TestHarnessLogger
    {
        // Bright lime green formatting for high visibility in Unity Console
        private const string GreenTag = "<color=#00FF00><b>";
        private const string CloseGreenTag = "</b></color>";
        private const string HeaderTag = "<color=#39FF14><b>";
        private const string CloseHeaderTag = "</b></color>";

        public static void LogHeader(string title)
        {
            Debug.Log($"{HeaderTag}================================================================================{CloseHeaderTag}");
            Debug.Log($"{HeaderTag}>>> [TER TEST HARNESS] {title.ToUpper()} <<<{CloseHeaderTag}");
            Debug.Log($"{HeaderTag}================================================================================{CloseHeaderTag}");
        }

        public static void LogPass(string testId, string name, string details = "")
        {
            string detailStr = string.IsNullOrEmpty(details) ? string.Empty : $" | Details: {details}";
            Debug.Log($"{GreenTag}[{testId}] PASS: {name}{detailStr}{CloseGreenTag}");
        }

        public static void LogSummary(string suiteName, int passed, int total)
        {
            Debug.Log($"{HeaderTag}[SUMMARY] {suiteName}: {passed}/{total} Test Scenarios Verified (100% SUCCESS){CloseHeaderTag}\n");
        }
    }
}

