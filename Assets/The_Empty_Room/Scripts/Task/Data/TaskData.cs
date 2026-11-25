using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// ScriptableObject định nghĩa một Nhiệm vụ (Task):
    /// - Có số thứ tự (taskOrder): Số lớn hơn là task sau.
    /// - Tiêu đề nhiệm vụ chính.
    /// - Danh sách các mục tiêu con (Subtasks).
    /// </summary>
    [CreateAssetMenu(fileName = "NewTask", menuName = "TER/Task/Task Data")]
    public class TaskData : ScriptableObject
    {
        [Header("Thứ tự & Định danh")]
        [Tooltip("Số thứ tự nhiệm vụ (Số lớn hơn là task sau. Ưu tiên giữ task lớn hơn nếu kích hoạt task nhỏ hơn)")]
        public int taskOrder = 1;

        [Tooltip("Mã định danh duy nhất của Task (vd: task_escape_room)")]
        public string taskId = "task_01";

        [Header("Tiêu đề & Mô tả")]
        [Tooltip("Tiêu đề chính của nhiệm vụ hiển thị trên Canvas")]
        public string taskTitle = "Tiêu đề nhiệm vụ chính";

        [Tooltip("Mô tả chi tiết hoặc ghi chú (tùy chọn)")]
        [TextArea(2, 4)]
        public string taskDescription = "";

        [Header("Quy tắc phụ thuộc (Chống nhảy cóc)")]
        [Tooltip("Yêu cầu taskOrder trước đó phải đạt tối thiểu mức này mới nhận được task này (0 = không yêu cầu)")]
        public int requiredPreviousOrder = 0;

        [Header("Danh sách Mục tiêu con (Subtasks)")]
        [Tooltip("Danh sách các mục tiêu con. Cần hoàn thành TẤT CẢ mục tiêu này mới tính là xong tiêu đề chính")]
        public List<SubTaskData> subTasks = new List<SubTaskData>();

        /// <summary>
        /// Nhân bản ra một bản runtime để tiến trình không ghi đè vào ScriptableObject asset gốc
        /// </summary>
        public TaskData CreateRuntimeInstance()
        {
            TaskData instance = ScriptableObject.CreateInstance<TaskData>();
            instance.name = this.name + " (Runtime)";
            instance.taskOrder = this.taskOrder;
            instance.taskId = this.taskId;
            instance.taskTitle = this.taskTitle;
            instance.taskDescription = this.taskDescription;
            instance.requiredPreviousOrder = this.requiredPreviousOrder;

            instance.subTasks = new List<SubTaskData>();
            if (this.subTasks != null)
            {
                foreach (var st in this.subTasks)
                {
                    if (st != null)
                    {
                        instance.subTasks.Add(st.Clone());
                    }
                }
            }

            return instance;
        }

        /// <summary>
        /// Kiểm tra xem toàn bộ các subtasks đã hoàn thành hay chưa
        /// </summary>
        public bool IsAllSubtasksCompleted()
        {
            if (subTasks == null || subTasks.Count == 0) return true;

            for (int i = 0; i < subTasks.Count; i++)
            {
                if (!subTasks[i].isCompleted)
                {
                    return false;
                }
            }
            return true;
        }
    }
}

