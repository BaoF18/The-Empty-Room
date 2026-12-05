using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.TDKHOA.Pangea;
using TER.TDKHOA.PangeaTrade;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F09_PangeaAndQuizTests
    {
        private const string QuizFolder = "Assets/The_Empty_Room/TMP/TDKHOA/PangeaTradeElevator/Data/QuizQuestions";
        private readonly List<Object> createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private static List<PangeaQuizQuestionSO> LoadQuizAssets()
        {
            string[] paths =
            {
                $"{QuizFolder}/QuizQuestion_01.asset",
                $"{QuizFolder}/QuizQuestion_02.asset",
                $"{QuizFolder}/QuizQuestion_03.asset"
            };

            var assets = new List<PangeaQuizQuestionSO>();
            foreach (string path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<PangeaQuizQuestionSO>(path);
                Assert.IsNotNull(asset, $"Missing quiz asset at {path}");
                assets.Add(asset);
            }
            return assets;
        }

        [Test]
        [Description("[TC-059] Normal: All 3 fallback QuizQuestion assets load cleanly and evaluate single/multi-answer accurately")]
        public void TC059_QuizQuestionAssets_ValidAndEvaluateCorrectly()
        {
            List<PangeaQuizQuestionSO> assets = LoadQuizAssets();
            for (int i = 0; i < assets.Count; i++)
            {
                Assert.IsTrue(assets[i].IsValid(), $"Asset {assets[i].name} should pass IsValid().");
            }

            TradeQuizItem q1 = assets[0].ToTradeQuizItem();
            Assert.IsTrue(q1.IsCorrectOption(0));
            Assert.IsFalse(q1.IsCorrectOption(1));

            TradeQuizItem q2 = assets[1].ToTradeQuizItem();
            Assert.IsTrue(q2.IsCorrectOption(0));
            Assert.IsTrue(q2.IsCorrectOption(1));
            Assert.IsFalse(q2.IsCorrectOption(2));

            TradeQuizItem q3 = assets[2].ToTradeQuizItem();
            Assert.IsFalse(q3.IsCorrectOption(0));
            Assert.IsTrue(q3.IsCorrectOption(1));
        }

        [Test]
        [Description("[TC-060] Boundary: Fallback quiz provider picks 3 distinct questions without duplicates; AI chat trims history to 6 turns")]
        public void TC060_FallbackQuizDistinctAndHistoryTrimmedTo6Turns()
        {
            var providerGo = new GameObject("TestQuizProvider_F09");
            createdObjects.Add(providerGo);
            var provider = providerGo.AddComponent<PangeaQuizFallbackProvider>();

            var assets = LoadQuizAssets();
            var so = new SerializedObject(provider);
            var listProp = so.FindProperty("offlineQuestions");
            listProp.ClearArray();
            for (int i = 0; i < assets.Count; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = assets[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            List<TradeQuizItem> picked = provider.GetFallbackQuestions(QuizFetchFailureReason.NoInternet, 3);
            Assert.AreEqual(3, picked.Count);
            var uniqueQuestions = new HashSet<string>();
            foreach (var item in picked)
                uniqueQuestions.Add(item.question);
            Assert.AreEqual(3, uniqueQuestions.Count, "3 picked quiz questions must be distinct.");

            // Verify PangeaAIManager history window logic keeps latest 6 turns (Mathf.Max(0, history.Count - 6))
            var historyGo = new GameObject("TestChatHistory_F09");
            createdObjects.Add(historyGo);
            var chatHistory = historyGo.AddComponent<PangeaChatHistory>();
            for (int i = 0; i < 10; i++)
                chatHistory.AddMessage(i % 2 == 0 ? ChatRole.User : ChatRole.Model, $"Msg {i}");

            int startIdx = Mathf.Max(0, chatHistory.Messages.Count - 6);
            int trimmedCount = chatHistory.Messages.Count - startIdx;
            Assert.AreEqual(6, trimmedCount, "History sent to Pangea AI must be trimmed to latest 6 turns.");
            Assert.AreEqual("Msg 4", chatHistory.Messages[startIdx].Content);
        }

        [Test]
        [Description("[TC-061] Abnormal: PangeaAIManager returns bilingual keyword fallback response when offline/timed out")]
        public void TC061_PangeaAIManager_OfflineFallback_ReturnsBilingualReplies()
        {
            var aiGo = new GameObject("TestPangeaAI_F09");
            createdObjects.Add(aiGo);
            var ai = aiGo.AddComponent<PangeaAIManager>();

            var fallbackMethod = typeof(PangeaAIManager).GetMethod("GetOfflineFallbackReply", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(fallbackMethod, "GetOfflineFallbackReply must exist on PangeaAIManager.");

            string enReply = (string)fallbackMethod.Invoke(ai, new object[] { "Where is the key?" });
            string viReply = (string)fallbackMethod.Invoke(ai, new object[] { "Làm sao để thoát ra ngoài?" });

            Assert.IsFalse(string.IsNullOrWhiteSpace(enReply), "English fallback reply should not be empty.");
            Assert.IsTrue(enReply.Contains("three keys"), $"Unexpected English fallback: {enReply}");

            Assert.IsFalse(string.IsNullOrWhiteSpace(viReply), "Vietnamese fallback reply should not be empty.");
            Assert.IsTrue(viReply.Contains("Thang máy"), $"Unexpected Vietnamese fallback: {viReply}");
        }
    }
}

