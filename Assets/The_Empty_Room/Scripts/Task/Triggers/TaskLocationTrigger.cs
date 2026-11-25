using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// Gắn vào một GameObject có Collider (IsTrigger = true) trong Scene:
    /// - Khi người chơi bước vào vùng này:
    ///   + Có thể giao một Nhiệm vụ mới (taskToAssign).
    ///   + Hoặc/và gửi một tín hiệu hoàn thành Subtask (signalToSend).
    /// - Hỗ trợ cờ triggerOnce để tránh spam tín hiệu khi đi ra đi vào nhiều lần.
    /// - Tuyệt đối không cần sửa code cũ của thế giới game.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class TaskLocationTrigger : MonoBehaviour
    {
        [Header("Hành động khi người chơi bước vào")]
        [Tooltip("Giao nhiệm vụ mới này khi bước vào vùng (để trống nếu trigger này chỉ dùng để hoàn thành subtask)")]
        [SerializeField] private TaskData taskToAssign;

        [Tooltip("Bắn tín hiệu này khi bước vào vùng (vd: 'reach_living_room' để hoàn thành subtask đi đến phòng khách)")]
        [SerializeField] private string signalToSend = "";
        [SerializeField] private int signalAmount = 1;

        [Header("Tùy chọn Kích hoạt")]
        [Tooltip("Chỉ kích hoạt đúng 1 lần duy nhất, sau đó tự vô hiệu hóa trigger")]
        [SerializeField] private bool triggerOnce = true;

        [Tooltip("Tag của nhân vật người chơi")]
        [SerializeField] private string playerTag = "Player";

        private bool hasTriggered = false;

        private void Awake()
        {
            Collider col = GetComponent<Collider>();
            if (col != null && !col.isTrigger)
            {
                col.isTrigger = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnce) return;

            // Kiểm tra chính xác đối tượng va chạm là Player
            if (!IsPlayer(other)) return;

            bool executedAny = false;

            // 1. Kích hoạt Task mới (nếu có cấu hình)
            if (taskToAssign != null && TaskManager.Instance != null)
            {
                bool assigned = TaskManager.Instance.AssignTask(taskToAssign);
                if (assigned) executedAny = true;
            }

            // 2. Bắn tín hiệu hoàn thành Subtask (nếu có cấu hình)
            if (!string.IsNullOrEmpty(signalToSend))
            {
                TaskEvents.SendSignal(signalToSend, signalAmount);
                executedAny = true;
            }

            if (executedAny && triggerOnce)
            {
                hasTriggered = true;
                Collider col = GetComponent<Collider>();
                if (col != null) col.enabled = false;
                this.enabled = false;
            }
        }

        private bool IsPlayer(Collider other)
        {
            if (other.CompareTag(playerTag)) return true;

            // Kiểm tra trường hợp collider con va chạm (như chân, tay của Player)
            Transform parent = other.transform.parent;
            if (parent != null && parent.CompareTag(playerTag)) return true;

            if (other.GetComponentInParent<CharacterController>() != null) return true;

            return false;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            // Vẽ hộp màu xanh lá trong Scene view để Level Designer dễ quan sát vị trí trigger
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.35f);
                if (col is BoxCollider box)
                {
                    Gizmos.matrix = transform.localToWorldMatrix;
                    Gizmos.DrawCube(box.center, box.size);
                    Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.9f);
                    Gizmos.DrawWireCube(box.center, box.size);
                }
            }
        }
#endif
    }
}

