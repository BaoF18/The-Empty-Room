using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace TER.TaskSystem.UI
{
    /// <summary>
    /// Component hiển thị Nhiệm vụ lên UI Canvas của người chơi:
    /// - Hiển thị Tiêu đề nhiệm vụ chính.
    /// - Hiển thị danh sách các mục tiêu con (Subtasks) kèm tiến độ [1/3] và trạng thái hoàn thành [✓].
    /// - Thiết kế linh hoạt: Hỗ trợ cả cơ chế sinh dòng tự động (Prefab) LẪN kéo thả các dòng Text có sẵn trên Canvas của bạn.
    /// </summary>
    public class TaskHUDView : MonoBehaviour
    {
        [Header("Khung hiển thị chính")]
        [Tooltip("Panel tổng chứa UI nhiệm vụ (tự động bật khi có nhiệm vụ)")]
        [SerializeField] private GameObject taskPanel;

        [Header("Text Tiêu đề")]
        [Tooltip("Text hiển thị tiêu đề nhiệm vụ chính")]
        [SerializeField] private TMP_Text taskTitleText;

        [Header("Hiển thị Mục tiêu con (Cách 1: Sinh dòng động qua Container & Prefab)")]
        [Tooltip("Vùng chứa các dòng subtask (vd: VerticalLayoutGroup)")]
        [SerializeField] private Transform subtaskContainer;
        [Tooltip("Prefab dòng text mẫu cho từng subtask (chứa component TMP_Text)")]
        [SerializeField] private GameObject subtaskRowPrefab;

        [Header("Hiển thị Mục tiêu con (Cách 2: Gán sẵn các dòng Text trên Canvas của bạn)")]
        [Tooltip("Nếu bạn đã xếp sẵn các dòng Text trong Canvas, kéo thả vào đây (không cần dùng prefab)")]
        [SerializeField] private TMP_Text[] prebuiltSubtaskRows;

        [Header("Định dạng & Màu sắc")]
        [SerializeField] private Color titleActiveColor = new Color(1f, 0.9f, 0.4f);
        [SerializeField] private Color titleCompletedColor = new Color(0.35f, 0.95f, 0.45f);
        [SerializeField] private Color subtaskPendingColor = Color.white;
        [SerializeField] private Color subtaskCompletedColor = new Color(0.4f, 0.9f, 0.5f);

        [SerializeField] private string pendingPrefix = "- ";
        [SerializeField] private string completedPrefix = "[✓] ";

        // Danh sách các row được sinh ra động
        private readonly List<GameObject> spawnedRows = new List<GameObject>();
        private readonly List<TMP_Text> activeRowTexts = new List<TMP_Text>();

        private void OnEnable()
        {
            TaskManager.OnTaskAssigned += HandleTaskAssigned;
            TaskManager.OnSubTaskProgressUpdated += HandleSubTaskUpdated;
            TaskManager.OnTaskFullyCompleted += HandleTaskCompleted;

            // Đồng bộ ngay task đang hoạt động (nếu có sẵn)
            if (TaskManager.Instance != null && TaskManager.Instance.ActiveTask != null)
            {
                HandleTaskAssigned(TaskManager.Instance.ActiveTask);
            }
        }

        private void OnDisable()
        {
            TaskManager.OnTaskAssigned -= HandleTaskAssigned;
            TaskManager.OnSubTaskProgressUpdated -= HandleSubTaskUpdated;
            TaskManager.OnTaskFullyCompleted -= HandleTaskCompleted;
        }

        private void Start()
        {
            // Kiểm tra kết nối lại nếu TaskManager khởi động sau
            if (TaskManager.Instance != null && TaskManager.Instance.ActiveTask != null)
            {
                HandleTaskAssigned(TaskManager.Instance.ActiveTask);
            }
        }

        private void HandleTaskAssigned(TaskData task)
        {
            if (task == null) return;

            if (taskPanel != null && !taskPanel.activeSelf)
            {
                taskPanel.SetActive(true);
            }

            // 1. Cập nhật Tiêu đề
            if (taskTitleText != null)
            {
                taskTitleText.text = task.taskTitle;
                taskTitleText.color = titleActiveColor;
            }

            // 2. Dọn dẹp các dòng cũ đã sinh động
            ClearSpawnedRows();
            activeRowTexts.Clear();

            // 3. Hiển thị danh sách Subtasks
            if (task.subTasks == null || task.subTasks.Count == 0) return;

            for (int i = 0; i < task.subTasks.Count; i++)
            {
                SubTaskData sub = task.subTasks[i];
                TMP_Text rowText = null;

                // Ưu tiên Cách 2: Sử dụng dòng text đã dựng sẵn trong Canvas
                if (prebuiltSubtaskRows != null && i < prebuiltSubtaskRows.Length && prebuiltSubtaskRows[i] != null)
                {
                    rowText = prebuiltSubtaskRows[i];
                    rowText.gameObject.SetActive(true);
                }
                // Cách 1: Sinh dòng mới từ Prefab mẫu
                else if (subtaskContainer != null && subtaskRowPrefab != null)
                {
                    GameObject rowObj = Instantiate(subtaskRowPrefab, subtaskContainer);
                    rowObj.SetActive(true);
                    rowText = rowObj.GetComponentInChildren<TMP_Text>();
                    spawnedRows.Add(rowObj);
                }

                if (rowText != null)
                {
                    activeRowTexts.Add(rowText);
                    UpdateSubtaskRowText(rowText, sub);
                }
            }

            // Ẩn các dòng dựng sẵn còn thừa (nếu có)
            if (prebuiltSubtaskRows != null)
            {
                for (int i = task.subTasks.Count; i < prebuiltSubtaskRows.Length; i++)
                {
                    if (prebuiltSubtaskRows[i] != null)
                    {
                        prebuiltSubtaskRows[i].gameObject.SetActive(false);
                    }
                }
            }
        }

        private void HandleSubTaskUpdated(SubTaskData updatedSubtask)
        {
            if (TaskManager.Instance == null || TaskManager.Instance.ActiveTask == null) return;
            TaskData active = TaskManager.Instance.ActiveTask;

            if (active.subTasks == null) return;

            for (int i = 0; i < active.subTasks.Count; i++)
            {
                if (active.subTasks[i] == updatedSubtask)
                {
                    if (i < activeRowTexts.Count && activeRowTexts[i] != null)
                    {
                        UpdateSubtaskRowText(activeRowTexts[i], updatedSubtask);
                    }
                    break;
                }
            }
        }

        private void HandleTaskCompleted(TaskData task)
        {
            if (taskTitleText != null)
            {
                taskTitleText.text = task.taskTitle + " (HOÀN THÀNH)";
                taskTitleText.color = titleCompletedColor;
            }
        }

        private void UpdateSubtaskRowText(TMP_Text rowText, SubTaskData sub)
        {
            if (rowText == null || sub == null) return;

            string progressStr = "";
            if (sub.targetAmount > 1)
            {
                progressStr = $" ({sub.currentAmount}/{sub.targetAmount})";
            }

            if (sub.isCompleted)
            {
                rowText.text = $"<s>{completedPrefix}{sub.description}{progressStr}</s>";
                rowText.color = subtaskCompletedColor;
            }
            else
            {
                rowText.text = $"{pendingPrefix}{sub.description}{progressStr}";
                rowText.color = subtaskPendingColor;
            }
        }

        private void ClearSpawnedRows()
        {
            for (int i = 0; i < spawnedRows.Count; i++)
            {
                if (spawnedRows[i] != null)
                {
                    Destroy(spawnedRows[i]);
                }
            }
            spawnedRows.Clear();
        }
    }
}

