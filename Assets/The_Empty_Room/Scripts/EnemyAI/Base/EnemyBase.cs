using TER.EnemyAI.Base;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI.Base
{
    [RequireComponent(typeof(NavMeshAgent))]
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
        protected Transform playerTransform;
        protected EnemyState currentState;
        protected EnemyState previousState;
        protected float stateTime;

        private float oilStunTimer;
        public bool IsStunnedByOil => oilStunTimer > 0f;

        protected virtual void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = moveSpeed;
            agent.acceleration = acceleration;
            agent.stoppingDistance = stoppingDistance;
        }

        protected virtual void Start()
        {
            LocatePlayer();
            ChangeState(EnemyState.Idle);
        }

        protected virtual void Update()
        {
            if (oilStunTimer > 0f)
            {
                oilStunTimer = Mathf.Max(0f, oilStunTimer - Time.deltaTime);
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.velocity = Vector3.zero;
                }

                if (oilStunTimer <= 0f && agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                }
                return;
            }

            if (TER.Combat.BaseSafeZone.TryGetSafeZoneAt(transform.position, out var safeZone))
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    Vector3 exitPoint = safeZone.GetNearestExitPoint(transform.position);
                    agent.isStopped = false;
                    agent.SetDestination(exitPoint);
                }
                return;
            }

            stateTime += Time.deltaTime;
            HandleStateMachine();
        }

        public void ApplyOilSlip(float duration)
        {
            oilStunTimer = Mathf.Max(oilStunTimer, duration);
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        public virtual void SetGddSpeed(float speed)
        {
            moveSpeed = speed;
            if (agent != null)
                agent.speed = speed;
        }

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
                Debug.LogWarning("[EnemyBase] Player tag not found in the scene.");
            }
        }
    }
}
