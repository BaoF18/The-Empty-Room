using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Component quản lý Chế độ Đồng hành (Companion), kiểm tra linh kiện,
    /// Anti-Stuck Teleport và Animation sửa thang máy.
    /// Gắn trên GameObject NPC Pangea.
    /// </summary>
    public class PangeaCompanionHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private PangeaTraderController controller;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private Animator animator;

        [Header("Elevator Parts Configuration")]
        [Tooltip("Danh sách 3 Item ID hoặc Tên vật phẩm linh kiện thang máy cần thu thập")]
        [SerializeField] private string[] elevatorPartItemIds = new string[] { "Elevator_Part_1", "Elevator_Part_2", "Elevator_Part_3" };

        [Header("Companion Movement Settings")]
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float followDistance = 2.5f;

        [Header("Anti-Stuck Settings (Chống kẹt góc)")]
        [Tooltip("Khoảng cách người chơi đi xa để bắt đầu tính thời gian kẹt (mét)")]
        [SerializeField] private float stuckDistanceThreshold = 6.0f;
        [Tooltip("Thời gian kẹt liên tục tối đa trước khi tự động teleport (giây)")]
        [SerializeField] private float maxStuckDuration = 4.0f;

        [Header("Elevator Repair Settings")]
        [Tooltip("Thời gian Pangea thao tác kỹ thuật sửa bảng điện (giây)")]
        [SerializeField] private float repairDuration = 12.0f;

        // Trạng thái nhiệm vụ
        public static bool isElevatorBrokenFound = false; // Mốc 1: false, Mốc 2: true
        public static bool isRepairQuestAccepted = false; // Mốc 3: true
        public static bool IsRepairQuestAccepted => isRepairQuestAccepted || (TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_quest_accepted") ?? false);
        public static bool IsElevatorBrokenFound => isElevatorBrokenFound || (TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_broken_discovered") ?? false) || (TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_broken_found") ?? false);

        public bool IsCompanionFollowActive { get; private set; } = false;
        public bool IsRepairingElevator { get; private set; } = false;

        private Transform playerTransform;
        private Vector3 lastPangeaPosition;
        private float stuckTimer = 0f;
        private Coroutine repairCoroutine;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int RepairTriggerHash = Animator.StringToHash("Repair");

        public string[] RequiredPartIds => elevatorPartItemIds;

        /// <summary>
        /// Tìm kiếm Inventory của người chơi an toàn trong scene (hỗ trợ cả TER.Items.Inventory và TER.TDKHOA.Items.Inventory)
        /// </summary>
        public static TER.Items.Inventory FindPlayerInventory()
        {
            var khoaInv = UnityEngine.Object.FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();
            if (khoaInv != null) return khoaInv;

            var baseInv = UnityEngine.Object.FindFirstObjectByType<TER.Items.Inventory>();
            if (baseInv != null) return baseInv;

            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                var inv = playerObj.GetComponent<TER.Items.Inventory>() ??
                          playerObj.GetComponentInChildren<TER.Items.Inventory>() ??
                          playerObj.GetComponentInParent<TER.Items.Inventory>();
                if (inv != null) return inv;
            }

            return null;
        }

        /// <summary>
        /// Kiểm tra xem người chơi đã gom đủ cả 3 linh kiện thang máy chưa
        /// </summary>
        public bool HasAllElevatorParts(TER.Items.Inventory inventory = null)
        {
            if (inventory == null)
            {
                inventory = FindPlayerInventory();
            }

            if (inventory == null || inventory.Items == null) return false;

            return GetElevatorPartsCount(inventory) >= 3;
        }

        /// <summary>
        /// Đếm số linh kiện thang máy hiện có trong túi đồ (0..3)
        /// Kiểm tra đúng ID: key_1/Elevator_Part_1, key_2/Elevator_Part_2, key_3/Elevator_Part_3
        /// </summary>
        public int GetElevatorPartsCount(TER.Items.Inventory inventory = null)
        {
            if (inventory == null)
            {
                inventory = FindPlayerInventory();
            }

            if (inventory == null || inventory.Items == null) return 0;

            bool hasPart1 = false;
            bool hasPart2 = false;
            bool hasPart3 = false;

            foreach (var item in inventory.Items)
            {
                if (item == null) continue;
                string id = item.Id ?? string.Empty;
                string name = item.name ?? string.Empty;
                string display = item.DisplayName ?? string.Empty;

                if (!hasPart1 && IsPartMatch(id, name, display, 1)) hasPart1 = true;
                if (!hasPart2 && IsPartMatch(id, name, display, 2)) hasPart2 = true;
                if (!hasPart3 && IsPartMatch(id, name, display, 3)) hasPart3 = true;
            }

            int foundCount = 0;
            if (hasPart1) foundCount++;
            if (hasPart2) foundCount++;
            if (hasPart3) foundCount++;

            return foundCount;
        }

        private static bool IsPartMatch(string id, string name, string display, int partNumber)
        {
            string pStr = partNumber.ToString();
            string[] candidates = new string[]
            {
                $"key_{pStr}",
                $"Elevator_Part_{pStr}",
                $"ElevatorPart{pStr}",
                $"part_{pStr}",
                $"part{pStr}",
                $"button_{pStr}",
                $"button{pStr}"
            };

            foreach (var cand in candidates)
            {
                if (string.Equals(id, cand, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, cand, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(display, cand, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Mốc 3: Người chơi nhận nhiệm vụ sửa thang máy từ Pangea.
        /// Pangea kích hoạt định vị radar và TIẾP TỤC ĐỨNG ĐỢI tại phòng Trade.
        /// </summary>
        public void AcceptRepairQuest()
        {
            isRepairQuestAccepted = true;
            TER.Flags.GameFlagStore.FindActiveStore()?.Set("elevator_quest_accepted");
            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("elevator_quest_accepted");
            Debug.Log("[PANGEA COMPANION] Đã nhận nhiệm vụ sửa thang máy (Mốc 3). Pangea đứng chờ tại quầy.");
        }

        /// <summary>
        /// Mốc 4c: Người chơi đã gom đủ 3 linh kiện và quay lại phòng Trade đón Pangea.
        /// Pangea bắt đầu đi theo người chơi tới thang máy.
        /// </summary>
        public void StartCompanionFollow(Transform player)
        {
            if (player == null)
            {
                player = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            playerTransform = player;
            IsCompanionFollowActive = true;
            IsRepairingElevator = false;
            stuckTimer = 0f;
            lastPangeaPosition = transform.position;

            TER.Flags.GameFlagStore.FindActiveStore()?.Set("pangea_companion_started");
            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("pangea_companion_started");

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            // 1. Tạm tắt agent để đặt Transform an toàn lên NavMesh (thoát khỏi góc kẹt bàn quầy)
            if (agent != null)
            {
                agent.enabled = false;
            }

            // 2. Tìm điểm NavMesh hợp lệ trước quầy (gần vị trí Player vừa đứng tương tác)
            Vector3 targetSnapPos = transform.position;
            if (playerTransform != null)
            {
                targetSnapPos = playerTransform.position - (playerTransform.forward * 1.2f);
            }

            if (NavMesh.SamplePosition(targetSnapPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            {
                transform.position = hit.position;
            }
            else if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 5.0f, NavMesh.AllAreas))
            {
                transform.position = selfHit.position;
            }

            // 3. Kích hoạt lại agent trên NavMesh hợp lệ
            if (agent != null)
            {
                agent.enabled = true;

                if (agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.speed = walkSpeed;
                    agent.stoppingDistance = followDistance;
                    agent.updatePosition = true;
                    agent.updateRotation = true;

                    if (playerTransform != null)
                    {
                        agent.SetDestination(playerTransform.position);
                    }
                }
            }

            if (movement != null)
            {
                movement.StopMoving();
            }

            Debug.Log($"[PANGEA COMPANION] Pangea bắt đầu đi theo người chơi! IsOnNavMesh: {agent?.isOnNavMesh}");
        }

        public void StopCompanionFollow()
        {
            IsCompanionFollowActive = false;

            if (movement != null)
                movement.StopMoving();

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }

        /// <summary>
        /// Cập nhật hành vi Companion và theo dõi chống kẹt (Anti-Stuck)
        /// </summary>
        public void UpdateCompanionBehavior()
        {
            if (!IsCompanionFollowActive) return;

            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
                if (playerTransform == null) return;
            }

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            // Điều khiển NavMeshAgent đi theo người chơi
            if (agent != null)
            {
                if (!agent.enabled)
                {
                    agent.enabled = true;
                }

                if (!agent.isOnNavMesh)
                {
                    if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
                    {
                        agent.enabled = false;
                        transform.position = hit.position;
                        agent.enabled = true;
                    }
                }

                if (agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    float distToPlayer = Vector3.Distance(transform.position, playerTransform.position);
                    if (distToPlayer > followDistance)
                    {
                        agent.isStopped = false;
                        agent.speed = walkSpeed;
                        agent.stoppingDistance = followDistance;
                        agent.SetDestination(playerTransform.position);
                    }
                    else
                    {
                        agent.isStopped = true;
                    }

                    if (animator != null)
                    {
                        float currentSpeed = agent.velocity.magnitude;
                        animator.SetFloat(SpeedHash, currentSpeed);
                    }
                }
            }

            // KIỂM TRA CHỐNG KẸT (ANTI-STUCK)
            CheckAntiStuckLogic();
        }

        private void CheckAntiStuckLogic()
        {
            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
                if (playerTransform == null) return;
            }

            float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

            // 1. Nếu Player đã chạy quá xa (hơn 12m), ngay lập tức teleport Pangea theo sau
            if (distanceToPlayer >= 12.0f)
            {
                TeleportBehindPlayer();
                stuckTimer = 0f;
                lastPangeaPosition = transform.position;
                return;
            }

            // 2. Nếu Player đã đi xa khỏi Pangea và Pangea bị vướng cửa/góc bàn hoặc NavMesh đứt đoạn
            bool isPathBlocked = agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh &&
                                (agent.pathStatus == NavMeshPathStatus.PathPartial || agent.pathStatus == NavMeshPathStatus.PathInvalid);

            if (distanceToPlayer >= stuckDistanceThreshold || isPathBlocked)
            {
                float movedDist = Vector3.Distance(transform.position, lastPangeaPosition);
                if (movedDist < 0.25f || isPathBlocked)
                {
                    stuckTimer += Time.deltaTime;
                    if (stuckTimer >= maxStuckDuration)
                    {
                        TeleportBehindPlayer();
                        stuckTimer = 0f;
                    }
                }
                else
                {
                    stuckTimer = 0f;
                }
            }
            else
            {
                stuckTimer = 0f;
            }

            lastPangeaPosition = transform.position;
        }

        /// <summary>
        /// Dịch chuyển an toàn ngay sau lưng người chơi ngoài góc nhìn Camera
        /// </summary>
        private void TeleportBehindPlayer()
        {
            if (playerTransform == null) return;

            // Tính điểm cách người chơi 2.0m về phía sau
            Vector3 targetPos = playerTransform.position - (playerTransform.forward * 2.0f);

            // Tìm điểm hợp lệ trên NavMesh gần điểm đó
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            {
                if (agent != null)
                {
                    agent.enabled = false;
                    transform.position = hit.position;
                    agent.enabled = true;

                    if (agent.isOnNavMesh)
                    {
                        agent.isStopped = false;
                        agent.speed = walkSpeed;
                        agent.stoppingDistance = followDistance;
                        agent.SetDestination(playerTransform.position);
                    }
                }
                else
                {
                    transform.position = hit.position;
                }

                transform.rotation = playerTransform.rotation;
                Debug.Log($"<color=#33FF33>[PANGEA COMPANION]</color> Đã kích hoạt Anti-Stuck: Teleport Pangea tới vị trí an toàn sau lưng Player!");
            }
        }

        /// <summary>
        /// Mốc 5: Bắt đầu thao tác sửa chữa thang máy tại bảng điện
        /// </summary>
        public void StartElevatorRepair(Transform repairStandPoint, Action onComplete)
        {
            StartElevatorRepair(repairStandPoint, null, repairDuration, onComplete);
        }

        public void StartElevatorRepair(Transform standPoint, Transform lookAtTarget, float duration, Action onComplete)
        {
            StopCompanionFollow();
            IsRepairingElevator = true;

            if (repairCoroutine != null)
                StopCoroutine(repairCoroutine);

            repairCoroutine = StartCoroutine(RepairElevatorRoutine(standPoint, lookAtTarget, duration, onComplete));
        }

        private IEnumerator RepairElevatorRoutine(Transform standPoint, Transform lookAtTarget, float duration, Action onComplete)
        {
            float targetDuration = duration > 0f ? duration : repairDuration;

            // 1. Chạy tới điểm đặt chân
            if (standPoint != null)
            {
                if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.speed = walkSpeed * 1.25f; // Chạy nhanh tới vị trí sửa
                    agent.stoppingDistance = 0.15f;
                    agent.SetDestination(standPoint.position);

                    while (!agent.pathPending && agent.remainingDistance > 0.25f)
                    {
                        yield return null;
                    }
                }

                transform.position = standPoint.position;
            }

            // 2. Xoay góc mặt Pangea nhìn thẳng vào bảng điện
            if (lookAtTarget != null)
            {
                Vector3 lookDir = lookAtTarget.position - transform.position;
                lookDir.y = 0; // Giữ thăng bằng mặt phẳng ngang
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(lookDir);
                    float rotTimer = 0f;
                    while (rotTimer < 0.35f)
                    {
                        rotTimer += Time.deltaTime;
                        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotTimer / 0.35f);
                        yield return null;
                    }
                    transform.rotation = targetRot;
                }
            }
            else if (standPoint != null)
            {
                transform.rotation = standPoint.rotation;
            }

            // 3. Chạy animation sửa chữa (Hỗ trợ cả Bool IsRepairing và Trigger Repair)
            if (animator != null)
            {
                foreach (var param in animator.parameters)
                {
                    if (param.name == "IsRepairing") animator.SetBool("IsRepairing", true);
                    if (param.name == "Repair") animator.SetTrigger("Repair");
                }
            }

            Debug.Log($"[PANGEA COMPANION] Pangea đang tiến hành sửa bảng điện thang máy ({targetDuration}s)...");

            // 4. Đếm ngược thời gian sửa
            yield return new WaitForSeconds(targetDuration);

            // 5. Dừng animation sửa, quay về Idle
            if (animator != null)
            {
                foreach (var param in animator.parameters)
                {
                    if (param.name == "IsRepairing") animator.SetBool("IsRepairing", false);
                }
            }

            IsRepairingElevator = false;
            Debug.Log("<color=#33FF33>[PANGEA COMPANION]</color> Sửa thang máy hoàn tất!");

            onComplete?.Invoke();
        }
    }
}
