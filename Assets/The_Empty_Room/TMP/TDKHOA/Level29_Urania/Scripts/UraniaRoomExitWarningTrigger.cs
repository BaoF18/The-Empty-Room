using UnityEngine;
using UnityEngine.Events;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Xử lý sự kiện Kaine rời phòng UraniaRoom ra ngoài thám hiểm.
    /// - Urania KHÔNG còn cản Kaine nữa. Nàng chỉ lặng lẽ nhìn theo với nỗi buồn cô độc (Sad).
    /// - Khi Kaine bước ra ngoài, cánh cửa sẽ đóng lại và khóa vĩnh viễn (Point of No Return) - Kaine không thể quay lại phòng nữa.
    /// Gắn script này lên một GameObject có BoxCollider (IsTrigger = true) đặt tại cửa ra của phòng.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class UraniaRoomExitWarningTrigger : MonoBehaviour
    {
        [Header("Urania References")]
        [Tooltip("Script đi tuần của Urania (sẽ dừng lại khi Kaine rời đi)")]
        [SerializeField] private UraniaRoomPatrol uraniaPatrol;
        [Tooltip("Script animation của Urania (đổi sang Sad để lặng lẽ nhìn Kaine ra đi)")]
        [SerializeField] private NPCStateAnimation uraniaStateAnimation;
        [Tooltip("Transform của Urania để xoay người nhìn theo bóng lưng Kaine")]
        [SerializeField] private Transform uraniaTransform;

        [Header("Point of No Return - Door & Barrier Settings")]
        [Tooltip("Collider chặn cửa sau khi Kaine bước ra ngoài (ngăn Kaine quay ngược lại vào phòng)")]
        [SerializeField] private Collider doorBlockerCollider;
        [Tooltip("Cánh cửa phòng (nếu có Animator hoặc script đóng cửa)")]
        [SerializeField] private GameObject exitDoorObject;
        [Tooltip("Trigger cửa vào (UraniaRoomWarpTrigger) để vô hiệu hóa, tránh bị warp ngược lại")]
        [SerializeField] private UraniaRoomWarpTrigger entryWarpTrigger;

        [Header("Player Settings")]
        [SerializeField] private string playerTag = "Player";

        [Header("State Tracking")]
        private bool hasExited = false;

        [Header("Events")]
        [Tooltip("Kích hoạt khi Kaine bước ra cửa (Urania dừng tuần tra, chuyển Sad, nhìn theo bóng lưng)")]
        [SerializeField] private UnityEvent onPlayerLeaving = new UnityEvent();

        [Tooltip("Kích hoạt khi cửa chính thức đóng lại khóa vĩnh viễn (Kaine không thể quay lại phòng nữa)")]
        [SerializeField] private UnityEvent onDoorLockedPermanently = new UnityEvent();

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void Awake()
        {
            AutoFindReferences();

            // Đảm bảo ban đầu barrier chưa chặn
            if (doorBlockerCollider != null)
            {
                doorBlockerCollider.enabled = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasExited) return;
            if (!IsPlayer(other)) return;

            hasExited = true;
            HandlePlayerExit();
        }

        /// <summary>
        /// Xử lý diễn biến khi Kaine bước ra ngoài phòng.
        /// </summary>
        [ContextMenu("Simulate Player Exit")]
        public void HandlePlayerExit()
        {
            // 1. Urania không còn cản đường nữa. Dừng đi tuần đồ nội thất.
            if (uraniaPatrol != null)
            {
                uraniaPatrol.StopPatrol();
            }

            // 2. Urania đổi animation sang Sad (lặng lẽ cam chịu, buồn bã vì bị bỏ lại một mình)
            if (uraniaStateAnimation != null)
            {
                uraniaStateAnimation.PlaySad();
            }

            // 3. Xoay Urania về phía cửa để nhìn theo bóng lưng Kaine rời đi
            if (uraniaTransform != null)
            {
                Vector3 lookDir = transform.position - uraniaTransform.position;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.01f)
                {
                    uraniaTransform.rotation = Quaternion.LookRotation(lookDir);
                }
            }

            // 4. Kích hoạt sự kiện người chơi rời đi
            onPlayerLeaving?.Invoke();

            // 5. Khóa cửa vĩnh viễn - Point of No Return
            LockRoomPermanently();
        }

        /// <summary>
        /// Khóa chặt cửa phòng, ngăn Kaine quay ngược trở lại.
        /// </summary>
        private void LockRoomPermanently()
        {
            // Bật collider chặn cửa để Kaine không thể bước lại vào phòng
            if (doorBlockerCollider != null)
            {
                doorBlockerCollider.enabled = true;
            }

            // Vô hiệu hóa trigger warp vào phòng (nếu có)
            if (entryWarpTrigger != null)
            {
                entryWarpTrigger.enabled = false;
            }

            // Gọi sự kiện khóa cửa (có thể hook tiếng sập cửa, tiếng thở dài của Urania, bầy quái vật xuất hiện ngoài sảnh)
            onDoorLockedPermanently?.Invoke();
            Debug.Log("[UraniaRoomExitWarningTrigger] Kaine đã bước ra ngoài thám hiểm. Cửa phòng đã khóa vĩnh viễn, không thể quay lại!", this);
        }

        private bool IsPlayer(Collider col)
        {
            if (col.CompareTag(playerTag)) return true;
            if (col.transform.root.CompareTag(playerTag)) return true;
            return false;
        }

        private void AutoFindReferences()
        {
            if (uraniaTransform == null)
            {
                GameObject uraniaObj = GameObject.Find("Urania Variant");
                if (uraniaObj == null) uraniaObj = GameObject.Find("Urania");

                if (uraniaObj != null)
                {
                    uraniaTransform = uraniaObj.transform;
                    if (uraniaPatrol == null) uraniaPatrol = uraniaObj.GetComponent<UraniaRoomPatrol>();
                    if (uraniaStateAnimation == null) uraniaStateAnimation = uraniaObj.GetComponentInChildren<NPCStateAnimation>();
                }
            }

            if (entryWarpTrigger == null)
            {
                entryWarpTrigger = FindObjectOfType<UraniaRoomWarpTrigger>();
            }
        }
    }
}
