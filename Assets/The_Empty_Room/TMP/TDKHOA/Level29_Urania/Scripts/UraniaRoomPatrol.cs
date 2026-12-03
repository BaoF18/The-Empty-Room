using UnityEngine;
using UnityEngine.AI;
using TER.TDKHOA.NPC;
using TER.Player.Core;

namespace TER.TDKHOA.Level29_Urania
{
    public enum PatrolOrder
    {
        Sequential,
        Random
    }

    /// <summary>
    /// Cấu hình chi tiết cho từng điểm tuần tra:
    /// Cho phép thiết lập riêng thời gian chờ và danh sách animation ngẫu nhiên cho mỗi điểm.
    /// </summary>
    [System.Serializable]
    public class PatrolTargetItem
    {
        [Tooltip("Đồ vật hoặc vị trí muốn Urania ghé thăm")]
        public Transform target;

        [Tooltip("Thời gian đứng quan sát/tương tác tại điểm này (giây)")]
        [Min(0.5f)]
        public float waitTime = 3f;

        [Tooltip("Danh sách tên Animation State có thể phát khi dừng tại điểm này (nếu có nhiều hơn 1, Urania sẽ chọn ngẫu nhiên 1 animation). Ví dụ: Sad, Happy, Angry, Talking1...")]
        public string[] animationStates;
    }

    /// <summary>
    /// Điều phối Urania đi tuần giữa các điểm / đồ vật trong phòng:
    /// - Script được tối giản hóa, chỉ làm đúng nhiệm vụ điều phối (Patrol Coordinator).
    /// - Tận dụng NPCMovement có sẵn để tự động xử lý: tìm đường NavMesh, né vật cản, và các animation StartWalking, StopWalking, Idle.
    /// - Tận dụng NPCStateAnimation có sẵn nếu cần đổi cảm xúc.
    /// </summary>
    public class UraniaRoomPatrol : MonoBehaviour
    {
        [Header("Targets (Đồ vật, Thời gian chờ & Animation)")]
        [Tooltip("Danh sách các điểm tuần tra: mỗi điểm có món đồ, thời gian chờ và danh sách animation riêng")]
        public PatrolTargetItem[] targets;

        [Header("Settings")]
        [Tooltip("Thứ tự điều tra: Tuần tự (Sequential) hoặc Ngẫu nhiên (Random)")]
        public PatrolOrder patrolOrder = PatrolOrder.Sequential;

        [Tooltip("Khoảng cách dừng trước đồ vật (mét) để Urania đứng ngắm, không đâm sầm vào vật")]
        [Range(0.5f, 5f)]
        public float interactDistance = 1.5f;

        [Tooltip("Tự động quay mặt nhìn về phía món đồ khi đã tới nơi")]
        public bool faceTarget = true;

        [Header("Patrol Flow")]
        [Tooltip("Bắt đầu đi tuần ngay khi vừa vào game. Nếu tắt (false), Urania sẽ đứng chờ cho đến khi gọi StartPatrol() (ví dụ: sau khi kết thúc cuộc trò chuyện với Player).")]
        public bool autoStartOnPlay = false;

        [Header("Core NPC Components")]
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;

        // Tương thích ngược
        public PatrolTargetItem[] patrolTargets { get => targets; set => targets = value; }
        public PatrolOrder patrolMode { get => patrolOrder; set => patrolOrder = value; }

        private NavMeshAgent agent;
        private Transform currentTarget;
        private int currentIndex = -1;
        private float waitTimer = 0f;
        private float currentWaitDuration = 3f;
        private float moveStartTime = 0f;
        private bool isWaiting = false;
        private bool isPatrolling = false;
        private bool isPatrolLocked = false;
        private bool wasInteracting = false;

        public bool IsPatrolling => isPatrolling;
        public bool IsPatrolLocked => isPatrolLocked;

        // Quản lý animation tại điểm dừng
        private string currentPlayingState = "";
        private bool hasCustomAnimation = false;
        private bool hasReturnedToIdle = false;

        private void Awake()
        {
            if (movement == null) movement = GetComponent<NPCMovement>() ?? GetComponentInParent<NPCMovement>();
            if (stateAnimation == null) stateAnimation = GetComponent<NPCStateAnimation>() ?? GetComponentInChildren<NPCStateAnimation>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
            agent = GetComponent<NavMeshAgent>() ?? GetComponentInParent<NavMeshAgent>();
            isPatrolling = false;
            wasInteracting = false;
        }

        private void Start()
        {
            if (autoStartOnPlay)
            {
                StartPatrol();
            }
            else
            {
                isPatrolling = false;
                PlayIdle();
            }
        }

        private void Update()
        {
            // Kiểm tra trạng thái tương tác với Player (đang mở hội thoại)
            bool isInteracting = IsInteractingWithPlayer();

            if (isInteracting)
            {
                if (!wasInteracting)
                {
                    wasInteracting = true;

                    // Người chơi vừa bắt đầu tương tác -> Đứng yên tuyệt đối
                    if (agent != null && agent.isOnNavMesh)
                    {
                        agent.isStopped = true;
                        agent.ResetPath();
                        agent.velocity = Vector3.zero;
                    }
                    if (movement != null)
                    {
                        movement.StopMoving();
                    }
                    PlayIdle();
                }

                // Trong lúc đang tương tác: Đứng yên, không xử lý tuần tra hay xoay về đồ vật
                return;
            }
            else if (wasInteracting)
            {
                wasInteracting = false;

                // Người chơi vừa kết thúc hội thoại -> Tiếp tục đi tuần như thường!
                if (isPatrolling)
                {
                    ResumePatrol();
                    return;
                }
            }

            // Nếu chưa được kích hoạt đi tuần (chờ nói chuyện với Player) -> Giữ nguyên Idle, không tự ý đi
            if (!isPatrolling) return;
            if (!HasAnyValidTarget()) return;

            if (!isWaiting)
            {
                // Tránh kiểm tra ở 0.35s đầu tiên khi lệnh di chuyển vừa gửi
                if (Time.time - moveStartTime < 0.35f) return;

                // Kiểm tra khi nhân vật đã đến đích
                if (HasArrived())
                {
                    OnArrivedAtTarget();
                }
            }
            else
            {
                // Quay mặt nhìn về phía món đồ trong lúc đứng chờ
                if (faceTarget && currentTarget != null)
                {
                    Vector3 lookDir = currentTarget.position - transform.position;
                    lookDir.y = 0f;
                    if (lookDir.sqrMagnitude > 0.001f)
                    {
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 5f);
                    }
                }

                // Nếu đang phát animation không loop và clip đã chạy xong hết -> chuyển mượt về Idle
                if (hasCustomAnimation && !hasReturnedToIdle && animator != null && !animator.IsInTransition(0))
                {
                    AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                    bool isPlayingCurrent = stateInfo.IsName(currentPlayingState) ||
                                           stateInfo.IsName("Base Layer." + currentPlayingState);

                    if (isPlayingCurrent)
                    {
                        // stateInfo.loop = false nghĩa là clip không lặp. normalizedTime >= 1.0f nghĩa là đã phát xong.
                        if (!stateInfo.loop && stateInfo.normalizedTime >= 1.0f)
                        {
                            hasReturnedToIdle = true;
                            PlayIdle();
                        }
                    }
                }

                // Đếm ngược timeout để chuyển sang điểm tiếp theo
                waitTimer += Time.deltaTime;
                if (waitTimer >= currentWaitDuration)
                {
                    waitTimer = 0f;
                    isWaiting = false;
                    hasCustomAnimation = false;
                    hasReturnedToIdle = false;
                    GoToNextTarget();
                }
            }
        }

        private void OnArrivedAtTarget()
        {
            isWaiting = true;
            waitTimer = 0f;
            hasReturnedToIdle = false;
            hasCustomAnimation = false;

            // Xác định thời gian chờ riêng của điểm này
            PatrolTargetItem item = GetTargetItem(currentIndex);
            currentWaitDuration = (item != null && item.waitTime > 0f) ? item.waitTime : 3f;

            // Kiểm tra danh sách animation riêng của điểm này
            if (item != null && item.animationStates != null && item.animationStates.Length > 0)
            {
                var validStates = new System.Collections.Generic.List<string>();
                foreach (var anim in item.animationStates)
                {
                    if (!string.IsNullOrWhiteSpace(anim))
                    {
                        validStates.Add(anim.Trim());
                    }
                }

                // Chọn ngẫu nhiên 1 animation từ danh sách
                if (validStates.Count > 0)
                {
                    string chosenAnim = validStates[Random.Range(0, validStates.Count)];
                    PlayCustomAnimation(chosenAnim);
                    return;
                }
            }

            // Nếu không có animation riêng thì đứng Idle
            PlayIdle();
        }

        private void PlayCustomAnimation(string stateName)
        {
            if (string.IsNullOrWhiteSpace(stateName) || animator == null) return;

            string clean = stateName.Trim();
            int baseLayerHash = Animator.StringToHash("Base Layer." + clean);
            int directHash = Animator.StringToHash(clean);

            if (animator.HasState(0, baseLayerHash))
            {
                animator.SetFloat("Speed", 0f);
                animator.CrossFadeInFixedTime(baseLayerHash, 0.2f, 0, 0f);
                currentPlayingState = clean;
                hasCustomAnimation = true;
                hasReturnedToIdle = false;
            }
            else if (animator.HasState(0, directHash))
            {
                animator.SetFloat("Speed", 0f);
                animator.CrossFadeInFixedTime(directHash, 0.2f, 0, 0f);
                currentPlayingState = clean;
                hasCustomAnimation = true;
                hasReturnedToIdle = false;
            }
            else
            {
                Debug.LogWarning($"[UraniaRoomPatrol] Không tìm thấy Animation State '{clean}' trong Animator. Chuyển về Idle.");
                PlayIdle();
            }
        }

        private void PlayIdle()
        {
            currentPlayingState = "";
            hasCustomAnimation = false;
            hasReturnedToIdle = true;

            if (stateAnimation != null)
            {
                stateAnimation.ReturnToIdle();
            }
            else if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
                int idleHash = Animator.StringToHash("Base Layer.Idle");
                if (animator.HasState(0, idleHash))
                {
                    animator.CrossFadeInFixedTime(idleHash, 0.2f, 0);
                }
                else
                {
                    animator.CrossFadeInFixedTime("Idle", 0.2f, 0);
                }
            }
        }

        private bool HasArrived()
        {
            if (!isPatrolling) return false;
            if (currentTarget == null) return false;
            if (IsInteractingWithPlayer()) return false;

            if (agent == null || !agent.isOnNavMesh) return true;

            // Kiểm tra cự ly tới đồ vật theo interactDistance
            if (interactDistance > 0.05f)
            {
                Vector3 diff = transform.position - currentTarget.position;
                diff.y = 0f;
                if (diff.magnitude <= interactDistance + 0.25f)
                {
                    return true;
                }
            }

            // Nếu agent đang bị dừng và không có đường đi (bị gián đoạn bởi hội thoại hoặc chưa di chuyển), không tính là đã đến đích
            if (agent.isStopped && !agent.hasPath)
            {
                return false;
            }

            // NavMeshAgent đã đến điểm đích hoặc không còn đường đi
            return !agent.pathPending && (agent.isStopped || !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.25f);
        }

        public void GoToNextTarget()
        {
            int total = GetTargetCount();
            if (total == 0 || !HasAnyValidTarget()) return;

            int attempts = 0;
            int maxAttempts = total * 2;

            do
            {
                if (patrolOrder == PatrolOrder.Random && total > 1)
                {
                    int nextIndex = currentIndex;
                    int subAttempts = 0;
                    while ((nextIndex == currentIndex || GetTargetTransform(nextIndex) == null) && subAttempts < 15)
                    {
                        nextIndex = Random.Range(0, total);
                        subAttempts++;
                    }
                    currentIndex = nextIndex;
                }
                else
                {
                    currentIndex = (currentIndex + 1) % total;
                }
                attempts++;
            } while (GetTargetTransform(currentIndex) == null && attempts < maxAttempts);

            currentTarget = GetTargetTransform(currentIndex);

            if (currentTarget != null)
            {
                isWaiting = false;
                hasCustomAnimation = false;
                hasReturnedToIdle = false;
                moveStartTime = Time.time;

                Vector3 destination = GetApproachPosition(currentTarget, interactDistance);

                // Ủy thác hoàn toàn việc tìm đường và animation (StartWalking -> StopWalking) cho NPCMovement
                if (movement != null)
                {
                    movement.MoveTo(destination);
                }
                else if (agent != null && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.SetDestination(destination);
                }
            }
        }

        private bool HasAnyValidTarget()
        {
            if (targets == null || targets.Length == 0) return false;
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null && targets[i].target != null) return true;
            }
            return false;
        }

        private int GetTargetCount() => targets != null ? targets.Length : 0;

        private Transform GetTargetTransform(int index)
        {
            if (targets != null && index >= 0 && index < targets.Length)
            {
                return targets[index]?.target;
            }
            return null;
        }

        private PatrolTargetItem GetTargetItem(int index)
        {
            if (targets != null && index >= 0 && index < targets.Length)
            {
                return targets[index];
            }
            return null;
        }

        private Vector3 GetApproachPosition(Transform target, float distance)
        {
            if (target == null) return transform.position;

            Vector3 targetPos = target.position;
            if (distance <= 0.05f) return targetPos;

            // Hướng vector từ vật thể tới vị trí hiện tại của nhân vật
            Vector3 dir = transform.position - targetPos;
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.001f)
            {
                dir = -target.forward;
                dir.y = 0f;
            }
            dir.Normalize();

            // Điểm đứng cách món đồ một khoảng distance
            Vector3 desiredPos = targetPos + dir * distance;

            // Sample trên NavMesh để đảm bảo điểm đến hợp lệ và bước lên được
            if (NavMesh.SamplePosition(desiredPos, out NavMeshHit hit, distance + 1f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit targetHit, distance + 2f, NavMesh.AllAreas))
            {
                return targetHit.position;
            }

            return desiredPos;
        }

        public void StartPatrol()
        {
            // Prevent onConversationEnded from restarting patrol while locked at the door or already patrolling.
            if (isPatrolLocked || isPatrolling) return;
            if (!HasAnyValidTarget()) return;
            isPatrolling = true;
            enabled = true;
            isWaiting = false;
            GoToNextTarget();
        }

        public void LockPatrol()
        {
            isPatrolLocked = true;
        }

        public void UnlockPatrol()
        {
            isPatrolLocked = false;
        }

        public void StopPatrol()
        {
            StopPatrol(false);
        }

        public void StopPatrol(bool lockPatrol)
        {
            if (lockPatrol)
            {
                isPatrolLocked = true;
            }
            isPatrolling = false;
            enabled = false;
            isWaiting = false;
            if (movement != null)
            {
                movement.StopMoving();
            }
            else if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            PlayIdle();
        }

        /// <summary>
        /// Tiếp tục hành trình đi tuần sau khi hội thoại kết thúc.
        /// </summary>
        public void ResumePatrol()
        {
            if (isPatrolLocked) return;
            if (!HasAnyValidTarget()) return;
            isPatrolling = true;
            enabled = true;
            isWaiting = false;
            hasCustomAnimation = false;
            hasReturnedToIdle = false;
            GoToNextTarget();
        }

        private bool IsInteractingWithPlayer()
        {
            // 1. Khi NPCInteraction đang tương tác, movement bị vô hiệu hóa
            if (movement != null && !movement.enabled) return true;

            // 2. Khi Player bị khóa tương tác (mở UI hội thoại) và đứng cạnh Urania
            if (PlayerInteractionLock.IsBusy && IsPlayerNearby(4f)) return true;

            return false;
        }

        private bool IsPlayerNearby(float distance)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                return Vector3.Distance(transform.position, player.transform.position) <= distance;
            }
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            int count = GetTargetCount();
            if (count == 0) return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < count; i++)
            {
                Transform t = GetTargetTransform(i);
                if (t != null)
                {
                    Gizmos.DrawWireSphere(t.position, 0.3f);
                    if (interactDistance > 0.05f)
                    {
                        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);
                        Gizmos.DrawWireSphere(t.position, interactDistance);
                        Gizmos.color = Color.cyan;
                    }
                }
            }

            if (currentTarget != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(transform.position, currentTarget.position);
            }
        }
    }
}
