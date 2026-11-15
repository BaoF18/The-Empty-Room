using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Gắn vào một BoxCollider (Trigger) đặt trước cửa Thang Máy bị hỏng.
    /// Khi người chơi bước tới chạm vào trigger:
    /// - Đánh dấu cờ Thang máy đã hỏng (isElevatorBrokenFound = true)
    /// - Phát âm thanh lỗi kẹt thang máy (ErrorElevator.mp3)
    /// - Mở khóa lựa chọn [2. Nhờ sửa thang máy] khi quay lại gặp Pangea!
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ElevatorBrokenTrigger : MonoBehaviour
    {
        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip errorElevatorClip;

        [Header("Settings")]
        [SerializeField] private bool triggerOnlyOnce = true;
        private bool hasTriggered = false;

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnlyOnce) return;

            // Kiểm tra xem có phải Player bước vào không
            if (other.CompareTag("Player") || other.GetComponentInParent<TER.Player.Core.PlayerMovementController>() != null || other.name.Contains("Player"))
            {
                hasTriggered = true;
                PangeaTraderController.isElevatorBrokenFound = true;

                Debug.Log("[ELEVATOR] Người chơi đã phát hiện thang máy bị hỏng! Cờ isElevatorBrokenFound = TRUE.");

                if (audioSource != null && errorElevatorClip != null)
                {
                    audioSource.PlayOneShot(errorElevatorClip);
                }
            }
        }
    }
}

