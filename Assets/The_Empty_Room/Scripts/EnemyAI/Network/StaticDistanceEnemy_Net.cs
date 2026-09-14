using UnityEngine;
using Photon.Pun;
using TER.EnemyAI.Base;
using System.Collections.Generic;

namespace TER.EnemyAI.Network
{
    public class StaticDistanceEnemy_Net : EnemyBase_Net
    {
        [Header("Static Distance Parameters")]
        public float signalThresholdToEstimate = 1.0f;
        public float signalThresholdToApproach = 3.0f;
        public float signalThresholdToChase = 5.0f;
        public float blindSearchRadius = 8.0f;
        public float blindSearchDuration = 6.0f;

        [Header("Wander Settings (Idle)")]
        public float wanderRadius = 15f;
        public float wanderTime = 6f;
        public float idleWaitTime = 4f;
        private float wanderTimer = 0f;
        private bool isWandering = false;

        [Header("Proximity Attack & Combat")]
        public float proximityAttackRadius = 1.5f;
        public int attackDamage = 25;
        public float attackCooldown = 2.0f;

        [Header("Visuals & Animation")]
        public SkinnedMeshRenderer enemyRenderer;
        private Animator animator;
        public Material[] originalMaterial;
        public Material[] transparentMaterial;

        [Header("Audio (2D Chase Sounds)")]
        public AudioClip voiceClip;
        public AudioClip musicClip;

        private static AudioSource globalVoiceSource;
        private static AudioSource globalMusicSource;
        private static int activeAttackers = 0;
        private bool isContributingToAudio = false;

        private bool isReceivingSignal = false;
        private Vector3 signalOrigin;
        private float radarActiveDuration = 0f;
        private float trackingAccuracy = 0f;
        private Vector3 estimatedPlayerPosition;
        private float lastAttackTime = -99f;

        protected override void Awake()
        {
            base.Awake();
            animator = GetComponentInChildren<Animator>();
        }

        protected override void Start()
        {
            base.Start();

            if (!PhotonNetwork.IsMasterClient)
            {
                if (agent != null) agent.enabled = false;
            }
        }

        private void OnEnable()
        {
            TER.Items.RadarSystem.OnRadarSignalBroadcast += HandleIncomingSignal;
        }

        private void OnDisable()
        {
            TER.Items.RadarSystem.OnRadarSignalBroadcast -= HandleIncomingSignal;

            if (isContributingToAudio)
            {
                activeAttackers--;
                isContributingToAudio = false;
                EvaluateGlobalAudio();
            }
        }

        private void HandleIncomingSignal(bool isActive, Vector3 origin)
        {
            isReceivingSignal = isActive;
            if (isActive) signalOrigin = origin;
        }

        public override void ChangeState(EnemyState newState)
        {
            if (currentState == newState || !PhotonNetwork.IsMasterClient) return;

            photonView.RPC("RpcSyncState", RpcTarget.All, (int)newState);
        }

        [PunRPC]
        private void RpcSyncState(int newStateInt)
        {
            EnemyState newState = (EnemyState)newStateInt;
            previousState = currentState;
            currentState = newState;
            stateTime = 0f;

            if (newState == EnemyState.Attacking)
            {
                if (!isContributingToAudio)
                {
                    activeAttackers++;
                    isContributingToAudio = true;
                    EvaluateGlobalAudio();
                }
            }
            else
            {
                if (isContributingToAudio)
                {
                    activeAttackers--;
                    isContributingToAudio = false;
                    EvaluateGlobalAudio();
                }
            }
        }

        protected override void Update()
        {
            UpdateVisuals();

            base.Update();
        }

        protected override void HandleStateMachine()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            CheckProximityAttack();

            if (currentState != EnemyState.Attacking)
            {
                ProcessRadarSignal();
            }

            switch (currentState)
            {
                case EnemyState.Idle: ProcessIdleState(); break;
                case EnemyState.Estimating: ProcessEstimatingState(); break;
                case EnemyState.Approaching: ProcessApproachingState(); break;
                case EnemyState.Searching: ProcessSearchingState(); break;
                case EnemyState.Attacking: ProcessAttackingState(); break;
            }
        }

        private void CheckProximityAttack()
        {
            if (currentTarget == null) return;

            float distanceToPlayer = Vector3.Distance(transform.position, currentTarget.position);

            if (distanceToPlayer <= proximityAttackRadius)
            {
                estimatedPlayerPosition = currentTarget.position;
                ChangeState(EnemyState.Attacking);
            }
            else if (currentState == EnemyState.Attacking && distanceToPlayer > proximityAttackRadius)
            {
                estimatedPlayerPosition = currentTarget.position;
                ChangeState(EnemyState.Searching);
            }
        }

        private void ProcessAttackingState()
        {
            agent.isStopped = false;
            UpdateAnimation(1f);

            if (currentTarget != null)
            {
                agent.SetDestination(currentTarget.position);

                Vector3 directionToPlayer = (currentTarget.position - transform.position).normalized;
                directionToPlayer.y = 0;

                if (directionToPlayer != Vector3.zero)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directionToPlayer), Time.deltaTime * 10f);
                }

                if (Time.time >= lastAttackTime + attackCooldown)
                {
                    if (Vector3.Distance(transform.position, currentTarget.position) <= agent.stoppingDistance + 0.5f)
                    {
                        PerformAttack();
                    }
                }
            }
        }

        private void PerformAttack()
        {
            lastAttackTime = Time.time;
            if (animator != null) animator.SetTrigger("Attack");

            if (currentTarget != null)
            {
                PhotonView targetView = currentTarget.GetComponent<PhotonView>();
                if (targetView != null)
                {
                    targetView.RPC("RpcTakeDamage", targetView.Owner, attackDamage);
                }
            }
        }

        private void ProcessRadarSignal()
        {
            TER.Items.RadarSystem[] allRadars = FindObjectsByType<TER.Items.RadarSystem>(FindObjectsSortMode.None);

            bool anyRadarActive = false;
            Vector3 closestRadarPos = Vector3.zero;
            float closestDist = float.MaxValue;

            foreach (var r in allRadars)
            {
                if (r.IsRadarActive)
                {
                    anyRadarActive = true;
                    float d = Vector3.Distance(transform.position, r.transform.position);
                    if (d < closestDist)
                    {
                        closestDist = d;
                        closestRadarPos = r.transform.position;
                    }
                }
            }

            isReceivingSignal = anyRadarActive;
            if (anyRadarActive) signalOrigin = closestRadarPos;

            if (isReceivingSignal)
            {
                radarActiveDuration += Time.deltaTime;
                trackingAccuracy = Mathf.Clamp01(radarActiveDuration / signalThresholdToChase);

                if (currentState == EnemyState.Idle || currentState == EnemyState.Searching)
                    ChangeState(EnemyState.Estimating);

                if (currentState == EnemyState.Estimating && radarActiveDuration >= signalThresholdToApproach)
                    ChangeState(EnemyState.Approaching);
            }
            else
            {
                radarActiveDuration = 0f;
                trackingAccuracy = 0f;

                if (currentState == EnemyState.Estimating || currentState == EnemyState.Approaching)
                    ChangeState(EnemyState.Searching);
            }
        }

        private void ProcessIdleState()
        {
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0)
            {
                isWandering = !isWandering;
                wanderTimer = isWandering ? wanderTime : idleWaitTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + Random.insideUnitSphere * wanderRadius;
                    if (UnityEngine.AI.NavMesh.SamplePosition(randomPoint, out UnityEngine.AI.NavMeshHit hit, wanderRadius, UnityEngine.AI.NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }

            if (agent.isStopped || agent.velocity.sqrMagnitude < 0.1f) UpdateAnimation(0f);
            else UpdateAnimation(0.5f);
        }

        private void ProcessEstimatingState()
        {
            agent.isStopped = true;
            UpdateEstimatedPosition();
            UpdateAnimation(0f);
        }

        private void ProcessApproachingState()
        {
            agent.isStopped = false;
            UpdateEstimatedPosition();
            agent.SetDestination(estimatedPlayerPosition);
            UpdateAnimation(1f);
        }

        private void ProcessSearchingState()
        {
            agent.isStopped = false;
            UpdateAnimation(0.5f);

            if (stateTime == 0f || agent.remainingDistance <= agent.stoppingDistance)
            {
                Vector3 randomOffset = Random.insideUnitSphere * blindSearchRadius;
                randomOffset.y = 0;
                agent.SetDestination(estimatedPlayerPosition + randomOffset);
            }

            if (stateTime >= blindSearchDuration) ChangeState(EnemyState.Idle);
        }

        private void UpdateEstimatedPosition()
        {
            float inaccuracyMagnitude = 15f * (1f - trackingAccuracy);
            Vector3 noise = Random.insideUnitSphere * inaccuracyMagnitude;
            noise.y = 0;
            estimatedPlayerPosition = signalOrigin + noise;
        }

        private void UpdateAnimation(float speed)
        {
            if (animator != null) animator.SetFloat("Speed", speed, 0.1f, Time.deltaTime);
        }

        private void UpdateVisuals()
        {
            if (enemyRenderer != null && originalMaterial != null && transparentMaterial != null)
            {
                enemyRenderer.enabled = true;
                bool shouldShowTrueForm = (currentState == EnemyState.Attacking);
                enemyRenderer.materials = shouldShowTrueForm ? originalMaterial : transparentMaterial;
            }
        }

        private void EvaluateGlobalAudio()
        {
            if (globalVoiceSource == null || globalMusicSource == null)
            {
                GameObject audioObj = new GameObject("StaticDistance_GlobalAudioPlayer");
                globalVoiceSource = audioObj.AddComponent<AudioSource>();
                globalVoiceSource.spatialBlend = 0f;
                globalVoiceSource.loop = false;

                globalMusicSource = audioObj.AddComponent<AudioSource>();
                globalMusicSource.spatialBlend = 0f;
                globalMusicSource.loop = true;
            }

            if (activeAttackers > 0)
            {
                if (!globalVoiceSource.isPlaying && voiceClip != null)
                {
                    globalVoiceSource.clip = voiceClip;
                    globalVoiceSource.Play();
                }

                if (!globalMusicSource.isPlaying && musicClip != null)
                {
                    globalMusicSource.clip = musicClip;
                    globalMusicSource.Play();
                }
            }
            else
            {
                if (globalVoiceSource != null) globalVoiceSource.Stop();
                if (globalMusicSource != null) globalMusicSource.Stop();
            }
        }
    }
}