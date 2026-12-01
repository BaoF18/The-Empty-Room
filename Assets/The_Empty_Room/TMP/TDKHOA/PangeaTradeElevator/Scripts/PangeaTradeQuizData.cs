using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    [Serializable]
    public class TradeQuizItem
    {
        public string question;
        public string[] options;
        public int correctIndex;
        public bool[] correctMask;

        public TradeQuizItem(string question, string[] options, int correctIndex, bool[] correctMask = null)
        {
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

        public static List<TradeQuizItem> GetRandomQuestions(int count = 3)
        {
            List<TradeQuizItem> pool = new List<TradeQuizItem>(Bank);
            List<TradeQuizItem> selected = new List<TradeQuizItem>();

            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int randomIndex = UnityEngine.Random.Range(0, pool.Count);
                selected.Add(pool[randomIndex]);
                pool.RemoveAt(randomIndex);
            }

            return selected;
        }
    }
}

