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

        [Header("Wander Settings (Idle)")]
        public float wanderRadius = 15f;
        public float wanderTime = 6f;
        public float idleWaitTime = 4f;
        private float wanderTimer = 0f;
        private bool isWandering = false;

        [Header("Proximity Attack & Combat")]
        public float proximityAttackRadius = 1.5f;
        public int attackDamage = 25;
        // [FIX] Cooldown should generally be longer than the attack animation duration
        public float attackCooldown = 2.0f;

        [Header("Visuals & Animation")]
        [Tooltip("The MeshRenderer of the enemy to toggle visibility.")]
        public SkinnedMeshRenderer enemyRenderer;

        [Tooltip("The Animator component attached to the visual model.")]
        private Animator animator;

        public Material[] originalMaterial;
        public Material[] transparentMaterial;

        [Header("Audio (2D Chase Sounds)")]
        public AudioClip voiceClip;
        public AudioClip musicClip;

        // Global Audio Management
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

        // [FIX] Flag to lock state transitions while an attack is actively executing
        private bool isCurrentlyAttacking = false;
        private bool attackImpactTriggered = false;

        protected override void Awake()
        {
            base.Awake();
            animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable()
        {
            base.OnEnable();
            RadarSystem.OnRadarSignalBroadcast += HandleIncomingSignal;
        }

        private void OnDisable()
        {
            base.OnDisable();
            RadarSystem.OnRadarSignalBroadcast -= HandleIncomingSignal;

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

        private void HandleIncomingSignal(bool isActive, Vector3 origin)
        {
            isReceivingSignal = isActive;
            if (isActive) signalOrigin = origin;
        }

        protected override void HandleStateMachine()
        {
            // [FIX] Prevent state changes if locked in an attack animation
            if (isCurrentlyAttacking)
            {
                // Force rotation towards player even while locked in attack state
                if (playerTransform != null)
                {
                    Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
                    directionToPlayer.y = 0;
                    if (directionToPlayer != Vector3.zero)
                    {
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directionToPlayer), Time.deltaTime * 10f);
                    }
                }
                UpdateVisuals();
                UpdateLocomotionAnimation();
                return;
            }

            CheckProximityAttack();

            if (currentState != EnemyState.Attacking)
            {
                ProcessRadarSignal();
            }

            UpdateVisuals();
            UpdateLocomotionAnimation();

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

            // [FIX] Add a small hysteresis (buffer) to prevent rapid toggling between Attack and Search
            if (distanceToPlayer <= proximityAttackRadius)
            {
                estimatedPlayerPosition = playerTransform.position;
                ChangeState(EnemyState.Attacking);
            }
            else if (currentState == EnemyState.Attacking && distanceToPlayer > proximityAttackRadius + 0.5f)
            {
                // The +0.5f buffer ensures the enemy doesn't instantly cancel the attack if the player moves 0.1m away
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
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0)
            {
                isWandering = !isWandering;
                wanderTimer = isWandering ? wanderTime : idleWaitTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + UnityEngine.Random.insideUnitSphere * wanderRadius;
                    if (UnityEngine.AI.NavMesh.SamplePosition(randomPoint, out UnityEngine.AI.NavMeshHit hit, wanderRadius, UnityEngine.AI.NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }
        }

        private void ProcessEstimatingState()
        {
            agent.isStopped = true;
            UpdateEstimatedPosition();
        }

        private void ProcessApproachingState()
        {
            agent.isStopped = false;
            UpdateEstimatedPosition();
            agent.SetDestination(estimatedPlayerPosition);
        }

        private void ProcessSearchingState()
        {
            agent.isStopped = false;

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
            if (playerTransform != null)
            {
                Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
                directionToPlayer.y = 0;

                if (directionToPlayer != Vector3.zero)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directionToPlayer), Time.deltaTime * 10f);
                }

                // [FIX] Enforce cooldown. The logic only allows triggering if enough time has passed.
                if (Time.time >= lastAttackTime + attackCooldown)
                {
                    if (Vector3.Distance(transform.position, playerTransform.position) <= proximityAttackRadius)
                    {
                        PerformAttack();
                    }
                }
                else
                {
                    // Keep pursuing player if on cooldown but still in attack range
                    agent.isStopped = false;
                    agent.SetDestination(playerTransform.position);
                }
            }
        }

        private void PerformAttack()
        {
            lastAttackTime = Time.time;
            attackImpactTriggered = false;

            // [FIX] Halt movement entirely and lock state changes while attacking
            agent.isStopped = true;
            isCurrentlyAttacking = true;

            if (animator != null)
            {
                animator.SetTrigger("Attack");
                Debug.Log($"[StaticDistanceEnemy] Triggered Attack Animation");
            }

            // Failsafe: Nếu clip animation chưa gắn Animation Event thì tự động gây damage tại thời điểm vung tay (0.5s)
            Invoke(nameof(TriggerAttackImpact), 0.5f);

            // [FIX] Failsafe: Unlock the attack state after a reasonable duration
            // This prevents soft-locks if the Animator fails to exit the attack state.
            // Ideally, this is unlocked via an Animation Event at the end of the swing.
            Invoke(nameof(UnlockAttackState), 1.5f);
        }

        /// <summary>
        /// Called strictly via Animation Event when the physical strike hits the apex.
        /// Ensure the DamageDealer component is attached to this enemy or its hand.
        /// </summary>
        public void TriggerAttackImpact()
        {
            if (attackImpactTriggered) return;
            attackImpactTriggered = true;

            if (currentState == EnemyState.Stun || currentState == EnemyState.Dead ||
                (healthComponent != null && healthComponent.IsDead)) return;

            if (playerTransform != null)
            {
                float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

                // [FIX] Slightly larger tolerance to ensure the hit registers even if the player steps back minimally
                if (distanceToPlayer <= proximityAttackRadius + 0.8f)
                {
                    var damageDealer = GetComponentInChildren<DamageDealer>();
                    if (damageDealer != null)
                    {
                        damageDealer.DealDamageTo(playerTransform.gameObject);
                        Debug.Log("[StaticDistanceEnemy] Strike landed! Damage dealt.");
                    }
                    else
                    {
                        Debug.LogWarning("[StaticDistanceEnemy] Missing DamageDealer component!");
                    }
                }
            }
        }

        // --- NEW METHOD: Unlocks the AI when the attack is finished ---
        private void UnlockAttackState()
        {
            isCurrentlyAttacking = false;
            attackImpactTriggered = false;
            // The agent will naturally resume chasing in the next HandleStateMachine loop
        }

        private void UpdateEstimatedPosition()
        {
            float inaccuracyMagnitude = 15f * (1f - trackingAccuracy);
            Vector3 noise = UnityEngine.Random.insideUnitSphere * inaccuracyMagnitude;
            noise.y = 0;

            estimatedPlayerPosition = signalOrigin + noise;
        }

        private void UpdateLocomotionAnimation()
        {
            if (animator != null)
            {
                float currentSpeed = agent.velocity.magnitude;
                animator.SetFloat("Speed", currentSpeed, 0.1f, Time.deltaTime);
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