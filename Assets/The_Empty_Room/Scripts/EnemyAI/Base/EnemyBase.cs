using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using TER.Core;

namespace TER.EnemyAI.Base
{
    /// <summary>
    /// The foundational class for all enemies. 
    /// Handles Core Identity, NavMesh Movement, State Machine tracking, and Combat states (Stun/Death).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(HealthComponent))]
    public abstract class EnemyBase : MonoBehaviour
    {
        [Header("Identity")]
        public string enemyID;
        public string enemyName;

        [Header("Movement Settings")]
        public float moveSpeed = 3.5f;
        public float acceleration = 8f;
        public float stoppingDistance = 1.0f;

        protected NavMeshAgent agent;
        protected HealthComponent healthComponent;
        protected Transform playerTransform;

        protected EnemyState currentState;
        protected EnemyState previousState;
        protected float stateTime;

        private Coroutine stunCoroutine;

        protected virtual void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = moveSpeed;
            agent.acceleration = acceleration;
            agent.stoppingDistance = stoppingDistance;

            healthComponent = GetComponent<HealthComponent>();
        }

        protected virtual void OnEnable()
        {
            // Subscribe to the death event automatically
            if (healthComponent != null)
            {
                healthComponent.OnDie.AddListener(HandleDeath);
            }
        }

        protected virtual void OnDisable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnDie.RemoveListener(HandleDeath);
            }
        }

        protected virtual void Start()
        {
            LocatePlayer();
            ChangeState(EnemyState.Idle);
        }

        protected virtual void Update()
        {
            stateTime += Time.deltaTime;

            // [CRITICAL EXCEPTION]
            // Short-circuit the state machine if the enemy is dead or currently stunned.
            // This prevents subclasses from accidentally moving or attacking during these states.
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun) return;

            HandleStateMachine();
        }

        /// <summary>
        /// To be implemented by subclasses to define specific AI behaviors (Chase, Patrol, Attack).
        /// </summary>
        protected abstract void HandleStateMachine();

        public virtual void ChangeState(EnemyState newState)
        {
            if (currentState == newState) return;

            previousState = currentState;
            currentState = newState;
            stateTime = 0f;
        }

        protected void LocatePlayer()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                playerTransform = player.transform;
            }
            else
            {
                Debug.LogWarning($"[EnemyBase] Player tag not found in the scene for {enemyName}.");
            }
        }

        /// <summary>
        /// Gán tốc độ GDD sau khi Awake đã copy moveSpeed sang NavMeshAgent.
        /// </summary>
        public virtual void SetGddSpeed(float speed)
        {
            moveSpeed = Mathf.Max(0.1f, speed);
            if (agent != null)
                agent.speed = moveSpeed;
        }

        #region Combat & Status Effects

        /// <summary>
        /// Applies a stun effect, interrupting current actions and stopping NavMesh movement.
        /// </summary>
        /// <param name="duration">Time in seconds the enemy remains stunned.</param>
        public virtual void ApplyStun(float duration)
        {
            // Do not stun an entity that is already dead
            if (currentState == EnemyState.Dead || healthComponent.IsDead) return;

            if (stunCoroutine != null) StopCoroutine(stunCoroutine);
            stunCoroutine = StartCoroutine(StunRoutine(duration));
        }

        private IEnumerator StunRoutine(float duration)
        {
            ChangeState(EnemyState.Stun);

            // Halt any current NavMesh pathing
            if (agent.isOnNavMesh) agent.isStopped = true;

            // TODO: Trigger Stun Animation/VFX here (e.g., Animator.SetTrigger("Stun"))
            Debug.Log($"[EnemyBase] {enemyName} is STUNNED for {duration} seconds!");

            yield return new WaitForSeconds(duration);

            // Only recover if the enemy wasn't killed during the stun duration
            if (currentState != EnemyState.Dead)
            {
                // Revert to Idle state, allowing the HandleStateMachine to re-evaluate what to do next
                ChangeState(EnemyState.Idle);
                if (agent.isOnNavMesh) agent.isStopped = false;

                Debug.Log($"[EnemyBase] {enemyName} recovered from stun.");
            }
        }

        /// <summary>
        /// Called automatically when HealthComponent health reaches 0.
        /// Stops combat and disables every collider. The body is removed in the same frame.
        /// </summary>
        protected virtual void HandleDeath()
        {
            if (currentState == EnemyState.Dead) return;

            ChangeState(EnemyState.Dead);

            if (stunCoroutine != null) StopCoroutine(stunCoroutine);

            // Disable navigation completely
            if (agent != null)
            {
                if (agent.isOnNavMesh) agent.isStopped = true;
                agent.enabled = false;
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                    colliders[i].enabled = false;
            }

            // EnemyDeathReporter đăng kill rồi Despawn/Destroy. Không có reporter thì tự xóa.
            if (GetComponent<TER.Combat.EnemyDeathReporter>() == null)
                Destroy(gameObject);

            Debug.Log($"[EnemyBase] {enemyName} has DIED.");
        }

        #endregion
    }
}