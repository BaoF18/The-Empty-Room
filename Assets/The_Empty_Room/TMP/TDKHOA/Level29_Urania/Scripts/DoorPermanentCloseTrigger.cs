using System.Collections;
using UnityEngine;
using TER.Interaction;
using TER.Story;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Gắn vào GameObject có BoxCollider (Is Trigger = true).
    /// Khi Player bước vào, cửa sẽ đóng sập lại và bị khóa chặt vĩnh viễn (không thể tương tác hay mở lại).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DoorPermanentCloseTrigger : MonoBehaviour
    {
        [Header("1. Cửa cần đóng vĩnh viễn")]
        [Tooltip("Kéo UraniaDoor vào đây.")]
        [SerializeField] private UraniaDoor uraniaDoor;

        [Tooltip("Hoặc kéo DoorInteractable thông thường nếu dùng cửa chuẩn của game.")]
        [SerializeField] private TER.Doors.DoorInteractable standardDoor;

        [Tooltip("Tự động tìm cửa ở gần nếu chưa gán thủ công.")]
        [SerializeField] private bool autoFindDoor = true;

        [Header("2. Tùy chỉnh hiệu ứng đóng")]
        [Tooltip("Thời gian chờ trước khi cửa bắt đầu đóng (giây). Giúp nhân vật bước qua hẳn khung cửa.")]
        [SerializeField] private float delayBeforeClose = 0.2f;

        [Tooltip("Thời gian cửa xoay đóng lại (giây). 0.6 ~ 0.8s cho chuyển động đóng mượt mà và dứt khoát.")]
        [SerializeField] private float closeDuration = 0.7f;

        [Tooltip("Âm thanh sập cửa (tùy chọn).")]
        [SerializeField] private AudioClip slamSound;

        [Header("3. Thông báo cốt truyện (Tùy chọn)")]
        [TextArea(1, 3)]
        [SerializeField] private string closeMessage = "Cánh cửa đóng sập lại phía sau bạn và bị khóa chặt... Không còn đường quay lại nữa.";

        private bool hasClosed = false;

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }
        }

        private void Awake()
        {
            FindDoorReferences();
        }

        private void FindDoorReferences()
        {
            if (autoFindDoor)
            {
                if (uraniaDoor == null)
                    uraniaDoor = FindFirstObjectByType<UraniaDoor>();

                if (uraniaDoor == null && standardDoor == null)
                    standardDoor = FindFirstObjectByType<TER.Doors.DoorInteractable>();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            TryPermanentClose(other);
        }

        private void TryPermanentClose(Collider other)
        {
            if (hasClosed || other == null)
                return;

            // Kiểm tra xem có phải Player bước vào không
            bool isPlayer = other.CompareTag("Player") ||
                            other.transform.root.CompareTag("Player") ||
                            other.GetComponentInParent<PlayerInteractor>() != null;

            if (!isPlayer)
                return;

            hasClosed = true;
            StartCoroutine(CloseDoorSequence());
        }

        private IEnumerator CloseDoorSequence()
        {
            if (delayBeforeClose > 0f)
            {
                yield return new WaitForSeconds(delayBeforeClose);
            }

            FindDoorReferences();

            // 1. Nếu là UraniaDoor -> Đóng mượt mà và khóa vĩnh viễn
            if (uraniaDoor != null)
            {
                uraniaDoor.LockPermanently(closeDuration);
                Debug.Log("<color=red><b>[DoorPermanentCloseTrigger]</b> UraniaDoor đã đóng và khóa vĩnh viễn!</color>");
            }
            // 2. Nếu là DoorInteractable chuẩn -> Đóng lại và vô hiệu hóa tương tác vĩnh viễn
            else if (standardDoor != null)
            {
                standardDoor.AutoCloseAndLock();
                standardDoor.enabled = false;
                Debug.Log("<color=red><b>[DoorPermanentCloseTrigger]</b> StandardDoor đã đóng và khóa vĩnh viễn!</color>");
            }
            else
            {
                Debug.LogWarning("[DoorPermanentCloseTrigger] Chưa tìm thấy cửa nào để đóng! Hãy kéo cửa vào ô Urania Door trên Inspector.", this);
            }

            // 3. Phát âm thanh sập cửa nếu có
            if (slamSound != null)
            {
                AudioSource.PlayClipAtPoint(slamSound, transform.position, 1.0f);
            }

            // 4. Hiển thị thông báo cốt truyện nếu có
            if (!string.IsNullOrEmpty(closeMessage))
            {
                StoryFeedback.Notify(null, closeMessage);
            }
        }
    }
}
