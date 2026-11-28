using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Script riêng cho Pangea xử lý nhiệm vụ sửa thang máy:
    /// - Kiểm tra 3 linh kiện (key_1, key_2, key_3) trong túi đồ.
    /// - Quản lý cờ nhận nhiệm vụ và trạng thái sửa bảng điện thang máy.
    /// </summary>
    public class PangeaElevatorHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private NPCCompanionHandler companionHandler;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private Animator animator;

        [Header("Elevator Repair Settings")]
        [Tooltip("Thời gian Pangea thao tác kỹ thuật sửa bảng điện (giây)")]
        [SerializeField] private float repairDuration = 12.0f;
        [SerializeField] private float repairWalkSpeed = 2.5f;

        public static bool IsRepairQuestAccepted =>
            TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_quest_accepted") ?? false;
        public static bool IsElevatorBrokenFound =>
            TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_broken_found") ?? false;

        public bool IsRepairingElevator { get; private set; } = false;

        private Coroutine repairCoroutine;

        private void Awake()
        {
            if (companionHandler == null)
                companionHandler = GetComponent<NPCCompanionHandler>();
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        /// <summary>
        /// Tìm kiếm Inventory của người chơi an toàn trong scene (hỗ trợ cả TER.Items.Inventory và TER.TDKHOA.Items.Inventory).
        /// </summary>
        public static TER.Items.Inventory FindPlayerInventory()
        {
            var khoaInv = FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();
            if (khoaInv != null) return khoaInv;

            var baseInv = FindFirstObjectByType<TER.Items.Inventory>();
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
        /// Kiểm tra xem người chơi đã gom đủ cả 3 linh kiện thang máy chưa.
        /// </summary>
        public bool HasAllElevatorParts(TER.Items.Inventory inventory = null)
        {
            if (inventory == null)
                inventory = FindPlayerInventory();

            if (inventory == null || inventory.Items == null) return false;

            return GetElevatorPartsCount(inventory) >= 3;
        }

        /// <summary>
        /// Đếm số linh kiện thang máy hiện có trong túi đồ (0..3).
        /// </summary>
        public int GetElevatorPartsCount(TER.Items.Inventory inventory = null)
        {
            if (inventory == null)
                inventory = FindPlayerInventory();

            if (inventory == null || inventory.Items == null) return 0;

            bool hasPart1 = false;
            bool hasPart2 = false;
            bool hasPart3 = false;

            foreach (var item in inventory.Items)
            {
                if (item == null) continue;
                string id = item.Id ?? string.Empty;
                string itemName = item.name ?? string.Empty;
                string display = item.DisplayName ?? string.Empty;

                if (!hasPart1 && IsPartMatch(id, itemName, display, 1)) hasPart1 = true;
                if (!hasPart2 && IsPartMatch(id, itemName, display, 2)) hasPart2 = true;
                if (!hasPart3 && IsPartMatch(id, itemName, display, 3)) hasPart3 = true;
            }

            int foundCount = 0;
            if (hasPart1) foundCount++;
            if (hasPart2) foundCount++;
            if (hasPart3) foundCount++;

            return foundCount;
        }

        private static bool IsPartMatch(string id, string itemName, string display, int partNumber)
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
                    string.Equals(itemName, cand, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(display, cand, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tiêu thụ (xóa) cả 3 linh kiện thang máy khỏi túi đồ khi giao cho Pangea.
        /// </summary>
        public void ConsumeAllElevatorParts(TER.Items.Inventory inventory = null)
        {
            if (inventory == null)
                inventory = FindPlayerInventory();

            if (inventory == null || inventory.Items == null) return;

            bool removed1 = false;
            bool removed2 = false;
            bool removed3 = false;

            for (int i = inventory.Items.Count - 1; i >= 0; i--)
            {
                var item = inventory.Items[i];
                if (item == null) continue;

                string id = item.Id ?? string.Empty;
                string itemName = item.name ?? string.Empty;
                string display = item.DisplayName ?? string.Empty;

                if (!removed1 && IsPartMatch(id, itemName, display, 1))
                {
                    inventory.Remove(item);
                    removed1 = true;
                }
                else if (!removed2 && IsPartMatch(id, itemName, display, 2))
                {
                    inventory.Remove(item);
                    removed2 = true;
                }
                else if (!removed3 && IsPartMatch(id, itemName, display, 3))
                {
                    inventory.Remove(item);
                    removed3 = true;
                }
            }
        }

        /// <summary>
        /// Người chơi nhận nhiệm vụ sửa thang máy từ Pangea.
        /// </summary>
        public void AcceptRepairQuest()
        {
            TER.Flags.GameFlagStore.FindActiveStore()?.Set("elevator_quest_accepted");
            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("elevator_quest_accepted");
            Debug.Log("[PANGEA ELEVATOR] Đã nhận nhiệm vụ sửa thang máy.");
        }

        public void StartElevatorRepair(Transform repairStandPoint, Action onComplete)
        {
            StartElevatorRepair(repairStandPoint, null, repairDuration, onComplete);
        }

        public void StartElevatorRepair(Transform standPoint, Transform lookAtTarget, float duration, Action onComplete)
        {
            if (companionHandler != null)
                companionHandler.StopCompanionFollow();

            IsRepairingElevator = true;

            if (repairCoroutine != null)
                StopCoroutine(repairCoroutine);

            repairCoroutine = StartCoroutine(RepairElevatorRoutine(standPoint, lookAtTarget, duration, onComplete));
        }

        private IEnumerator RepairElevatorRoutine(Transform standPoint, Transform lookAtTarget, float duration, Action onComplete)
        {
            float targetDuration = duration > 0f ? duration : repairDuration;

            if (standPoint != null)
            {
                if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.speed = repairWalkSpeed * 1.25f;
                    agent.stoppingDistance = 0.15f;
                    agent.SetDestination(standPoint.position);

                    while (!agent.pathPending && agent.remainingDistance > 0.25f)
                    {
                        yield return null;
                    }
                }

                transform.position = standPoint.position;
            }

            if (lookAtTarget != null)
            {
                Vector3 lookDir = lookAtTarget.position - transform.position;
                lookDir.y = 0f;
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

            if (animator != null)
            {
                foreach (var param in animator.parameters)
                {
                    if (param.name == "IsRepairing") animator.SetBool("IsRepairing", true);
                    if (param.name == "Repair") animator.SetTrigger("Repair");
                }
            }

            Debug.Log($"[PANGEA ELEVATOR] Pangea đang tiến hành sửa bảng điện thang máy ({targetDuration}s)...");
            yield return new WaitForSeconds(targetDuration);

            if (animator != null)
            {
                foreach (var param in animator.parameters)
                {
                    if (param.name == "IsRepairing") animator.SetBool("IsRepairing", false);
                }
            }

            IsRepairingElevator = false;
            Debug.Log("<color=#33FF33>[PANGEA ELEVATOR]</color> Sửa thang máy hoàn tất!");

            onComplete?.Invoke();
        }

        /// <summary>
        /// Cho Pangea đi bộ tới điểm chỉ định (ví dụ quay về điểm chờ sau khi sửa xong thang máy).
        /// </summary>
        public void WalkToPoint(Transform destination)
        {
            if (destination == null) return;

            if (companionHandler != null)
                companionHandler.StopCompanionFollow();

            StartCoroutine(WalkToPointRoutine(destination));
        }

        private IEnumerator WalkToPointRoutine(Transform destination)
        {
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.speed = repairWalkSpeed;
                agent.stoppingDistance = 0.15f;
                agent.SetDestination(destination.position);

                while (agent.isActiveAndEnabled && agent.isOnNavMesh &&
                       (agent.pathPending || agent.remainingDistance > 0.25f))
                {
                    yield return null;
                }

                if (agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
            }
            else
            {
                transform.position = destination.position;
            }

            transform.rotation = destination.rotation;
        }
    }
}
