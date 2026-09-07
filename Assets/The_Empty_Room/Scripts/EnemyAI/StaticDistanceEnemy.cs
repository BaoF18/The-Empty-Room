using System;
using TER.EnemyAI.Base;
using TER.Interaction;
using TER.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace TER.EnemyAI
{
    public class StaticDistanceEnemy : EnemyBase
    {
        [Header("Static Distance Parameters")]
        public float signalThresholdToEstimate = 1.0f;
        public float signalThresholdToApproach = 3.0f;
        public float signalThresholdToChase = 5.0f;
        public float blindSearchRadius = 8.0f;
        public float blindSearchDuration = 6.0f;

        [Header("Proximity Attack & Combat")]
        public float proximityAttackRadius = 1.5f;
        public int attackDamage = 25;
        public float attackCooldown = 2.0f;

        [Header("Visuals & Animation")]
        [Tooltip("The MeshRenderer of the enemy to toggle visibility.")]
        public SkinnedMeshRenderer enemyRenderer;
        private Animator animator;
        public Material[] originalMaterial; 
        public Material[] transparentMaterial; 

        [Header("Audio (2D Chase Sounds)")]
        public AudioClip voiceClip;
        public AudioClip musicClip;

        // Global Audio Management for all StaticDistanceEnemies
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

        private void OnEnable()
        {
            RadarSystem.OnRadarSignalBroadcast += HandleIncomingSignal;
        }

        private void OnDisable()
        {
            RadarSystem.OnRadarSignalBroadcast -= HandleIncomingSignal;

            // Failsafe: If enemy is destroyed/disabled while attacking, remove its contribution
            if (isContributingToAudio)
            {
                activeAttackers--;
                isContributingToAudio = false;
                EvaluateGlobalAudio();
            }
        }

        public override void ChangeState(EnemyState newState)
        {
            base.ChangeState(newState);

            // Trigger global 2D audio ONLY when entering or leaving the Attacking state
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

        private void EvaluateGlobalAudio()
        {
            // Initialize global audio sources dynamically if they don't exist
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

            // Play or Stop based on active attackers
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

        private void HandleIncomingSignal(bool isActive, Vector3 origin)
        {
            isReceivingSignal = isActive;
            if (isActive)
            {
                signalOrigin = origin;
            }
        }

        protected override void HandleStateMachine()
        {
            CheckProximityAttack();

            if (currentState != EnemyState.Attacking)
            {
                ProcessRadarSignal();
            }

            UpdateVisuals();

            switch (currentState)
            {
                case EnemyState.Idle:
                    ProcessIdleState();
                    break;
                case EnemyState.Estimating:
                    ProcessEstimatingState();
                    break;
                case EnemyState.Approaching:
                    ProcessApproachingState();
                    break;
                case EnemyState.Searching:
                    ProcessSearchingState();
                    break;
                case EnemyState.Attacking:
                    ProcessAttackingState();
                    break;
            }
        }

        private void CheckProximityAttack()
        {
            if (playerTransform == null) return;

            float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

            if (distanceToPlayer <= proximityAttackRadius)
            {
                estimatedPlayerPosition = playerTransform.position;
                ChangeState(EnemyState.Attacking);
            }
            else if (currentState == EnemyState.Attacking && distanceToPlayer > proximityAttackRadius)
            {
                estimatedPlayerPosition = playerTransform.position;
                ChangeState(EnemyState.Searching);
            }
        }

        private void ProcessRadarSignal()
        {
            if (isReceivingSignal)
            {
                radarActiveDuration += Time.deltaTime;
                trackingAccuracy = Mathf.Clamp01(radarActiveDuration / signalThresholdToChase);

                if (currentState == EnemyState.Idle || currentState == EnemyState.Searching)
                {
                    ChangeState(EnemyState.Estimating);
                }

                if (currentState == EnemyState.Estimating && radarActiveDuration >= signalThresholdToApproach)
                {
                    ChangeState(EnemyState.Approaching);
                }
            }
            else
            {
                radarActiveDuration = 0f;
                trackingAccuracy = 0f;

                if (currentState == EnemyState.Estimating || currentState == EnemyState.Approaching)
                {
                    ChangeState(EnemyState.Searching);
                }
            }
        }

        private void ProcessIdleState()
        {
            agent.isStopped = true;
            UpdateAnimation(0f);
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
                Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * blindSearchRadius;
                randomOffset.y = 0;
                Vector3 searchPoint = estimatedPlayerPosition + randomOffset;
                agent.SetDestination(searchPoint);
            }

            if (stateTime >= blindSearchDuration)
            {
                ChangeState(EnemyState.Idle);
            }
        }

        private void ProcessAttackingState()
        {
            agent.isStopped = false;
            UpdateAnimation(1f);

            if (playerTransform != null)
            {
                agent.SetDestination(playerTransform.position);

                Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
                directionToPlayer.y = 0;

                if (directionToPlayer != Vector3.zero)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directionToPlayer), Time.deltaTime * 10f);
                }

                if (Time.time >= lastAttackTime + attackCooldown)
                {
                    if (Vector3.Distance(transform.position, playerTransform.position) <= agent.stoppingDistance + 0.5f)
                    {
                        PerformAttack();
                    }
                }
            }
        }

        private void PerformAttack()
        {
            lastAttackTime = Time.time;

            if (animator != null)
            {
                animator.SetTrigger("Attack");
            }

            var playerHealth = playerTransform.GetComponent<Collider>();
            if (playerHealth != null)
            {
                playerHealth.SendMessage("TakeDamage", attackDamage, SendMessageOptions.DontRequireReceiver);
            }
        }

        private void UpdateEstimatedPosition()
        {
            float inaccuracyMagnitude = 15f * (1f - trackingAccuracy);
            Vector3 noise = UnityEngine.Random.insideUnitSphere * inaccuracyMagnitude;
            noise.y = 0;

            estimatedPlayerPosition = signalOrigin + noise;
        }

        private void UpdateAnimation(float speed)
        {
            if (animator != null)
            {
                animator.SetFloat("Speed", speed, 0.1f, Time.deltaTime);
            }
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

    }
}