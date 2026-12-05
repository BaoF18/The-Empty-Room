using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace TER.TDKHOA.NPC
{
    /// <summary>
    /// Component dùng chung cho NPC xử lý Combat, rượt đuổi tấn công và quay về vị trí gốc.
    /// </summary>
    public class NPCCombatHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;
        [SerializeField] private GameObject knifeInHand;

        [Header("Movement & Combat Settings")]
        [SerializeField] private float walkSpeed = 2.0f;
        [SerializeField] private float chaseSpeed = 5.0f;
        [SerializeField] private float attackRange = 1.8f;
        [SerializeField] private float attackDamage = 35.0f;
        [SerializeField, Min(0.05f)] private float returnStoppingDistance = 0.2f;
        [SerializeField, Min(0.2f)] private float returnArrivalDistance = 0.6f;
        [SerializeField, Min(1f)] private float returnStuckTimeout = 3.5f;
        [SerializeField, Min(3f)] private float maxReturnDuration = 15.0f;

        // Animator Hashes
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsHoldingKnifeHash = Animator.StringToHash("IsHoldingKnife");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");

        public bool IsChasing { get; private set; } = false;
        public bool IsAttacking { get; private set; } = false;
        public bool IsReturningToDesk { get; private set; } = false;

        private Transform playerTransform;
        private Vector3 targetDeskPosition;
        private Vector3 resolvedReturnPosition;
        private bool hasResolvedReturnPosition;
        private Quaternion targetDeskRotation;
        private Coroutine attackCoroutine;
        private Action onPunishCompleteCallback;
        private float returnStartTime;
        private float lastReturnProgressTime;
        private Vector3 lastReturnProgressPos;
        private bool returnRepathAttempted;

        public void SetHoldingKnife(bool holding)
        {
            if (animator != null)
            {
                animator.SetBool(IsHoldingKnifeHash, holding);
            }

            if (knifeInHand != null)
            {
                knifeInHand.SetActive(holding);
            }
        }

        /// <summary>
        /// Bắt đầu đâm cảnh cáo 1 nhát (-35 HP) khi người chơi trả lời sai Quiz
        /// </summary>
        public void StartPunishmentAttack(Transform player, Vector3 deskPos, Quaternion deskRot, Action onComplete)
        {
            StopAttackRoutine();

            playerTransform = player;
            targetDeskPosition = deskPos;
            targetDeskRotation = deskRot;
            onPunishCompleteCallback = onComplete;

            IsChasing = true;
            IsAttacking = false;
            IsReturningToDesk = false;

            // Clear any prior NPCMovement request so it does not override the chase path.
            if (movement != null)
                movement.StopMoving();

            SetHoldingKnife(true);

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.speed = chaseSpeed;
                agent.stoppingDistance = attackRange * 0.8f;
            }
        }

        public void UpdateCombatBehavior()
        {
            // Cập nhật animator speed
            if (animator != null && agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                float currentSpeed = IsAttacking ? 0f : agent.velocity.magnitude;
                animator.SetFloat(SpeedHash, currentSpeed);
            }

            // Kiểm tra nếu Người chơi đã chết -> Lập tức hủy tấn công và đi bộ về bàn
            if (playerTransform != null)
            {
                var health = playerTransform.GetComponent<HealthComponent>() ??
                             playerTransform.GetComponentInChildren<HealthComponent>() ??
                             playerTransform.GetComponentInParent<HealthComponent>();

                if (health != null && health.IsDead)
                {
                    if (IsChasing || IsAttacking)
                    {
                        Debug.Log("<color=#FF3333>[PANGEA COMBAT]</color> Người chơi đã chết! Hủy tấn công và quay về quầy bàn.");
                        ReturnToDesk(targetDeskPosition, targetDeskRotation, onPunishCompleteCallback);
                        return;
                    }
                }
            }

            // Đang rượt đuổi người chơi
            if (IsChasing)
            {
                if (playerTransform == null || agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                {
                    ReturnToDesk(targetDeskPosition, targetDeskRotation, onPunishCompleteCallback);
                    return;
                }

                agent.isStopped = false;
                agent.SetDestination(playerTransform.position);

                float distance = Vector3.Distance(transform.position, playerTransform.position);
                if (distance <= attackRange)
                {
                    PerformStabAttack();
                }
            }
            // Đang đi bộ về quầy bàn
            else if (IsReturningToDesk)
            {
                UpdateReturnBehavior();
            }
        }

        private void PerformStabAttack()
        {
            IsChasing = false;
            IsAttacking = true;

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            if (playerTransform != null)
            {
                Vector3 lookDir = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (lookDir.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.LookRotation(lookDir);
            }

            if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
                animator.SetTrigger(AttackTriggerHash);
            }

            StopAttackRoutine();
            attackCoroutine = StartCoroutine(AttackRoutine());
        }

        private IEnumerator AttackRoutine()
        {
            yield return new WaitForSeconds(0.4f);

            // Gây sát thương (-35 HP)
            if (playerTransform != null)
            {
                var damageable = playerTransform.GetComponent<IDamageable>() ??
                                 playerTransform.GetComponentInChildren<IDamageable>() ??
                                 playerTransform.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    damageable.TakeDamage(attackDamage, gameObject);
                    Debug.Log($"<color=#FF3333>[PANGEA COMBAT]</color> Đâm cảnh cáo: gây {attackDamage} sát thương lên người chơi!");
                }
                else
                {
                    var health = playerTransform.GetComponent<HealthComponent>() ??
                                 playerTransform.GetComponentInChildren<HealthComponent>() ??
                                 playerTransform.GetComponentInParent<HealthComponent>();
                    if (health != null)
                    {
                        health.TakeDamage(attackDamage, gameObject);
                        Debug.Log($"<color=#FF3333>[PANGEA COMBAT]</color> Đâm cảnh cáo: gây {attackDamage} sát thương lên người chơi!");
                    }
                }
            }

            // Chờ animation chém kết thúc (1.0s)
            yield return new WaitForSeconds(1.0f);

            // Clear coroutine handle before invoking ReturnToDesk so it does not stop itself mid-transition.
            attackCoroutine = null;

            // QUY TẮC MỚI (PLAN): ĐÂM 1 NHÁT CẢNH CÁO XONG LUÔN THONG THẢ ĐI VỀ BÀN, KHÔNG TRUY SÁT TỚI CÙNG
            ReturnToDesk(targetDeskPosition, targetDeskRotation, onPunishCompleteCallback);
        }

        public void ReturnToDesk(Vector3 deskPos, Quaternion deskRot, Action onArrived = null)
        {
            StopAttackRoutine();

            IsChasing = false;
            IsAttacking = false;
            IsReturningToDesk = true;

            targetDeskPosition = deskPos;
            targetDeskRotation = deskRot;
            onPunishCompleteCallback = onArrived;

            SetHoldingKnife(false);

            // Project desk position onto the walkable NavMesh (handles holes carved around the initial spawn collider).
            hasResolvedReturnPosition = TrySampleNavMeshPosition(targetDeskPosition, 5f, out resolvedReturnPosition);
            if (!hasResolvedReturnPosition)
                resolvedReturnPosition = targetDeskPosition;

            returnStartTime = Time.unscaledTime;
            lastReturnProgressTime = returnStartTime;
            lastReturnProgressPos = transform.position;
            returnRepathAttempted = false;

            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                ArrivedAtDesk();
                return;
            }

            // Always reset chase speed and stoppingDistance before issuing the return move request.
            agent.speed = walkSpeed;
            agent.stoppingDistance = returnStoppingDistance;

            bool moveStarted = movement != null && movement.MoveTo(resolvedReturnPosition);
            if (!moveStarted)
            {
                // Fallback directly to NavMeshAgent when NPCMovement rejects partial/blocked paths.
                if (movement != null)
                    movement.StopMoving();

                agent.speed = walkSpeed;
                agent.stoppingDistance = returnStoppingDistance;
                agent.isStopped = false;
                if (!agent.SetDestination(resolvedReturnPosition))
                {
                    ArrivedAtDesk();
                }
            }
        }

        private void UpdateReturnBehavior()
        {
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                ArrivedAtDesk();
                return;
            }

            float distToNavTarget = HorizontalDistance(transform.position, resolvedReturnPosition);
            float distToDesk = HorizontalDistance(transform.position, targetDeskPosition);
            float effectiveArrivalDist = Mathf.Max(returnArrivalDistance, returnStoppingDistance + 0.35f);

            if (distToNavTarget <= effectiveArrivalDist || distToDesk <= returnArrivalDistance)
            {
                ArrivedAtDesk();
                return;
            }

            if (!agent.pathPending &&
                agent.hasPath &&
                agent.remainingDistance <= agent.stoppingDistance + 0.15f &&
                agent.velocity.sqrMagnitude < 0.01f &&
                distToNavTarget <= effectiveArrivalDist + 0.6f)
            {
                ArrivedAtDesk();
                return;
            }

            // Track forward progress to recover cleanly if a closed door or obstacle blocks the return route.
            if (HorizontalDistance(transform.position, lastReturnProgressPos) >= 0.15f)
            {
                lastReturnProgressPos = transform.position;
                lastReturnProgressTime = Time.unscaledTime;
                returnRepathAttempted = false;
                return;
            }

            float stuckElapsed = Time.unscaledTime - lastReturnProgressTime;
            float totalElapsed = Time.unscaledTime - returnStartTime;

            if (!returnRepathAttempted && stuckElapsed >= Mathf.Min(1.5f, returnStuckTimeout * 0.5f))
            {
                returnRepathAttempted = true;
                if (movement != null)
                    movement.StopMoving();

                agent.speed = walkSpeed;
                agent.stoppingDistance = returnStoppingDistance;
                agent.isStopped = false;
                agent.SetDestination(resolvedReturnPosition);
                return;
            }

            if (stuckElapsed >= returnStuckTimeout || totalElapsed >= maxReturnDuration)
            {
                Debug.LogWarning("[PANGEA COMBAT] Return-to-desk path blocked or timed out; snapping back to desk so interaction recovers.");
                ArrivedAtDesk();
            }
        }

        private void ArrivedAtDesk()
        {
            IsReturningToDesk = false;

            if (movement != null)
                movement.StopMoving();

            Vector3 finalDeskPos = hasResolvedReturnPosition ? resolvedReturnPosition : targetDeskPosition;

            if (agent != null && agent.isActiveAndEnabled)
            {
                agent.speed = walkSpeed;
                agent.stoppingDistance = 0f;

                if (agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                    agent.Warp(finalDeskPos);
                }
                else
                {
                    transform.position = finalDeskPos;
                }
            }
            else
            {
                transform.position = finalDeskPos;
            }

            transform.rotation = targetDeskRotation;

            if (animator != null)
                animator.SetFloat(SpeedHash, 0f);

            if (stateAnimation != null)
                stateAnimation.ReturnToIdle();

            SetHoldingKnife(false);

            Action callback = onPunishCompleteCallback;
            onPunishCompleteCallback = null;
            callback?.Invoke();
        }

        private bool TrySampleNavMeshPosition(Vector3 sourcePosition, float maxDistance, out Vector3 sampledPosition)
        {
            if (agent != null)
            {
                var filter = new NavMeshQueryFilter
                {
                    agentTypeID = agent.agentTypeID,
                    areaMask = agent.areaMask
                };
                if (NavMesh.SamplePosition(sourcePosition, out NavMeshHit filteredHit, maxDistance, filter))
                {
                    sampledPosition = filteredHit.position;
                    return true;
                }
            }

            if (NavMesh.SamplePosition(sourcePosition, out NavMeshHit anyHit, maxDistance, NavMesh.AllAreas))
            {
                sampledPosition = anyHit.position;
                return true;
            }

            sampledPosition = sourcePosition;
            return false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public void StopCombat()
        {
            StopAttackRoutine();
            IsChasing = false;
            IsAttacking = false;
            IsReturningToDesk = false;
            SetHoldingKnife(false);

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }

        private void StopAttackRoutine()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
        }
    }
}

