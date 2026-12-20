using System;
using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// Bộ não trung tâm quản lý Nhiệm vụ (Task / Quest):
    /// - Quản lý Task hiện tại và số thứ tự Task (taskOrder).
    /// - Quy tắc ưu tiên: Task có số thứ tự lớn hơn là task sau. Nếu vô tình kích hoạt lại task nhỏ hơn, vẫn ưu tiên giữ task lớn hơn.
    /// - Nhận tín hiệu từ TaskEvents để cập nhật tiến độ các Subtask.
    /// - Phát âm thanh phản hồi: Nhiệm vụ mới, Hoàn thành Subtask, Hoàn thành toàn bộ Tiêu đề (chỉ phát khi có AudioClip).
    /// - Lưu trữ tiến trình vào PlayerPrefs để tương thích với hệ thống SaveManager.
    /// </summary>
    public class TaskManager : MonoBehaviour
    {
        public const string SAVE_KEY_TASK_ORDER = "Current_Task_Order";

        public static TaskManager Instance { get; private set; }

        [Header("Nhiệm vụ Khởi đầu")]
        [Tooltip("Nhiệm vụ đầu tiên tự động kích hoạt khi bắt đầu game (nếu chưa có lưu trữ cũ)")]
        [SerializeField] private TaskData initialTask;

        [Header("Âm thanh Phản hồi (Để trống nếu không dùng)")]
        [SerializeField] private AudioSource audioSource;
        [Tooltip("Âm thanh khi nhận nhiệm vụ mới")]
        [SerializeField] private AudioClip newTaskAudio;
        [Tooltip("Âm thanh khi hoàn thành 1 mục tiêu con (Subtask)")]
        [SerializeField] private AudioClip subtaskCompleteAudio;
        [Tooltip("Âm thanh khi hoàn thành toàn bộ tiêu đề nhiệm vụ chính")]
        [SerializeField] private AudioClip taskCompleteAudio;

        [Header("Tùy chọn Lưu Trữ")]
        [SerializeField] private bool persistProgress = true;

        // Trạng thái runtime
        private int currentTaskOrder = 0;
        private TaskData activeTaskInstance;
        private bool isCurrentTaskCompleted = false;

        public int CurrentTaskOrder => currentTaskOrder;
        public TaskData ActiveTask => activeTaskInstance;
        public bool IsCurrentTaskCompleted => isCurrentTaskCompleted;

        // Các sự kiện tĩnh toàn cục cho UI và các hệ thống khác lắng nghe an toàn (không phụ thuộc Instance lifecycle)
        public static event Action<TaskData> OnTaskAssigned;
        public static event Action<SubTaskData> OnSubTaskProgressUpdated;
        public static event Action<TaskData> OnTaskFullyCompleted;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
            }

            if (persistProgress)
            {
                currentTaskOrder = TER.SaveSystem.SaveAccountScope.GetInt(SAVE_KEY_TASK_ORDER, 0);
            }
        }

        private void OnEnable()
        {
            TaskEvents.OnSignalEmitted += HandleSignalReceived;
        }

        private void OnDisable()
        {
            TaskEvents.OnSignalEmitted -= HandleSignalReceived;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            // Nếu chưa có task nào đang chạy và có thiết lập initialTask
            if (activeTaskInstance == null && initialTask != null)
            {
                // Chỉ nhận initialTask nếu tiến trình hiện tại chưa vượt qua nó
                if (currentTaskOrder <= initialTask.taskOrder)
                {
                    AssignTask(initialTask, isStartup: true);
                }
            }
        }

        /// <summary>
        /// Kích hoạt một Nhiệm vụ mới
        /// </summary>
        /// <param name="newTask">Dữ liệu Task từ ScriptableObject</param>
        /// <param name="isStartup">Đánh dấu nếu được gọi từ khởi động game</param>
        /// <returns>True nếu nhận task thành công, False nếu bị từ chối do số thứ tự nhỏ hơn hoặc không đủ điều kiện</returns>
        public bool AssignTask(TaskData newTask, bool isStartup = false)
        {
            if (newTask == null) return false;

            // 1. QUY TẮC BẢO VỆ TIẾN TRÌNH:
            // Nếu task mới có số thứ tự NHỎ HƠN HOẶC BẰNG task hiện tại -> BỎ QUA hoàn toàn, giữ nguyên task lớn hơn
            if (!isStartup && activeTaskInstance != null && newTask.taskOrder <= currentTaskOrder)
            {
                Debug.Log($"<color=yellow>[TaskManager] Bỏ qua Task '{newTask.taskTitle}' (Thứ tự: {newTask.taskOrder}) vì tiến trình hiện tại đã đạt {currentTaskOrder}.</color>");
                return false;
            }

            // 2. QUY TẮC PHỤ THUỘC (CHỐNG NHẢY CÓC):
            if (newTask.requiredPreviousOrder > 0 && currentTaskOrder < newTask.requiredPreviousOrder)
            {
                Debug.LogWarning($"<color=orange>[TaskManager] Chưa thể nhận Task '{newTask.taskTitle}'! Yêu cầu hoàn thành tối thiểu Task bậc {newTask.requiredPreviousOrder} (Hiện tại: {currentTaskOrder}).</color>");
                return false;
            }

            // 3. THIẾT LẬP TASK MỚI:
            currentTaskOrder = newTask.taskOrder;
            activeTaskInstance = newTask.CreateRuntimeInstance();
            isCurrentTaskCompleted = false;

            if (persistProgress)
            {
                TER.SaveSystem.SaveAccountScope.SetInt(SAVE_KEY_TASK_ORDER, currentTaskOrder);
                PlayerPrefs.Save();
            }

            // Phát âm thanh nhận task mới (nếu có audio clip)
            PlayAudio(newTaskAudio);

            Debug.Log($"<color=cyan><b>[TaskManager] NHẬN NHIỆM VỤ MỚI:</b> [{currentTaskOrder}] {activeTaskInstance.taskTitle}</color>");
            OnTaskAssigned?.Invoke(activeTaskInstance);

            // Kiểm tra ngay trường hợp task không có subtask nào (hoàn thành tức thì)
            if (activeTaskInstance.IsAllSubtasksCompleted())
            {
                CompleteCurrentTask();
            }

            return true;
        }

        /// <summary>
        /// Xử lý khi nhận được tín hiệu sự kiện từ trong game
        /// </summary>
        private void HandleSignalReceived(string signalId, int amount)
        {
            if (activeTaskInstance == null || isCurrentTaskCompleted) return;
            if (activeTaskInstance.subTasks == null) return;

            bool anySubtaskUpdated = false;

            for (int i = 0; i < activeTaskInstance.subTasks.Count; i++)
            {
                SubTaskData sub = activeTaskInstance.subTasks[i];
                if (sub != null && !sub.isCompleted && sub.targetSignal == signalId)
                {
                    bool justCompleted = sub.AddProgress(amount);
                    anySubtaskUpdated = true;

                    Debug.Log($"<color=white>[TaskManager] Tiến độ Subtask '{sub.description}': {sub.currentAmount}/{sub.targetAmount}</color>");

                    if (justCompleted)
                    {
                        PlayAudio(subtaskCompleteAudio);
                        Debug.Log($"<color=green>[TaskManager] ĐÃ XONG MỤC TIÊU CON: '{sub.description}'!</color>");
                    }

                    OnSubTaskProgressUpdated?.Invoke(sub);
                }
            }

            // Kiểm tra xem đã hoàn thành toàn bộ Subtask của nhiệm vụ chính hay chưa
            if (anySubtaskUpdated && activeTaskInstance.IsAllSubtasksCompleted())
            {
                CompleteCurrentTask();
            }
        }

        /// <summary>
        /// Đánh dấu hoàn thành toàn bộ tiêu đề nhiệm vụ hiện tại
        /// </summary>
        private void CompleteCurrentTask()
        {
            if (isCurrentTaskCompleted) return;

            isCurrentTaskCompleted = true;
            PlayAudio(taskCompleteAudio);

            Debug.Log($"<color=green><b>[TaskManager] HOÀN THÀNH TIÊU ĐỀ NHIỆM VỤ:</b> '{activeTaskInstance.taskTitle}'!</color>");
            OnTaskFullyCompleted?.Invoke(activeTaskInstance);
        }

        /// <summary>
        /// Phát âm thanh an toàn: Nếu clip là null thì bỏ qua không phát
        /// </summary>
        private void PlayAudio(AudioClip clip)
        {
            if (clip != null && audioSource != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }

        /// <summary>
        /// Reset tiến trình nhiệm vụ về 0 (cho New Game / Replay)
        /// </summary>
        [ContextMenu("Reset Task Progress")]
        public void ResetProgress()
        {
            currentTaskOrder = 0;
            activeTaskInstance = null;
            isCurrentTaskCompleted = false;
            TER.SaveSystem.SaveAccountScope.DeleteKey(SAVE_KEY_TASK_ORDER);
            PlayerPrefs.Save();

            if (initialTask != null)
            {
                AssignTask(initialTask, isStartup: true);
            }
            Debug.Log("<color=yellow>[TaskManager] Đã reset tiến trình nhiệm vụ về ban đầu.</color>");
        }
    }
}

