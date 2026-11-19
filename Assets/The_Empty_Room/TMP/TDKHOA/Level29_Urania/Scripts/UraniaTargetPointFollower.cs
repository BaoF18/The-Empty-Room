using UnityEngine;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Gắn lên GameObject 'TargetPoint' để tự động bám dính theo 'character' khi Urania di chuyển tuần tra trong phòng.
    /// Giúp vùng nhìn / tương tác (LookFocusZone, Collider) luôn di chuyển đồng bộ với model của Urania.
    /// </summary>
    public class UraniaTargetPointFollower : MonoBehaviour
    {
        [Header("Target Character")]
        [Tooltip("Transform của 'character' (nếu để trống, script sẽ tự động tìm trong cùng GameObject cha 'Urania Variant')")]
        [SerializeField] private Transform targetCharacter;

        [Header("Offset Settings")]
        [Tooltip("Độ lệch vị trí so với chân character (thường cao khoảng 1.5m - 1.6m ngang tầm ngực/đầu để người chơi tương tác)")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 1.57f, 0f);

        [Tooltip("Đồng bộ hướng xoay theo character")]
        [SerializeField] private bool followRotation = true;

        [Tooltip("Tự động đặt làm con (Child) trực tiếp của character khi bắt đầu game")]
        [SerializeField] private bool autoParentToCharacter = false;

        private void Awake()
        {
            AutoFindCharacter();
        }

        private void Start()
        {
            AutoFindCharacter();

            // Nếu muốn dính cứng ngắc làm con của character
            if (autoParentToCharacter && targetCharacter != null)
            {
                transform.SetParent(targetCharacter, true);
                transform.localPosition = offset;
                if (followRotation)
                {
                    transform.localRotation = Quaternion.identity;
                }
            }
        }

        private void LateUpdate()
        {
            if (autoParentToCharacter || targetCharacter == null) return;

            // Bám dính vị trí của character trong LateUpdate (sau khi NavMeshAgent và Animation đã cập nhật xong)
            transform.position = targetCharacter.position + (followRotation ? targetCharacter.rotation * offset : offset);

            if (followRotation)
            {
                transform.rotation = targetCharacter.rotation;
            }
        }

        [ContextMenu("Auto Find Character")]
        public void AutoFindCharacter()
        {
            if (targetCharacter != null) return;

            // 1. Tìm 'character' nằm cùng cấp cha (Urania Variant)
            if (transform.parent != null)
            {
                Transform found = transform.parent.Find("character");
                if (found != null)
                {
                    targetCharacter = found;
                    return;
                }

                // Tìm trong các con cháu của cha
                var children = transform.parent.GetComponentsInChildren<Transform>(true);
                foreach (var child in children)
                {
                    if (child.name == "character")
                    {
                        targetCharacter = child;
                        return;
                    }
                }
            }

            // 2. Fallback tìm theo tên trong scene
            GameObject go = GameObject.Find("character");
            if (go != null)
            {
                targetCharacter = go.transform;
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.position, 0.2f);

            if (targetCharacter != null)
            {
                Gizmos.DrawLine(transform.position, targetCharacter.position);
            }
        }
    }
}

