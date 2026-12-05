using System;
using System.Collections;
using TER.EnemyAI.Base;
using TER.Interaction;
using TER.Items;
using TER.UI.HealthBars;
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

        [Header("Line of Sight & Hiding")]
        [Tooltip("Layers that block proximity detection and melee strikes (e.g. Wall, Door, Wardrobes). Defaults automatically when unassigned.")]
        public LayerMask obstacleMask;
        [Tooltip("Eye height offset used for line-of-sight checks against wardrobes, doors, and walls.")]
        [Min(0.1f)] public float eyeHeight = 1.5f;

        [Header("Visuals & Animation")]
        [Tooltip("The MeshRenderer of the enemy to toggle visibility.")]
        public SkinnedMeshRenderer enemyRenderer;

        public Material[] originalMaterial;
        public Material[] transparentMaterial;

        [Header("Audio (2D Chase Sounds in Single-player)")]
        public AudioClip voiceClip;
        public AudioClip musicClip;

        [Header("3D Multiplayer Audio (Auto-created if unassigned)")]
        public AudioSource voice3DSource;
        public AudioSource chase3DSource;
        [SerializeField, Min(0.5f)] private float voiceMinDistance = 2.5f;
        [SerializeField, Min(1f)] private float voiceMaxDistance = 24f;
        [SerializeField, Min(0.5f)] private float chaseMinDistance = 3f;
        [SerializeField, Min(1f)] private float chaseMaxDistance = 20f;

        // Global Audio Management (Single-player only)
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
        private float nextRepathTime = 0f;
        private bool hasActiveSearchPoint = false;
        private Coroutine attackCoroutine;
        private DamageDealer cachedDamageDealer;
        private TER.EnemyAI.Networking.EnemyNetworkSync cachedNetSync;
        private HealthBarTarget cachedHealthBarTarget;
        private bool hasAppliedCloakVisual;
        private bool lastAppliedTrueForm;

        protected override bool ParticipatesInPatrolSeparation => true;
        protected override bool CanPlayHitReaction => base.CanPlayHitReaction && !isCurrentlyAttacking;

        protected override void Awake()
        {
            base.Awake();
            cachedDamageDealer = GetComponentInChildren<DamageDealer>(true);
            if (cachedDamageDealer != null)
            {
                cachedDamageDealer.damageOnTriggerEnter = false;
            }
            cachedNetSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
            cachedHealthBarTarget = GetComponentInChildren<HealthBarTarget>(true);

            if (obstacleMask.value == 0)
            {
                obstacleMask = LayerMask.GetMask("Wall", "Door", "Wardrobes", "Default");
            }

            // Suppress health bar immediately on spawn while cloaked so it never flashes for 1 frame.
            ApplyCloakAndHealthBarVisibility(currentState);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RadarSystem.OnRadarSignalBroadcast += HandleIncomingSignal;
            ApplyCloakAndHealthBarVisibility(currentState);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            RadarSystem.OnRadarSignalBroadcast -= HandleIncomingSignal;
            CancelPendingAttack();
            hasActiveSearchPoint = false;
            nextRepathTime = 0f;

            if (voice3DSource != null && voice3DSource.isPlaying) voice3DSource.Stop();
            if (chase3DSource != null && chase3DSource.isPlaying) chase3DSource.Stop();

            if (isContributingToAudio)
            {
                activeAttackers--;
                isContributingToAudio = false;
                EvaluateGlobalAudio();
            }
        }

        /// <summary>
        /// Ensures dedicated 3D AudioSources exist on this enemy for multiplayer spatial audio.
        /// </summary>
        public void ConfigureMultiplayerAudio()
        {
            if (voice3DSource == null)
                voice3DSource = GetOrCreateChild3DAudioSource("StaticVoice3D", voiceMinDistance, voiceMaxDistance, loop: false, audioType: AudioType.SFX);
            else
            {
                Configure3DAudioSource(voice3DSource, voiceMinDistance, voiceMaxDistance, loop: false);
                AudioManager.RegisterManagedSource(voice3DSource, AudioType.SFX);
            }

            if (chase3DSource == null)
                chase3DSource = GetOrCreateChild3DAudioSource("StaticChase3D", chaseMinDistance, chaseMaxDistance, loop: true, audioType: AudioType.BGM);
            else
            {
                Configure3DAudioSource(chase3DSource, chaseMinDistance, chaseMaxDistance, loop: true);
                AudioManager.RegisterManagedSource(chase3DSource, AudioType.BGM);
            }
        }

        private void UpdateMultiplayer3DAudio(bool isAttacking)
        {
            ConfigureMultiplayerAudio();

            if (isAttacking)
            {
                if (voiceClip != null && !voice3DSource.isPlaying)
                {
                    voice3DSource.clip = voiceClip;
                    voice3DSource.Play();
                }

                if (musicClip != null && !chase3DSource.isPlaying)
                {
                    chase3DSource.clip = musicClip;
                    chase3DSource.Play();
                }
            }
            else
            {
                if (voice3DSource != null && voice3DSource.isPlaying) voice3DSource.Stop();
                if (chase3DSource != null && chase3DSource.isPlaying) chase3DSource.Stop();
            }
        }

        public override void ChangeState(EnemyState newState)
        {
            EnemyState prevState = currentState;
            base.ChangeState(newState);
            ApplyCloakAndHealthBarVisibility(newState);

            if (newState == EnemyState.Idle && prevState == EnemyState.Searching)
            {
                // Disperse away from the radar search cluster and re-anchor territory at the dispersed destination.
                QueuePostDispersePatrol(estimatedPlayerPosition, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.4f);
                isWandering = false;
                hasActiveSearchPoint = false;
            }
            else if (newState == EnemyState.Searching)
            {
                hasActiveSearchPoint = false;
                ResetSmartPatrolState();
            }
            else if (newState == EnemyState.Estimating || newState == EnemyState.Approaching || newState == EnemyState.Attacking)
            {
                nextRepathTime = 0f;
                hasActiveSearchPoint = false;
                ResetSmartPatrolState();
            }

            if (IsMultiplayerActive)
            {
                UpdateMultiplayer3DAudio(newState == EnemyState.Attacking);
                return;
            }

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
                AudioManager.RegisterManagedSource(globalVoiceSource, AudioType.SFX, 1f);

                globalMusicSource = audioObj.AddComponent<AudioSource>();
                globalMusicSource.spatialBlend = 0f;
                globalMusicSource.loop = true;
                AudioManager.RegisterManagedSource(globalMusicSource, AudioType.BGM, 1f);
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
            // In multiplayer, EnemyNetworkSync aggregates Radar signals across all connected players on the Server.
            if (IsMultiplayerActive) return;

            isReceivingSignal = isActive;
            if (isActive) signalOrigin = origin;
        }

        /// <summary>
        /// Feeds Server-aggregated multiplayer Radar signal state directly without reflection.
        /// </summary>
        public void SetNetworkRadarSignal(bool isActive, Vector3 origin)
        {
            if (!IsServerOrOffline) return;

            isReceivingSignal = isActive;
            if (isActive) signalOrigin = origin;
        }

        /// <summary>
        /// Applies state-driven cloak visuals, health bar visibility, and 3D multiplayer audio on remote Clients
        /// without invoking server-only patrol/disperse side-effects.
        /// </summary>
        public void ApplyRemoteStatePresentation(EnemyState newState)
        {
            SetSyncedStateForClient(newState);
            ApplyCloakAndHealthBarVisibility(newState);
            if (IsMultiplayerActive)
            {
                UpdateMultiplayer3DAudio(newState == EnemyState.Attacking);
            }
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
                return;
            }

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

        private bool HasLineOfSightToPlayer()
        {
            if (playerTransform == null) return false;

            Vector3 origin = transform.position + Vector3.up * eyeHeight;
            Vector3 target = playerTransform.position + Vector3.up * eyeHeight;
            return HasBidirectionalLineOfSight(origin, target, obstacleMask, transform, playerTransform);
        }

        private void CheckProximityAttack()
        {
            if (playerTransform == null) return;

            if (IsPlayerDead())
            {
                if (currentState == EnemyState.Attacking)
                {
                    Vector3 deadPos = playerTransform.position;
                    ChangeState(EnemyState.Idle);
                    QueuePostDispersePatrol(deadPos, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.4f);
                    isWandering = false;
                }
                return;
            }

            float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);
            bool hasLineOfSight = distanceToPlayer <= proximityAttackRadius + 0.5f && HasLineOfSightToPlayer();

            // [FIX] Add a small hysteresis (buffer) to prevent rapid toggling between Attack and Search
            if (distanceToPlayer <= proximityAttackRadius && hasLineOfSight)
            {
                estimatedPlayerPosition = playerTransform.position;
                ChangeState(EnemyState.Attacking);
            }
            else if (currentState == EnemyState.Attacking &&
                     (distanceToPlayer > proximityAttackRadius + 0.5f || !hasLineOfSight))
            {
                // The +0.5f buffer ensures the enemy doesn't instantly cancel the attack if the player moves 0.1m away
                estimatedPlayerPosition = playerTransform.position;
                ChangeState(EnemyState.Searching);
            }
        }

        private void ProcessRadarSignal()
        {
            // Ignore radar signals when the currently targeted player is already dead (RadarSystem does not auto-disable on death).
            if (IsPlayerDead())
            {
                radarActiveDuration = 0f;
                trackingAccuracy = 0f;

                if (currentState == EnemyState.Estimating ||
                    currentState == EnemyState.Approaching ||
                    currentState == EnemyState.Searching ||
                    currentState == EnemyState.Attacking)
                {
                    Vector3 deadPos = playerTransform != null ? playerTransform.position : estimatedPlayerPosition;
                    ChangeState(EnemyState.Idle);
                    QueuePostDispersePatrol(deadPos, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.4f);
                    isWandering = false;
                }
                return;
            }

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
            float maxDist = Mathf.Max(4f, wanderRadius);
            float minDist = Mathf.Clamp(maxDist * 0.45f, 3f, maxDist);
            TickSmartPatrol(minDist, maxDist, patrolPauseMin, patrolPauseMax, out bool isPaused);
            isWandering = !isPaused;
        }

        private void ProcessEstimatingState()
        {
            agent.isStopped = true;
            UpdateEstimatedPosition();
        }

        private void ProcessApproachingState()
        {
            agent.isStopped = false;
            if (Time.time >= nextRepathTime)
            {
                UpdateEstimatedPosition();
                SetDestinationThrottled(estimatedPlayerPosition, ref nextRepathTime, 0.2f);
            }
        }

        private void ProcessSearchingState()
        {
            agent.isStopped = false;

            if (!hasActiveSearchPoint || HasReachedDestination())
            {
                bool picked = false;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    Vector2 offset2D = UnityEngine.Random.insideUnitCircle * blindSearchRadius;
                    Vector3 rawSearchPoint = new Vector3(
                        estimatedPlayerPosition.x + offset2D.x,
                        transform.position.y,
                        estimatedPlayerPosition.z + offset2D.y);

                    if (TrySampleCleanPoint(rawSearchPoint, 2.0f, out Vector3 cleanSearchPoint, usePatrolBudget: false))
                    {
                        agent.SetDestination(cleanSearchPoint);
                        hasActiveSearchPoint = true;
                        picked = true;
                        break;
                    }
                }

                if (!picked && TrySampleCleanPoint(estimatedPlayerPosition, 3.0f, out Vector3 fallbackPoint, usePatrolBudget: false))
                {
                    agent.SetDestination(fallbackPoint);
                    hasActiveSearchPoint = true;
                }
            }

            if (stateTime >= blindSearchDuration)
            {
                ChangeState(EnemyState.Idle);
            }
        }

        private void ProcessAttackingState()
        {
            if (playerTransform == null || IsPlayerDead())
            {
                ChangeState(EnemyState.Idle);
                return;
            }

            Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
            directionToPlayer.y = 0;

            if (directionToPlayer != Vector3.zero)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directionToPlayer), Time.deltaTime * 10f);
            }

            // [FIX] Enforce cooldown. The logic only allows triggering if enough time has passed.
            if (Time.time >= lastAttackTime + attackCooldown)
            {
                if (Vector3.Distance(transform.position, playerTransform.position) <= proximityAttackRadius &&
                    HasLineOfSightToPlayer())
                {
                    PerformAttack();
                }
            }
            else
            {
                // Keep pursuing player if on cooldown but still in attack range
                agent.isStopped = false;
                SetDestinationThrottled(playerTransform.position, ref nextRepathTime, 0.2f);
            }
        }

        private void PerformAttack()
        {
            lastAttackTime = Time.time;
            attackImpactTriggered = false;

            // [FIX] Halt movement entirely and lock state changes while attacking
            if (agent != null && agent.enabled && agent.isOnNavMesh)
                agent.isStopped = true;
            isCurrentlyAttacking = true;

            SetAttackAnimationSpeed(1f);
            if (enemyAnimator != null)
            {
                enemyAnimator.SetTrigger("Attack");
                Debug.Log($"[StaticDistanceEnemy] Triggered Attack Animation");
            }

            if (IsMultiplayerActive && IsServerOrOffline && cachedNetSync != null && cachedNetSync.IsSpawned)
            {
                cachedNetSync.TriggerAttackAnimClientRpc(1f);
            }

            if (attackCoroutine != null) StopCoroutine(attackCoroutine);
            attackCoroutine = StartCoroutine(AttackSequenceRoutine());
        }

        private IEnumerator AttackSequenceRoutine()
        {
            // Failsafe impact timing if the clip has no Animation Event.
            yield return new WaitForSeconds(0.5f);
            TriggerAttackImpact();

            yield return new WaitForSeconds(1.0f);
            UnlockAttackState();
            attackCoroutine = null;
        }

        private void CancelPendingAttack()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
            CancelInvoke(nameof(TriggerAttackImpact));
            CancelInvoke(nameof(UnlockAttackState));
            isCurrentlyAttacking = false;
            attackImpactTriggered = false;
        }

        /// <summary>
        /// Called strictly via Animation Event when the physical strike hits the apex.
        /// Ensure the DamageDealer component is attached to this enemy or its hand.
        /// </summary>
        public void TriggerAttackImpact()
        {
            // Animation Events fire on clients even when this behaviour is disabled; enforce Server authority.
            if (!IsServerOrOffline) return;

            if (attackImpactTriggered) return;
            attackImpactTriggered = true;

            if (currentState == EnemyState.Stun || currentState == EnemyState.Dead ||
                (healthComponent != null && healthComponent.IsDead) || IsPlayerDead()) return;

            if (playerTransform != null)
            {
                float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

                // [FIX] Slightly larger tolerance to ensure the hit registers even if the player steps back minimally
                if (distanceToPlayer <= proximityAttackRadius + 0.8f && HasLineOfSightToPlayer())
                {
                    if (cachedDamageDealer == null)
                    {
                        cachedDamageDealer = GetComponentInChildren<DamageDealer>(true);
                        if (cachedDamageDealer != null)
                        {
                            cachedDamageDealer.damageOnTriggerEnter = false;
                        }
                    }

                    if (cachedDamageDealer != null)
                    {
                        cachedDamageDealer.DealDamageTo(playerTransform.gameObject);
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

        public override void ApplyStun(float duration)
        {
            CancelPendingAttack();
            base.ApplyStun(duration);
        }

        protected override void HandleDeath()
        {
            CancelPendingAttack();
            base.HandleDeath();
            UpdateVisuals();
        }

        private void UpdateEstimatedPosition()
        {
            float inaccuracyMagnitude = 15f * (1f - trackingAccuracy);
            Vector3 noise = UnityEngine.Random.insideUnitSphere * inaccuracyMagnitude;
            noise.y = 0;

            estimatedPlayerPosition = signalOrigin + noise;
        }

        private void UpdateVisuals()
        {
            ApplyCloakAndHealthBarVisibility(currentState);
        }

        /// <summary>
        /// Synchronizes cloaked/revealed renderer materials and overhead health bar suppression for the given state.
        /// Called both locally and by EnemyNetworkSync on Multiplayer Clients.
        /// </summary>
        public void ApplyCloakAndHealthBarVisibility(EnemyState state)
        {
            bool shouldShowTrueForm = (state == EnemyState.Attacking || state == EnemyState.Dead);

            if (enemyRenderer != null && originalMaterial != null && transparentMaterial != null)
            {
                if (!enemyRenderer.enabled)
                    enemyRenderer.enabled = true;

                if (!hasAppliedCloakVisual || lastAppliedTrueForm != shouldShowTrueForm)
                {
                    enemyRenderer.materials = shouldShowTrueForm ? originalMaterial : transparentMaterial;
                    hasAppliedCloakVisual = true;
                    lastAppliedTrueForm = shouldShowTrueForm;
                }
            }

            if (cachedHealthBarTarget == null)
            {
                cachedHealthBarTarget = GetComponentInChildren<HealthBarTarget>(true);
            }

            if (cachedHealthBarTarget != null)
            {
                // Keep health bar hidden while cloaked so it cannot give away stealth position.
                bool shouldShowHealthBar = (state == EnemyState.Attacking || state == EnemyState.Stun);
                cachedHealthBarTarget.SetSuppressed(!shouldShowHealthBar);
            }
        }
    }
}