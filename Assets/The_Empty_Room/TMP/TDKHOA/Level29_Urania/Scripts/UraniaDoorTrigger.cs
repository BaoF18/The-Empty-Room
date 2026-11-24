using UnityEngine;
using TER.Doors;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Gắn script này lên GameObject chứa BoxCollider (Is Trigger = true) trong Scene.
    /// Khi Urania bước vào BoxCollider -> Tự động mở cửa và vô hiệu hóa trigger.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class UraniaDoorTrigger : MonoBehaviour
    {
        [Header("Door Reference")]
        [Tooltip("Kéo cánh cửa UraniaDoor (hoặc DoorInteractable) vào đây. Nếu để trống sẽ tự tìm.")]
        public UraniaDoor uraniaDoor;
        public DoorInteractable door;

        private void Awake()
        {
            // 1. Tự động tìm cánh cửa nếu chưa kéo thả vào Inspector
            if (uraniaDoor == null && door == null)
            {
                GameObject doorObj = GameObject.Find("WoodDoor.001") ?? GameObject.Find("Door.001");
                if (doorObj != null)
                {
                    uraniaDoor = doorObj.GetComponent<UraniaDoor>();
                    door = doorObj.GetComponent<DoorInteractable>();
                }
                if (uraniaDoor == null && door == null)
                {
                    uraniaDoor = FindFirstObjectByType<UraniaDoor>();
                    door = FindFirstObjectByType<DoorInteractable>();
                }
            }

            // 2. Đảm bảo BoxCollider bật Is Trigger
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            // 3. Tự động thêm Rigidbody Kinematic nếu chưa có (quy tắc bắt buộc của Unity để OnTriggerEnter hoạt động)
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (uraniaDoor != null)
            {
                if (uraniaDoor.IsOpen) return;

                if (IsUrania(other))
                {
                    Debug.Log($"<color=green>[UraniaDoorTrigger] Urania ({other.name}) đã bước vào BoxCollider -> Mở cửa {uraniaDoor.gameObject.name}!</color>");
                    uraniaDoor.AutoUnlockAndOpen();
                    gameObject.SetActive(false);
                }
                return;
            }

            if (door != null)
            {
                if (door.IsOpen) return;

                if (IsUrania(other))
                {
                    Debug.Log($"<color=green>[UraniaDoorTrigger] Urania ({other.name}) đã bước vào BoxCollider -> Mở cửa {door.gameObject.name}!</color>");
                    door.AutoUnlockAndOpen();
                    gameObject.SetActive(false);
                }
            }
        }

        private bool IsUrania(Collider other)
        {
            if (other == null || other.CompareTag("Player")) return false;

            // Kiểm tra object con 'character' hoặc cha 'Urania Variant' hoặc component NPCMovement
            return other.name == "character" ||
                   other.name.Contains("Urania") ||
                   (other.transform.parent != null && other.transform.parent.name.Contains("Urania")) ||
                   other.GetComponentInParent<NPCMovement>() != null;
        }
    }
}
