using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    [Serializable]
    public class TradeQuizItem
    {
        public string questionId;
        public string question;
        public string[] options;
        public int correctIndex;
        public bool[] correctMask;

        public TradeQuizItem(
            string question,
            string[] options,
            int correctIndex,
            bool[] correctMask = null,
            string questionId = null)
        {
            this.questionId = questionId ?? string.Empty;
            this.question = question;
            this.options = options;
            this.correctIndex = correctIndex;
            this.correctMask = correctMask;
        }

        public bool IsCorrectOption(int selectedIndex)
        {
            if (selectedIndex < 0)
                return false;

            if (correctMask != null && selectedIndex < correctMask.Length)
                return correctMask[selectedIndex];

            return selectedIndex == correctIndex;
        }
    }

    [Serializable]
    public class TradeQuizPackage
    {
        public List<TradeQuizItem> questions = new List<TradeQuizItem>();
    }

    /// <summary>
    /// Tracks the active Singleplayer run's playSessionId and already-seen quiz questions
    /// so neither backend DB draws nor offline fallback questions repeat within the same run.
    /// Persisted in LocalSaveData across Save/Load and cleared on New Game.
    /// </summary>
    public static class SingleplayerQuizSession
    {
        private static string _playSessionId;
        private static readonly HashSet<string> _usedQuestionIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> _usedNormalizedTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            _playSessionId = null;
            _usedQuestionIds.Clear();
            _usedNormalizedTexts.Clear();
        }

        public static string PlaySessionId
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_playSessionId))
                {
                    _playSessionId = Guid.NewGuid().ToString("N");
                }

                return _playSessionId;
            }
        }

        public static List<string> GetUsedQuestionIdsSnapshot()
        {
            return new List<string>(_usedQuestionIds);
        }

        public static bool IsQuestionUsed(string questionId, string questionText)
        {
            if (!string.IsNullOrWhiteSpace(questionId) && _usedQuestionIds.Contains(questionId.Trim()))
            {
                return true;
            }

            string normalized = NormalizeQuestionText(questionText);
            return !string.IsNullOrEmpty(normalized) && _usedNormalizedTexts.Contains(normalized);
        }

        public static void MarkQuestionsUsed(IReadOnlyList<TradeQuizItem> items)
        {
            if (items == null)
            {
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                TradeQuizItem item = items[i];
                if (item == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(item.questionId))
                {
                    _usedQuestionIds.Add(item.questionId.Trim());
                }

                string normalized = NormalizeQuestionText(item.question);
                if (!string.IsNullOrEmpty(normalized))
                {
                    _usedNormalizedTexts.Add(normalized);
                }
            }
        }

        public static void RestoreFromSave(string savedPlaySessionId, IReadOnlyList<string> savedUsedQuestionIds)
        {
            if (!string.IsNullOrWhiteSpace(savedPlaySessionId))
            {
                _playSessionId = savedPlaySessionId.Trim();
            }

            if (savedUsedQuestionIds != null)
            {
                for (int i = 0; i < savedUsedQuestionIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(savedUsedQuestionIds[i]))
                    {
                        _usedQuestionIds.Add(savedUsedQuestionIds[i].Trim());
                    }
                }
            }
        }

        public static void ResetForNewGame()
        {
            _playSessionId = Guid.NewGuid().ToString("N");
            _usedQuestionIds.Clear();
            _usedNormalizedTexts.Clear();
        }

        private static string NormalizeQuestionText(string raw)
        {
            return string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim();
        }
    }

    /// <summary>
    /// Ngân hàng câu đố dự phòng chất lượng cao (Offline Fallback)
    /// Đảm bảo game chạy mượt 100% kể cả khi mất mạng hoặc chưa nhập API Key.
    /// </summary>
    public static class PangeaOfflineQuizBank
    {
        private static readonly List<TradeQuizItem> Bank = new List<TradeQuizItem>
        {
            new TradeQuizItem(
                "Thứ gì càng lấy đi nhiều thì nó lại càng to ra?",
                new string[] { "Cái hố", "Bóng tối", "Nỗi sợ", "Ký ức" },
                0
            ),
            new TradeQuizItem(
                "Thứ gì có thể đi xuyên qua tấm kính mà không làm vỡ nó?",
                new string[] { "Viên đạn", "Ánh sáng", "Cơn gió", "Bóng ma" },
                1
            ),
            new TradeQuizItem(
                "Trong căn phòng không có cửa sổ, thứ duy nhất luôn dõi theo ngươi là gì?",
                new string[] { "Camera ẩn", "Tử thần", "Cái bóng của ngươi", "Kẻ giấu mặt" },
                2
            ),
            new TradeQuizItem(
                "Ta đi trước tương lai, bỏ lại quá khứ, nhưng không bao giờ dừng lại. Ta là ai?",
                new string[] { "Bước chân", "Thời gian", "Nhịp thở", "Bóng đêm" },
                1
            ),
            new TradeQuizItem(
                "Càng nhìn vào ta trong bóng tối, ngươi càng thấy ít đi. Ta là gì?",
                new string[] { "Tấm gương", "Ảo ảnh", "Bóng tối", "Đôi mắt" },
                2
            ),
            new TradeQuizItem(
                "Thứ gì có chìa nhưng không có ổ khóa, có không gian nhưng không có phòng?",
                new string[] { "Bàn phím", "Tâm trí", "Bản đồ", "Chiếc hộp" },
                0
            )
        };

        public static List<TradeQuizItem> GetRandomQuestions(int count = 3, Func<TradeQuizItem, bool> isAlreadyUsed = null)
        {
            List<TradeQuizItem> preferredPool = new List<TradeQuizItem>(Bank.Count);
            List<TradeQuizItem> fallbackPool = new List<TradeQuizItem>(Bank.Count);

            for (int i = 0; i < Bank.Count; i++)
            {
                if (isAlreadyUsed != null && isAlreadyUsed(Bank[i]))
                {
                    fallbackPool.Add(Bank[i]);
                }
                else
                {
                    preferredPool.Add(Bank[i]);
                }
            }

            List<TradeQuizItem> selected = new List<TradeQuizItem>(count);

            while (selected.Count < count && preferredPool.Count > 0)
            {
                int randomIndex = UnityEngine.Random.Range(0, preferredPool.Count);
                selected.Add(preferredPool[randomIndex]);
                preferredPool.RemoveAt(randomIndex);
            }

            // Only backfill from previously seen offline questions if the entire offline bank was exhausted.
            while (selected.Count < count && fallbackPool.Count > 0)
            {
                int randomIndex = UnityEngine.Random.Range(0, fallbackPool.Count);
                selected.Add(fallbackPool[randomIndex]);
                fallbackPool.RemoveAt(randomIndex);
            }

            return selected;
        }
    }
}

