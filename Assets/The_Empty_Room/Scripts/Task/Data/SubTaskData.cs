using System;
using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// Dữ liệu của một mục tiêu con (Subtask).
    /// </summary>
    [Serializable]
    public class SubTaskData
    {
        [Tooltip("Mã định danh riêng cho mục tiêu con (vd: sub_gold_key)")]
        public string subTaskId = "sub_01";

        [Tooltip("Mô tả hiển thị trên UI (vd: 'Nhặt chìa khóa vàng trên bàn')")]
        public string description = "Nội dung mục tiêu con";

        [Tooltip("Mã tín hiệu (Signal ID) lắng nghe để hoàn thành mục tiêu này (vd: 'pickup_gold_key')")]
        public string targetSignal = "signal_01";

        [Tooltip("Số lượng cần đạt (Mặc định: 1)")]
        [Min(1)]
        public int targetAmount = 1;

        [Tooltip("Tiến độ hiện tại (Runtime)")]
        public int currentAmount = 0;

        [Tooltip("Trạng thái đã hoàn thành hay chưa")]
        public bool isCompleted = false;

        public SubTaskData Clone()
        {
            return new SubTaskData
            {
                subTaskId = this.subTaskId,
                description = this.description,
                targetSignal = this.targetSignal,
                targetAmount = this.targetAmount,
                currentAmount = 0,
                isCompleted = false
            };
        }

        public bool AddProgress(int amount)
        {
            if (isCompleted) return false;

            currentAmount = Mathf.Min(currentAmount + amount, targetAmount);
            if (currentAmount >= targetAmount)
            {
                isCompleted = true;
                return true; // Vừa hoàn thành
            }
            return false;
        }
    }
}

