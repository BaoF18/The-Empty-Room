using UnityEngine;

namespace TER.TaskSystem
{
    /// <summary>
    /// Component vạn năng gửi tín hiệu nhiệm vụ:
    /// - Có thể gọi hàm Send() từ bất kỳ sự kiện UnityEvent nào (Nút bấm, Nói chuyện NPC, Giải xong câu đố...).
    /// - Hoặc tự động gửi khi GameObject bị ẩn (SetActive false) hoặc bị hủy (Destroy), rất tiện khi gắn vào vật phẩm nhặt đồ.
    /// - Tuyệt đối không cần can thiệp hay chỉnh sửa code gốc của item hay NPC!
    /// </summary>
    public class TaskSignalSender : MonoBehaviour
    {
        [Header("Cấu hình Tín hiệu")]
        [Tooltip("Mã tín hiệu nhiệm vụ sẽ gửi đi (vd: 'talk_npc_guide', 'pickup_gold_key')")]
        [SerializeField] private string signalId = "signal_01";
        [SerializeField] private int amount = 1;

        [Header("Tự động kích hoạt khi")]
        [Tooltip("Tự động gửi tín hiệu khi GameObject này bị Disable / SetActive(false) (tiện cho Item)")]
        [SerializeField] private bool sendOnDisable = false;

        [Tooltip("Tự động gửi tín hiệu khi GameObject này bị tiêu hủy / Destroy (tiện cho Item)")]
        [SerializeField] private bool sendOnDestroy = false;

        [Tooltip("Tự động gửi tín hiệu khi người chơi va chạm vào Trigger này")]
        [SerializeField] private bool sendOnTriggerEnter = false;

        [Header("Tùy chọn")]
        [Tooltip("Chỉ cho phép gửi đúng 1 lần")]
        [SerializeField] private bool sendOnce = true;

        [Tooltip("Tag của người chơi khi dùng sendOnTriggerEnter")]
        [SerializeField] private string playerTag = "Player";

        private bool hasSent = false;

        /// <summary>
        /// Hàm này có thể kéo thả trực tiếp vào UnityEvent trên Inspector
        /// </summary>
        public void Send()
        {
            if (hasSent && sendOnce) return;

            if (!string.IsNullOrEmpty(signalId))
            {
                TaskEvents.SendSignal(signalId, amount);
                hasSent = true;
                Debug.Log($"<color=cyan>[TaskSignalSender] Đã phát tín hiệu '{signalId}' (Số lượng: {amount}) từ '{gameObject.name}'.</color>");
            }
        }

        private void OnDisable()
        {
            if (sendOnDisable && (!hasSent || !sendOnce))
            {
                // Tránh phát khi Scene đang dọn dẹp tắt game
                if (gameObject.scene.isLoaded)
                {
                    Send();
                }
            }
        }

        private void OnDestroy()
        {
            if (sendOnDestroy && (!hasSent || !sendOnce))
            {
                if (gameObject.scene.isLoaded)
                {
                    Send();
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!sendOnTriggerEnter || (hasSent && sendOnce)) return;

            if (other.CompareTag(playerTag) || other.GetComponentInParent<CharacterController>() != null)
            {
                Send();
            }
        }
    }
}

