using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TER.Doors;
using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Trigger zone (BoxCollider) tự động mở và đóng các cánh cửa (như Door.001, Door.002)
    /// khi Urania (hoặc người chơi) bước vào và bước ra khỏi khu vực cửa phòng nhỏ.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class UraniaAutoDoorTrigger : MonoBehaviour
    {
        [Header("Doors to Control")]
        [Tooltip("Kéo Door.001, Door.002 hoặc WoodDoor vào đây. Hỗ trợ 1 hoặc nhiều cửa cùng lúc.")]
        [SerializeField] private GameObject[] doors;

        [Header("Trigger Filters")]
        [Tooltip("Mở cửa khi Urania bước vào")]
        [SerializeField] private bool triggerByUrania = true;

        [Tooltip("Mở cửa khi người chơi (Kane) bước vào. Mặc định tắt để phòng nhỏ bị khóa cho đến khi được mở.")]
        [SerializeField] private bool triggerByPlayer = false;

        [Header("Timing")]
        [Tooltip("Thời gian trễ (giây) trước khi đóng cửa sau khi tất cả đã rời khỏi trigger")]
        [SerializeField, Min(0f)] private float closeDelay = 0.5f;

        [Tooltip("Thời gian mở/đóng cửa (nếu tự xoay Transform)")]
        [SerializeField, Min(0.1f)] private float transitionDuration = 0.8f;

        [Header("Transform Rotation Fallback (Nếu không có DoorInteractable)")]
        [Tooltip("Góc xoay khi mở (độ). Thường là 90 hoặc -90 tùy hướng lề cửa.")]
        [SerializeField] private float openAngle = 90f;

        [Tooltip("Trục xoay trong hệ tọa độ cục bộ (local). Thường là Z cho model FBX hoặc Y.")]
        [SerializeField] private Vector3 rotationAxis = new Vector3(0f, 0f, 1f);

        [Header("Audio (Tùy chọn)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip openSound;
        [SerializeField] private AudioClip closeSound;

        // Trạng thái cửa
        public bool IsOpen { get; private set; } = false;

        // Quản lý các đối tượng đang trong trigger
        private readonly HashSet<Collider> occupants = new HashSet<Collider>();
        private Coroutine closeDelayCoroutine;

        // Caching cho fallback rotation
        private class DoorData
        {
            public GameObject rootObject;
            public DoorInteractable doorInteractable;
            public Transform rotatingTransform;
            public Quaternion closedRotation;
            public Quaternion openRotation;
            public Collider doorCollider;
            public NavMeshObstacle navObstacle;
            public Coroutine activeCoroutine;
        }

        private readonly List<DoorData> doorDataList = new List<DoorData>();

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            // Tự động tìm Door.001 và Door.002 nếu chưa gán
            AutoFindDoorsIfEmpty();
        }

        private void Awake()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
            }

            AutoFindDoorsIfEmpty();
            InitializeDoors();
        }

        private void AutoFindDoorsIfEmpty()
        {
            if (doors != null && doors.Length > 0 && doors[0] != null) return;

            var foundDoors = new List<GameObject>();
            GameObject d1 = GameObject.Find("Door.001");
            if (d1 != null) foundDoors.Add(d1);

            GameObject d2 = GameObject.Find("Door.002");
            if (d2 != null) foundDoors.Add(d2);

            if (foundDoors.Count > 0)
            {
                doors = foundDoors.ToArray();
            }
        }

        private void InitializeDoors()
        {
            doorDataList.Clear();
            if (doors == null || doors.Length == 0) return;

            foreach (var doorObj in doors)
            {
                if (doorObj == null) continue;

                var data = new DoorData
                {
                    rootObject = doorObj,
                    doorInteractable = doorObj.GetComponentInChildren<DoorInteractable>()
                };

                // Nếu có DoorInteractable của dự án, ưu tiên dùng
                if (data.doorInteractable == null)
                {
                    // Fallback: tự xoay Transform nếu không có DoorInteractable
                    Transform rotatingTr = doorObj.transform.Find("WoodDoor") ??
                                           doorObj.transform.Find("WoodDoor.001") ??
                                           doorObj.transform.Find("WoodDoor.002");

                    data.rotatingTransform = rotatingTr != null ? rotatingTr : doorObj.transform;
                    data.closedRotation = data.rotatingTransform.localRotation;
                    data.openRotation = data.closedRotation * Quaternion.Euler(rotationAxis.normalized * openAngle);
                    data.doorCollider = data.rotatingTransform.GetComponent<Collider>() ?? doorObj.GetComponent<Collider>();
                    data.navObstacle = data.rotatingTransform.GetComponent<NavMeshObstacle>() ?? doorObj.GetComponent<NavMeshObstacle>();
                }
                else
                {
                    // Nếu có DoorInteractable, lấy thêm collider / obstacle nếu cần
                    data.doorCollider = data.doorInteractable.GetComponent<Collider>();
                    data.navObstacle = data.doorInteractable.GetComponent<NavMeshObstacle>();
                }

                doorDataList.Add(data);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsValidOccupant(other)) return;

            occupants.Add(other);

            if (closeDelayCoroutine != null)
            {
                StopCoroutine(closeDelayCoroutine);
                closeDelayCoroutine = null;
            }

            if (!IsOpen)
            {
                OpenDoors();
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (occupants.Contains(other))
            {
                occupants.Remove(other);
            }

            // Dọn dẹp các collider đã bị null hoặc disable
            occupants.RemoveWhere(c => c == null || !c.gameObject.activeInHierarchy);

            if (occupants.Count == 0 && IsOpen)
            {
                if (closeDelay > 0f)
                {
                    if (closeDelayCoroutine != null) StopCoroutine(closeDelayCoroutine);
                    closeDelayCoroutine = StartCoroutine(CloseWithDelayRoutine());
                }
                else
                {
                    CloseDoors();
                }
            }
        }

        private IEnumerator CloseWithDelayRoutine()
        {
            yield return new WaitForSeconds(closeDelay);
            if (occupants.Count == 0 && IsOpen)
            {
                CloseDoors();
            }
            closeDelayCoroutine = null;
        }

        public void OpenDoors()
        {
            IsOpen = true;

            if (audioSource != null && openSound != null)
            {
                audioSource.PlayOneShot(openSound);
            }

            foreach (var data in doorDataList)
            {
                if (data == null) continue;

                if (data.doorInteractable != null)
                {
                    data.doorInteractable.AutoUnlockAndOpen();
                }
                else if (data.rotatingTransform != null)
                {
                    if (data.doorCollider != null) data.doorCollider.enabled = false;
                    if (data.navObstacle != null) data.navObstacle.carving = false;

                    if (data.activeCoroutine != null) StopCoroutine(data.activeCoroutine);
                    data.activeCoroutine = StartCoroutine(AnimateDoorRotation(data.rotatingTransform, data.openRotation));
                }
            }
        }

        public void CloseDoors()
        {
            IsOpen = false;

            if (audioSource != null && closeSound != null)
            {
                audioSource.PlayOneShot(closeSound);
            }

            foreach (var data in doorDataList)
            {
                if (data == null) continue;

                if (data.doorInteractable != null)
                {
                    data.doorInteractable.AutoCloseAndLock();
                }
                else if (data.rotatingTransform != null)
                {
                    if (data.doorCollider != null) data.doorCollider.enabled = true;
                    if (data.navObstacle != null) data.navObstacle.carving = true;

                    if (data.activeCoroutine != null) StopCoroutine(data.activeCoroutine);
                    data.activeCoroutine = StartCoroutine(AnimateDoorRotation(data.rotatingTransform, data.closedRotation));
                }
            }
        }

        public void EnableTriggerByPlayer()
        {
            triggerByPlayer = true;
        }

        public void SetTriggerByPlayer(bool enable)
        {
            triggerByPlayer = enable;
        }

        private IEnumerator AnimateDoorRotation(Transform targetTr, Quaternion targetRot)
        {
            Quaternion startRot = targetTr.localRotation;
            float elapsed = 0f;
            float duration = Mathf.Max(0.01f, transitionDuration);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);
                targetTr.localRotation = Quaternion.Slerp(startRot, targetRot, smoothT);
                yield return null;
            }

            targetTr.localRotation = targetRot;
        }

        private bool IsValidOccupant(Collider other)
        {
            if (other == null) return false;

            // Kiểm tra Urania
            if (triggerByUrania)
            {
                if (other.GetComponentInParent<UraniaRoomPatrol>() != null ||
                    other.GetComponentInParent<NPCMovement>() != null ||
                    other.name.Contains("Urania") ||
                    (other.transform.root != null && other.transform.root.name.Contains("Urania")))
                {
                    return true;
                }
            }

            // Kiểm tra Player
            if (triggerByPlayer)
            {
                if (other.CompareTag("Player") ||
                    other.GetComponentInParent<PlayerInteractor>() != null ||
                    other.GetComponentInParent<PlayerInputReader>() != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void OnDrawGizmos()
        {
            Collider col = GetComponent<Collider>();
            if (col == null) return;

            // Vẽ Trigger Box
            Gizmos.color = IsOpen ? new Color(0f, 1f, 0.4f, 0.25f) : new Color(1f, 0.9f, 0.1f, 0.25f);

            if (col is BoxCollider box)
            {
                Matrix4x4 oldMatrix = Gizmos.matrix;
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawCube(box.center, box.size);
                Gizmos.color = IsOpen ? Color.green : Color.yellow;
                Gizmos.DrawWireCube(box.center, box.size);
                Gizmos.matrix = oldMatrix;
            }

            // Vẽ đường nối tới các cánh cửa đang quản lý
            if (doors != null)
            {
                Gizmos.color = Color.cyan;
                foreach (var d in doors)
                {
                    if (d != null)
                    {
                        Gizmos.DrawLine(transform.position, d.transform.position);
                    }
                }
            }
        }
    }
}

