#if false // Commented out old unit tests
using System.Collections.Generic;
using NUnit.Framework;
using TER.TDKHOA.PangeaTrade;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TER.Tests.Unit
{
    [TestFixture]
    public class FNC16_PangeaQuizFallbackTests
    {
        private const string QuizFolder = "Assets/The_Empty_Room/TMP/TDKHOA/PangeaTradeElevator/Data/QuizQuestions";

        private GameObject providerObject;
        private PangeaQuizFallbackProvider provider;

        [SetUp]
        public void SetUp()
        {
            providerObject = new GameObject("TestPangeaQuizFallbackProvider");
            provider = providerObject.AddComponent<PangeaQuizFallbackProvider>();
        }

        [TearDown]
        public void TearDown()
        {
            if (providerObject != null)
                Object.DestroyImmediate(providerObject);
        }

        private static List<PangeaQuizQuestionSO> LoadCreatedQuizAssets()
        {
            var assets = new List<PangeaQuizQuestionSO>();
            string[] paths =
            {
                $"{QuizFolder}/QuizQuestion_01.asset",
                $"{QuizFolder}/QuizQuestion_02.asset",
                $"{QuizFolder}/QuizQuestion_03.asset"
            };

            foreach (string path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<PangeaQuizQuestionSO>(path);
                Assert.IsNotNull(asset, $"Missing quiz asset at {path}");
                assets.Add(asset);
            }

            return assets;
        }

        private void AssignOfflineQuestions(List<PangeaQuizQuestionSO> questions)
        {
            var serialized = new SerializedObject(provider);
            var listProp = serialized.FindProperty("offlineQuestions");
            listProp.ClearArray();
            for (int i = 0; i < questions.Count; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = questions[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        [Description("[FNC16_UTC01] All 3 QuizQuestion assets load cleanly and pass IsValid()")]
        public void FNC16_UTC01_CreatedAssets_AreValidWithFourOptions()
        {
            List<PangeaQuizQuestionSO> assets = LoadCreatedQuizAssets();
            for (int i = 0; i < assets.Count; i++)
            {
                Assert.IsTrue(assets[i].IsValid(), $"Asset {assets[i].name} should be valid.");
                TradeQuizItem item = assets[i].ToTradeQuizItem();
                Assert.IsNotNull(item.options);
                Assert.AreEqual(PangeaQuizQuestionSO.OptionCount, item.options.Length);
            }
        }

        [Test]
        [Description("[FNC16_UTC02] Single and multi-answer TradeQuizItem.IsCorrectOption evaluates accurately")]
        public void FNC16_UTC02_IsCorrectOption_SupportsSingleAndMultiAnswer()
        {
            List<PangeaQuizQuestionSO> assets = LoadCreatedQuizAssets();

            TradeQuizItem q1 = assets[0].ToTradeQuizItem();
            Assert.IsTrue(q1.IsCorrectOption(0));
            Assert.IsFalse(q1.IsCorrectOption(1));
            Assert.IsFalse(q1.IsCorrectOption(2));
            Assert.IsFalse(q1.IsCorrectOption(3));

            TradeQuizItem q2 = assets[1].ToTradeQuizItem();
            Assert.IsTrue(q2.IsCorrectOption(0));
            Assert.IsTrue(q2.IsCorrectOption(1));
            Assert.IsFalse(q2.IsCorrectOption(2));
            Assert.IsFalse(q2.IsCorrectOption(3));

            TradeQuizItem q3 = assets[2].ToTradeQuizItem();
            Assert.IsFalse(q3.IsCorrectOption(0));
            Assert.IsTrue(q3.IsCorrectOption(1));
            Assert.IsFalse(q3.IsCorrectOption(2));
            Assert.IsFalse(q3.IsCorrectOption(3));
        }

        [Test]
        [Description("[FNC16_UTC03] Fallback provider picks 3 distinct questions without duplicates")]
        public void FNC16_UTC03_FallbackProvider_PicksThreeDistinctQuestions()
        {
            List<PangeaQuizQuestionSO> assets = LoadCreatedQuizAssets();
            AssignOfflineQuestions(assets);

            LogAssert.Expect(LogType.Warning, "[PangeaQuizFallback] Using offline quiz bank. Reason: NoInternet");
            List<TradeQuizItem> picked = provider.GetFallbackQuestions(QuizFetchFailureReason.NoInternet, 3);

            Assert.AreEqual(3, picked.Count);
            var uniqueTexts = new HashSet<string>();
            for (int i = 0; i < picked.Count; i++)
            {
                Assert.IsTrue(uniqueTexts.Add(picked[i].question), $"Duplicate question picked: {picked[i].question}");
            }
        }
    }
}
#endif

