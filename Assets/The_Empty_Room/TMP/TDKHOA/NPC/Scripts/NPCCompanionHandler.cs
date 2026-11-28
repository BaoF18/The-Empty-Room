using System;
using UnityEngine;
using UnityEngine.AI;

namespace TER.TDKHOA.NPC
{
    /// <summary>
    /// Component dùng chung cho NPC ở chế độ Đồng hành (Companion):
    /// đi theo người chơi, dừng chờ, xử lý option Stay/Follow trên hội thoại, và Anti-Stuck Teleport khi kẹt góc.
    /// </summary>
    public class NPCCompanionHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private Animator animator;
        [SerializeField] private NPCInteraction npcInteraction;
        [SerializeField] private NPCDialogueUI dialogueUI;

        [Header("Companion Dialogue Option Triggers (Optional)")]
        [Tooltip("Option bảo NPC đứng yên chờ tại chỗ")]
        [SerializeField] private NPCDialogueOptionDefinition companionStayOption;
        [Tooltip("Option bảo NPC tiếp tục đi theo")]
        [SerializeField] private NPCDialogueOptionDefinition companionFollowOption;

        [Header("Companion Movement Settings")]
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float followDistance = 2.5f;
        [Tooltip("Flag bật trong GameFlagStore khi NPC đang đi theo (dùng cho Con2 ẩn/hiện option Đứng yên / Đi theo)")]
        [SerializeField] private string followingFlag = "pangea_companion_following";

        [Header("Anti-Stuck Settings (Chống kẹt góc)")]
        [Tooltip("Khoảng cách người chơi đi xa để bắt đầu tính thời gian kẹt (mét)")]
        [SerializeField] private float stuckDistanceThreshold = 6.0f;
        [Tooltip("Thời gian kẹt liên tục tối đa trước khi tự động teleport (giây)")]
        [SerializeField] private float maxStuckDuration = 4.0f;

        public event Action<bool> CompanionFollowStateChanged;

        public bool IsCompanionFollowActive { get; private set; } = false;

        private Transform playerTransform;
        private Vector3 lastNpcPosition;
        private float stuckTimer = 0f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");

        private void Awake()
        {
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (movement == null)
                movement = GetComponent<NPCMovement>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (npcInteraction == null)
                npcInteraction = GetComponent<NPCInteraction>();
        }

        private void Start()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected += HandleDialogueChoiceSelected;
            }
        }

        private void OnDestroy()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleDialogueChoiceSelected;
            }
        }

        private void HandleDialogueChoiceSelected(NPCDialogueChoice choice)
        {
            if (choice == null || choice.Option == null) return;
            if (TER.Player.Core.PlayerInteractionLock.IsBusy == false && (npcInteraction == null || !npcInteraction.enabled))
                return;

            NPCDialogueOptionDefinition selectedOption = choice.Option;

            if (companionStayOption != null && selectedOption == companionStayOption)
            {
                StopCompanionFollow();
                if (npcInteraction != null)
                    npcInteraction.EndInteraction();
                CompanionFollowStateChanged?.Invoke(false);
                return;
            }

            if (companionFollowOption != null && selectedOption == companionFollowOption)
            {
                if (npcInteraction != null)
                    npcInteraction.EndInteraction();
                StartCompanionFollow(null, snapNearPlayer: false);
                CompanionFollowStateChanged?.Invoke(true);
            }
        }

        /// <summary>
        /// Bắt đầu đi theo người chơi.
        /// </summary>
        public void StartCompanionFollow(Transform player, bool snapNearPlayer = true)
        {
            if (player == null)
            {
                player = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            playerTransform = player;
            IsCompanionFollowActive = true;
            stuckTimer = 0f;
            lastNpcPosition = transform.position;

            if (!string.IsNullOrWhiteSpace(followingFlag))
                TER.Flags.GameFlagStore.FindActiveStore()?.Set(followingFlag);

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            if (snapNearPlayer)
            {
                if (agent != null)
                    agent.enabled = false;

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
            }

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

            Debug.Log($"[NPC COMPANION] {name} bắt đầu đi theo người chơi! IsOnNavMesh: {agent?.isOnNavMesh}");
        }

        public void StopCompanionFollow()
        {
            IsCompanionFollowActive = false;
            if (!string.IsNullOrWhiteSpace(followingFlag))
                TER.Flags.GameFlagStore.FindActiveStore()?.Clear(followingFlag);

            if (movement != null)
                movement.StopMoving();

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }

        /// <summary>
        /// Cập nhật hành vi Companion và theo dõi chống kẹt (Anti-Stuck).
        /// </summary>
        public void UpdateCompanionBehavior()
        {
            if (!IsCompanionFollowActive) return;

            if (TER.Player.Core.PlayerInteractionLock.IsBusy)
            {
                if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                }
                return;
            }

            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
                if (playerTransform == null) return;
            }

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            if (agent != null)
            {
                if (!agent.enabled)
                    agent.enabled = true;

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

                    // Nếu NPCMovement đang bật, nhường NPCMovement.Update() điều khiển Animator Speed mượt bằng dampTime
                    if (animator != null && (movement == null || !movement.enabled))
                    {
                        float currentSpeed = agent.velocity.magnitude;
                        animator.SetFloat(SpeedHash, currentSpeed);
                    }
                }
            }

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

            if (distanceToPlayer >= 12.0f)
            {
                TeleportBehindPlayer();
                stuckTimer = 0f;
                lastNpcPosition = transform.position;
                return;
            }

            bool isPathBlocked = agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh &&
                                (agent.pathStatus == NavMeshPathStatus.PathPartial || agent.pathStatus == NavMeshPathStatus.PathInvalid);

            if (distanceToPlayer >= stuckDistanceThreshold || isPathBlocked)
            {
                float movedDist = Vector3.Distance(transform.position, lastNpcPosition);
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

            lastNpcPosition = transform.position;
        }

        private void TeleportBehindPlayer()
        {
            if (playerTransform == null) return;

            Vector3 targetPos = playerTransform.position - (playerTransform.forward * 2.0f);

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
                Debug.Log($"<color=#33FF33>[NPC COMPANION]</color> Anti-Stuck: Teleport {name} tới vị trí an toàn sau lưng Player!");
            }
        }
    }
}
