using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    public enum QuizFetchFailureReason
    {
        None = 0,
        NoInternet,
        AuthOrTokenError,
        QuotaExceeded,
        Timeout,
        ServerError,
        InvalidResponse,
        ManagerUnavailable
    }

    /// <summary>
    /// Provides offline fallback quiz questions from a configured list of PangeaQuizQuestionSO assets
    /// whenever Gemini AI requests fail (no internet, expired token, quota limit, timeout, or server error).
    /// </summary>
    public class PangeaQuizFallbackProvider : MonoBehaviour
    {
        [Header("Offline Question Pool (ScriptableObjects)")]
        [SerializeField] private List<PangeaQuizQuestionSO> offlineQuestions = new List<PangeaQuizQuestionSO>();

        private readonly HashSet<PangeaQuizQuestionSO> recentlyPicked = new HashSet<PangeaQuizQuestionSO>();

        public List<TradeQuizItem> GetFallbackQuestions(QuizFetchFailureReason reason, int count = 3)
        {
            Debug.LogWarning($"[PangeaQuizFallback] Using offline quiz bank. Reason: {reason}");

            List<TradeQuizItem> result = new List<TradeQuizItem>(count);
            List<PangeaQuizQuestionSO> validPool = CollectValidUniqueQuestions();

            if (validPool.Count > 0)
            {
                PickDistinctFromPool(validPool, count, result);
            }

            if (result.Count < count)
            {
                List<TradeQuizItem> bankItems = PangeaOfflineQuizBank.GetRandomQuestions(
                    count,
                    item => SingleplayerQuizSession.IsQuestionUsed(item.questionId, item.question));
                for (int i = 0; i < bankItems.Count && result.Count < count; i++)
                {
                    if (!ContainsQuestionText(result, bankItems[i].question))
                    {
                        result.Add(bankItems[i]);
                    }
                }
            }

            SingleplayerQuizSession.MarkQuestionsUsed(result);
            return result;
        }

        private List<PangeaQuizQuestionSO> CollectValidUniqueQuestions()
        {
            var unique = new HashSet<PangeaQuizQuestionSO>();
            var validPool = new List<PangeaQuizQuestionSO>();

            if (offlineQuestions == null)
                return validPool;

            for (int i = 0; i < offlineQuestions.Count; i++)
            {
                PangeaQuizQuestionSO item = offlineQuestions[i];
                if (item != null && item.IsValid() && unique.Add(item))
                {
                    validPool.Add(item);
                }
            }

            return validPool;
        }

        private void PickDistinctFromPool(
            List<PangeaQuizQuestionSO> validPool,
            int count,
            List<TradeQuizItem> destination)
        {
            // Prefer questions not yet seen in the current Singleplayer run or recent fallback rounds.
            List<PangeaQuizQuestionSO> unpicked = new List<PangeaQuizQuestionSO>(validPool.Count);
            for (int i = 0; i < validPool.Count; i++)
            {
                if (!recentlyPicked.Contains(validPool[i]) &&
                    !SingleplayerQuizSession.IsQuestionUsed(null, validPool[i].Question))
                {
                    unpicked.Add(validPool[i]);
                }
            }

            if (unpicked.Count < count && validPool.Count >= count)
            {
                recentlyPicked.Clear();
                unpicked.Clear();
                for (int i = 0; i < validPool.Count; i++)
                {
                    if (!SingleplayerQuizSession.IsQuestionUsed(null, validPool[i].Question))
                    {
                        unpicked.Add(validPool[i]);
                    }
                }

                if (unpicked.Count == 0)
                {
                    unpicked.AddRange(validPool);
                }
            }

            // Sample without replacement so no question is picked twice in the same quiz.
            List<PangeaQuizQuestionSO> candidates = unpicked.Count > 0 ? unpicked : new List<PangeaQuizQuestionSO>(validPool);
            while (destination.Count < count && candidates.Count > 0)
            {
                int randomIndex = Random.Range(0, candidates.Count);
                PangeaQuizQuestionSO picked = candidates[randomIndex];
                candidates.RemoveAt(randomIndex);

                recentlyPicked.Add(picked);
                destination.Add(picked.ToTradeQuizItem());
            }

            // If unpicked had fewer than 'count' items, fill remaining from other valid items not yet selected.
            if (destination.Count < count && validPool.Count > destination.Count)
            {
                List<PangeaQuizQuestionSO> remainingPool = new List<PangeaQuizQuestionSO>();
                for (int i = 0; i < validPool.Count; i++)
                {
                    if (!ContainsQuestionText(destination, validPool[i].Question))
                        remainingPool.Add(validPool[i]);
                }

                while (destination.Count < count && remainingPool.Count > 0)
                {
                    int randomIndex = Random.Range(0, remainingPool.Count);
                    PangeaQuizQuestionSO picked = remainingPool[randomIndex];
                    remainingPool.RemoveAt(randomIndex);

                    recentlyPicked.Add(picked);
                    destination.Add(picked.ToTradeQuizItem());
                }
            }
        }

        private static bool ContainsQuestionText(List<TradeQuizItem> items, string questionText)
        {
            if (string.IsNullOrWhiteSpace(questionText))
                return false;

            string normalized = questionText.Trim();
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].question?.Trim(), normalized, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
