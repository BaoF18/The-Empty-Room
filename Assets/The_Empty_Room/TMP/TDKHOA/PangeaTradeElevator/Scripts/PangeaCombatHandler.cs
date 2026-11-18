using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Component quản lý Combat, Trừng phạt khi thua Quiz và Reset khi Player chết.
    /// Gắn trên GameObject NPC Pangea.
    /// </summary>
    public class PangeaCombatHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private PangeaTraderController controller;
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

        // Animator Hashes
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsHoldingKnifeHash = Animator.StringToHash("IsHoldingKnife");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");

        public bool IsChasing { get; private set; } = false;
        public bool IsAttacking { get; private set; } = false;
        public bool IsReturningToDesk { get; private set; } = false;

        private Transform playerTransform;
        private Vector3 targetDeskPosition;
        private Quaternion targetDeskRotation;
        private Coroutine attackCoroutine;
        private Action onPunishCompleteCallback;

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
            playerTransform = player;
            targetDeskPosition = deskPos;
            targetDeskRotation = deskRot;
            onPunishCompleteCallback = onComplete;

            IsChasing = true;
            IsAttacking = false;
            IsReturningToDesk = false;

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
                float currentSpeed = agent.velocity.magnitude;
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
            if (IsChasing && playerTransform != null && agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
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
                agent.isStopped = true;

            if (animator != null)
                animator.SetTrigger(AttackTriggerHash);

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

            if (movement != null)
            {
                movement.MoveTo(targetDeskPosition);
                return;
            }

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.speed = walkSpeed;
                agent.stoppingDistance = 0.2f;
                agent.SetDestination(targetDeskPosition);
            }
        }

        private void UpdateReturnBehavior()
        {
            if (movement != null)
            {
                float dist = Vector3.Distance(transform.position, targetDeskPosition);
                if (dist <= 0.6f)
                {
                    movement.StopMoving();
                    ArrivedAtDesk();
                }
                return;
            }

            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;

            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f)
            {
                ArrivedAtDesk();
            }
        }

        private void ArrivedAtDesk()
        {
            IsReturningToDesk = false;

            if (movement != null)
                movement.StopMoving();

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            transform.position = targetDeskPosition;
            transform.rotation = targetDeskRotation;

            if (stateAnimation != null)
                stateAnimation.ReturnToIdle();

            SetHoldingKnife(false);

            onPunishCompleteCallback?.Invoke();
            onPunishCompleteCallback = null;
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

