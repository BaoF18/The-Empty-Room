using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Trigger kích hoạt dịch chuyển (Warp) Urania vào phòng UraniaRoom theo cốt truyện.
    /// Gắn script này lên một GameObject có BoxCollider (IsTrigger = true) đặt tại cửa phòng hoặc điểm kích hoạt cốt truyện.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class UraniaRoomWarpTrigger : MonoBehaviour
    {
        [Header("Urania References")]
        [Tooltip("NavMeshAgent của Urania. Nếu để trống, script sẽ tự động tìm trong scene theo tên 'Urania Variant'.")]
        [SerializeField] private NavMeshAgent uraniaAgent;
        [Tooltip("Script NPCMovement của Urania (nếu có) để reset trạng thái di chuyển.")]
        [SerializeField] private NPCMovement uraniaMovement;
        [Tooltip("Script tuần tra trong phòng của Urania (tự động bật sau khi warp).")]
        [SerializeField] private UraniaRoomPatrol uraniaPatrol;

        [Header("Destination & Room Settings")]
        [Tooltip("Vị trí trong phòng mà Urania sẽ xuất hiện (Transform của Urania_SpawnPoint).")]
        [SerializeField] private Transform spawnPointInsideRoom;
        [Tooltip("GameObject UraniaRoom trong scene (tự động kích hoạt SetActive(true) nếu phòng đang bị tắt).")]
        [SerializeField] private GameObject uraniaRoomObject;

        [Header("Trigger Conditions")]
        [Tooltip("Tag của người chơi kích hoạt trigger.")]
        [SerializeField] private string playerTag = "Player";
        [Tooltip("Chỉ kích hoạt một lần duy nhất theo cốt truyện.")]
        [SerializeField] private bool triggerOnce = true;
        [Tooltip("Độ trễ (giây) trước khi thực hiện warp (để người chơi bước hẳn vào phòng hoặc sau cutscene).")]
        [SerializeField, Min(0f)] private float warpDelay = 0.2f;

        [Header("Events")]
        [Tooltip("Sự kiện gọi ngay khi Warp Urania thành công (ví dụ: đóng cửa phòng, mở đèn, đổi nhạc, v.v.).")]
        [SerializeField] private UnityEvent onUraniaWarped = new UnityEvent();

        private bool hasTriggered = false;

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
            AutoFindReferences();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnce) return;

            // Kiểm tra đối tượng va chạm có phải người chơi không
            if (!IsPlayer(other)) return;

            if (triggerOnce)
            {
                hasTriggered = true;
            }

            StartCoroutine(ExecuteWarpRoutine());
        }

        private IEnumerator ExecuteWarpRoutine()
        {
            if (warpDelay > 0f)
            {
                yield return new WaitForSeconds(warpDelay);
            }

            WarpUraniaToRoom();
        }

        /// <summary>
        /// Thực hiện dịch chuyển Urania vào phòng an toàn trên NavMesh.
        /// Có thể gọi trực tiếp từ UnityEvent hoặc Dialogue Node/Signal.
        /// </summary>
        [ContextMenu("Warp Urania Now")]
        public void WarpUraniaToRoom()
        {
            AutoFindReferences();

            if (uraniaAgent == null)
            {
                Debug.LogWarning("[UraniaRoomWarpTrigger] Không tìm thấy NavMeshAgent của Urania!", this);
                return;
            }

            if (spawnPointInsideRoom == null)
            {
                Debug.LogWarning("[UraniaRoomWarpTrigger] Chưa gán spawnPointInsideRoom (vị trí spawn trong phòng)!", this);
                return;
            }

            // 1. Kích hoạt phòng nếu phòng đang bị tắt (Active = false)
            if (uraniaRoomObject != null && !uraniaRoomObject.activeSelf)
            {
                uraniaRoomObject.SetActive(true);
            }

            // 2. Dừng mọi di chuyển cũ của Urania
            if (uraniaMovement != null)
            {
                uraniaMovement.StopMoving();
            }

            // 3. Tìm tọa độ hợp lệ trên NavMesh tại điểm spawn
            Vector3 targetPosition = spawnPointInsideRoom.position;
            if (NavMesh.SamplePosition(spawnPointInsideRoom.position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                targetPosition = hit.position;
            }
            else
            {
                Debug.LogWarning($"[UraniaRoomWarpTrigger] Vị trí {spawnPointInsideRoom.name} không nằm trên NavMesh, sử dụng vị trí gốc.", this);
            }

            // 4. Warp Agent vào phòng
            uraniaAgent.Warp(targetPosition);
            uraniaAgent.transform.rotation = spawnPointInsideRoom.rotation;
            uraniaAgent.ResetPath();

            // 5. Bật cơ chế đi tuần / tương tác phòng nếu có
            if (uraniaPatrol != null)
            {
                uraniaPatrol.StartPatrol();
            }

            // 6. Phát sự kiện
            onUraniaWarped?.Invoke();
            Debug.Log($"[UraniaRoomWarpTrigger] Đã Warp Urania thành công vào phòng tại: {targetPosition}", this);
        }

        private bool IsPlayer(Collider col)
        {
            if (col.CompareTag(playerTag)) return true;
            if (col.transform.root.CompareTag(playerTag)) return true;
            if (col.GetComponentInParent<CharacterController>() != null) return true;
            return false;
        }

        private void AutoFindReferences()
        {
            // 1. Tự tìm Urania
            if (uraniaAgent == null)
            {
                GameObject uraniaObj = GameObject.Find("Urania Variant");
                if (uraniaObj == null) uraniaObj = GameObject.Find("Urania");

                if (uraniaObj != null)
                {
                    uraniaAgent = uraniaObj.GetComponent<NavMeshAgent>();
                    if (uraniaMovement == null) uraniaMovement = uraniaObj.GetComponentInChildren<NPCMovement>();
                    if (uraniaPatrol == null) uraniaPatrol = uraniaObj.GetComponentInChildren<UraniaRoomPatrol>();
                }
            }

            // 2. Tự tìm UraniaRoom (kể cả khi phòng đang tắt Active = false)
            if (uraniaRoomObject == null)
            {
                uraniaRoomObject = GameObject.Find("UraniaRoom");
                if (uraniaRoomObject == null)
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    if (scene.isLoaded)
                    {
                        foreach (var root in scene.GetRootGameObjects())
                        {
                            if (root.name == "UraniaRoom")
                            {
                                uraniaRoomObject = root;
                                break;
                            }
                            Transform[] children = root.GetComponentsInChildren<Transform>(true);
                            foreach (var child in children)
                            {
                                if (child.name == "UraniaRoom")
                                {
                                    uraniaRoomObject = child.gameObject;
                                    break;
                                }
                            }
                            if (uraniaRoomObject != null) break;
                        }
                    }
                }
            }

            // 3. Tự tìm điểm Spawn trong phòng nếu chưa gán
            if (spawnPointInsideRoom == null && uraniaRoomObject != null)
            {
                Transform[] roomChildren = uraniaRoomObject.GetComponentsInChildren<Transform>(true);
                // Ưu tiên tìm Urania_SpawnPoint
                foreach (var t in roomChildren)
                {
                    if (t.name == "Urania_SpawnPoint")
                    {
                        spawnPointInsideRoom = t;
                        break;
                    }
                }

                // Nếu không có Urania_SpawnPoint thì lấy luôn điểm WP đầu tiên trong PatrolWaypoints (ví dụ: WP_Table)
                if (spawnPointInsideRoom == null)
                {
                    foreach (var t in roomChildren)
                    {
                        if (t.name.StartsWith("WP_"))
                        {
                            spawnPointInsideRoom = t;
                            break;
                        }
                    }
                }
            }
        }
    }
}

