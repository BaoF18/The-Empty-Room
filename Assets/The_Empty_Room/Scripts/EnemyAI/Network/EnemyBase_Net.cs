using UnityEngine;
using UnityEngine.AI;
using Photon.Pun;
using TER.EnemyAI.Base;

namespace TER.EnemyAI.Network
{
    [RequireComponent(typeof(NavMeshAgent), typeof(PhotonView))]
    public abstract class EnemyBase_Net : MonoBehaviourPun
    {
        [Header("Identity")]
        public string enemyID;
        public string enemyName;

        [Header("Movement Settings")]
        public float moveSpeed = 3.5f;
        public float acceleration = 8f;
        public float stoppingDistance = 1.0f;

        protected NavMeshAgent agent;
        protected Transform currentTarget;
        protected EnemyState currentState;
        protected EnemyState previousState;
        protected float stateTime;

        protected virtual void Awake()
        {
            agent = GetComponent<NavMeshAgent>();

            if (!PhotonNetwork.IsMasterClient)
            {
                if (agent != null) agent.enabled = false;
                return; 
            }

            agent.speed = moveSpeed;
            agent.acceleration = acceleration;
            agent.stoppingDistance = stoppingDistance;
        }

        protected virtual void Start()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            ChangeState(EnemyState.Idle);
        }

        protected virtual void Update()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            stateTime += Time.deltaTime;
            LocateClosestPlayer(); 
            HandleStateMachine();
        }

        protected abstract void HandleStateMachine();

        public virtual void ChangeState(EnemyState newState)
        {
            if (currentState == newState) return;

            previousState = currentState;
            currentState = newState;
            stateTime = 0f;
        }

        protected void LocateClosestPlayer()
        {
            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");

            if (players.Length == 0)
            {
                currentTarget = null;
                return;
            }

            float closestDist = float.MaxValue;
            Transform bestTarget = null;

            foreach (GameObject p in players)
            {
                float dist = Vector3.Distance(transform.position, p.transform.position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    bestTarget = p.transform;
                }
            }

            currentTarget = bestTarget;
        }
    }
}