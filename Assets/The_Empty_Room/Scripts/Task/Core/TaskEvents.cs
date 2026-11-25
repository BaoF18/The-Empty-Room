using System;
using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// Hệ thống truyền nhận tín hiệu sự kiện toàn cục (Event Bus) không ghép nối.
    /// Cho phép bất kỳ hành vi nào trong game (nhặt đồ, bấm nút, nói chuyện NPC)
    /// gửi tín hiệu về cho TaskManager mà KHÔNG cần tham chiếu trực tiếp đến code cũ.
    /// </summary>
    public static class TaskEvents
    {
        public static event Action<string, int> OnSignalEmitted;

        /// <summary>
        /// Bắn một tín hiệu hoàn thành mục tiêu nhiệm vụ
        /// </summary>
        /// <param name="signalId">Mã định danh tín hiệu (vd: "pickup_gold_key")</param>
        /// <param name="amount">Số lượng tích lũy (mặc định 1)</param>
        public static void SendSignal(string signalId, int amount = 1)
        {
            if (string.IsNullOrEmpty(signalId)) return;

            OnSignalEmitted?.Invoke(signalId, amount);
        }
    }
}

