using System;
using System.Collections;
using TER.EnemyAI.Base;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI
{
    /// <summary>
    /// Individual enemy entity for the Night Parade blackout event (singleplayer-only).
    /// Inherits from EnemyBase and reuses NavMeshAgent, HealthComponent, and DamageDealer.
    /// Drives animations directly from code without requiring Animation Events.
    /// </summary>
    public class NightParadeEnemy : EnemyBase
    {
        public event Action<NightParadeEnemy> OnRemovedFromWorld;

        [Header("Movement & Roaming")]
        [Tooltip("Movement speed while patrolling or wandering when not actively chasing.")]
        public float patrolSpeed = 2.6f;

        [Tooltip("Movement speed while chasing the player.")]
        public float chaseSpeed = 5.4f;

        [Tooltip("Radius used to sample random NavMesh wander destinations.")]
        public float wanderRadius = 18f;

        [Tooltip("Minimum and maximum idle pause duration after reaching a wander point.")]
        public float wanderPauseMin = 0.6f;
        public float wanderPauseMax = 1.8f;

        [Tooltip("NavMesh destination refresh interval (seconds) during chase to reduce CPU load in large swarms.")]
        [Min(0.05f)]
        public float repathInterval = 0.2f;

        [Header("Global Hunt & Wardrobe Hiding (ShadowDiver Style)")]
        [Tooltip("Horizontal distance threshold where global auto-tracking switches to direct line-of-sight checks (similar to ShadowDiverEnemy.stopAutoTrackDistance).")]
        public float stopAutoTrackDistance = 15f;

        [Tooltip("Layers that block line of sight (walls, doors, wardrobes). Defaults to Wall, Default, Environment, Wardrobes, and Door when set to Nothing.")]
        public LayerMask obstacleMask;

        [Tooltip("Vertical eye offset used for line-of-sight raycasts.")]
        public float eyeHeight = 1.5f;

        [Tooltip("Duration (seconds) to search around the last known position (e.g. near a wardrobe) before giving up and wandering away.")]
        public float searchDuration = 4f;

        [Tooltip("Radius around the last known position used while searching for a hidden player.")]
        public float searchRadius = 5f;

        [Tooltip("Preferred minimum distance to move away from the last known position after losing the player.")]
        public float evadeWalkAwayMinDistance = 10f;

        [Tooltip("OFF (ShadowDiverEnemy style): After the player successfully hides, this enemy keeps wandering elsewhere until it regains direct line of sight. ON: Resumes global tracking after evadeWanderDuration.")]
        public bool resumeGlobalHuntAfterEvade = false;

        [Tooltip("Minimum wander duration (seconds) before resuming global hunt when Resume Global Hunt After Evade is enabled.")]
        public float evadeWanderDuration = 8f;

        [Tooltip("Line-of-sight evaluation interval (seconds).")]
        [Min(0.05f)]
        public float lineOfSightCheckInterval = 0.15f;

        [Header("Melee Combat (Code-Driven, No Animation Events)")]
        [Tooltip("Distance at which the enemy initiates a melee attack.")]
        public float attackRange = 1.8f;

        [Tooltip("Maximum distance allowed for the strike to land at impact time (slightly larger than attackRange).")]
        public float attackHitRange = 2.5f;

        [Tooltip("Delay (seconds) from attack animation start until melee damage is evaluated.")]
        [Min(0f)]
        public float attackImpactDelay = 0.45f;

        [Tooltip("Fallback attack lock duration (seconds) when clip length cannot be read from the Animator.")]
        [Min(0.1f)]
        public float attackAnimDuration = 1.1f;

        [Tooltip("Automatically match attack lock duration to the active Animator clip length when available.")]
        public bool useAnimatorClipLength = true;

        [Tooltip("Cooldown (seconds) between melee attacks.")]
        public float attackCooldown = 1.5f;

        [Tooltip("Fallback damage if no DamageDealer is attached. When using DamageDealer, disable damageOnTriggerEnter on it.")]
        public float fallbackAttackDamage = 20f;

        [Tooltip("Rotation speed toward the player during close approach and attacks.")]
        public float turnSpeed = 10f;

        [Header("Animation (Direct Code Playback)")]
        [Tooltip("Animator on the model hierarchy. Auto-resolved via GetComponentInChildren when unassigned.")]
        public Animator animator;

        [Tooltip("Cross-fade blend duration (seconds) between animation states. Set to 0 for immediate Play.")]
        [Min(0f)]
        public float animCrossFadeDuration = 0.12f;

        public string idleAnimState = "Idle";
        public string fallbackIdleAnimState = "Stand";
        public string walkAnimState = "Walking";
        public string runAnimState = "Running";
        public string attackAnimState = "JumpAttack";
        public string gotHitAnimState = "GotHit";
        public string dieAnimState = "Die";
        public string altDieAnimState = "Die1";

        [Tooltip("Play the GotHit animation when taking damage (does not interrupt an active attack).")]
        public bool playGotHitAnimation = true;
        public float gotHitAnimLockDuration = 0.3f;

        [Header("Death & Event Despawn")]
        [Tooltip("Delay (seconds) to allow the death animation to play before destroying the GameObject.")]
        [Min(0f)]
        public float deathDespawnDelay = 2.2f;

        [Tooltip("Optional VFX prefab spawned when this enemy vanishes at the end of the blackout event.")]
        public GameObject eventDespawnVfxPrefab;

        [Header("Audio")]
        public AudioSource audioSource;
        public AudioClip spotPlayerClip;
        public AudioClip attackClip;
        public AudioClip gotHitClip;
        public AudioClip deathClip;
        public AudioClip eventDespawnClip;

        // Cached references
        private DamageDealer damageDealer;
        private HealthComponent playerHealth;

        // Pre-hashed animation states
        private int idleHash;
        private int fallbackIdleHash;
        private int walkHash;
        private int runHash;
        private int attackHash;
        private int gotHitHash;
        private int dieHash;
        private int altDieHash;
        private int currentAnimHash;

        // Runtime AI state
        private Vector3 lastKnownPlayerPos;
        private bool hasLastKnownPlayerPos;
        private bool reachedLastKnownPos;
        private float searchAroundTimer;
        private bool cachedCanSeePlayer;
        private bool hasEvadedPlayer;
        private float evadeWanderTimer;
        private float lineOfSightTimer;
        private float repathTimer;
        private float wanderPauseTimer;
        private float playerRetryTimer;
        private float lastAttackTime = -99f;
        private float gotHitLockTimer;
        private bool hasWanderTarget;
        private bool isAttacking;
        private bool isDespawning;
        private bool notifiedRemoval;

        private Coroutine attackCoroutine;
        private Coroutine deathCoroutine;

        protected override void Awake()
        {
            base.Awake();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer == null)
                damageDealer = GetComponent<DamageDealer>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            if (obstacleMask == 0)
            {
                obstacleMask = LayerMask.GetMask("Wall", "Default", "Environment", "Wardrobes", "Door");
            }

            CacheAnimationHashes();
        }

        protected override void OnEnable()
        {
            base.OnEnable();

            if (healthComponent != null)
            {
                healthComponent.OnTakeDamage.AddListener(HandleTakeDamage);
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();

            if (healthComponent != null)
            {
                healthComponent.OnTakeDamage.RemoveListener(HandleTakeDamage);
            }

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            StopActiveCombatCoroutines();
        }

        protected override void Start()
        {
            base.Start();
            BindPlayerHealth();

            // Stagger timers so a large swarm doesn't raycast/repath on the exact same frame
            lineOfSightTimer = UnityEngine.Random.Range(0f, lineOfSightCheckInterval);
            repathTimer = UnityEngine.Random.Range(0f, repathInterval);
            wanderPauseTimer = 0f;
            hasEvadedPlayer = false;
            hasLastKnownPlayerPos = false;

            if (patrolSpeed <= 0.1f) patrolSpeed = moveSpeed;
            if (chaseSpeed <= 0.1f) chaseSpeed = Mathf.Max(patrolSpeed, moveSpeed);

            // Immediately converge on the player from all directions when spawned during blackout
            ChangeState(IsPlayerAlive() ? EnemyState.Chasing : EnemyState.Patrol);
        }

        public override void SetGddSpeed(float speed)
        {
            base.SetGddSpeed(speed);
            chaseSpeed = Mathf.Max(0.1f, speed);
            patrolSpeed = Mathf.Min(patrolSpeed, chaseSpeed);
        }

        public override void ChangeState(EnemyState newState)
        {
            if (currentState == newState) return;
            base.ChangeState(newState);

            switch (newState)
            {
                case EnemyState.Idle:
                    SetAgentSpeed(patrolSpeed);
                    SetAgentStopped(true);
                    PlayIdleAnimation();
                    break;

                case EnemyState.Patrol:
                    hasWanderTarget = false;
                    wanderPauseTimer = 0f;
                    SetAgentSpeed(patrolSpeed);
                    SetAgentStopped(false);
                    break;

                case EnemyState.Searching:
                    reachedLastKnownPos = false;
                    searchAroundTimer = 0f;
                    SetAgentSpeed(chaseSpeed);
                    SetAgentStopped(false);
                    if (hasLastKnownPlayerPos)
                        TrySetDestination(lastKnownPlayerPos);
                    PlayAnimState(runHash);
                    break;

                case EnemyState.Chasing:
                    hasEvadedPlayer = false;
                    SetAgentSpeed(chaseSpeed);
                    SetAgentStopped(false);
                    repathTimer = 0f;
                    if (previousState == EnemyState.Patrol || previousState == EnemyState.Searching)
                        PlayOneShot(spotPlayerClip);
                    PlayAnimState(runHash);
                    break;

                case EnemyState.Attacking:
                    SetAgentStopped(true);
                    break;

                case EnemyState.Stun:
                    PlayIdleAnimation();
                    break;
            }
        }

        protected override void HandleStateMachine()
        {
            if (isDespawning) return;

            if (gotHitLockTimer > 0f)
                gotHitLockTimer -= Time.deltaTime;

            EnsurePlayerReference();

            if (isAttacking)
            {
                FacePlayerSmooth();
                return;
            }

            lineOfSightTimer -= Time.deltaTime;
            if (lineOfSightTimer <= 0f)
            {
                lineOfSightTimer = lineOfSightCheckInterval;
                EvaluateLineOfSightAndTransitions();
            }

            switch (currentState)
            {
                case EnemyState.Idle:
                    if (IsPlayerAlive() && !hasEvadedPlayer)
                        ChangeState(EnemyState.Chasing);
                    else
                        ChangeState(EnemyState.Patrol);
                    break;

                case EnemyState.Patrol:
                    ProcessPatrolState();
                    break;

                case EnemyState.Searching:
                    ProcessSearchingState();
                    break;

                case EnemyState.Chasing:
                    ProcessChasingState();
                    break;

                case EnemyState.Attacking:
                    // Failsafe: if state is Attacking without active attack coroutine, resume chasing
                    ChangeState(EnemyState.Chasing);
                    break;
            }
        }

        #region State Processing

        private void ProcessPatrolState()
        {
            if (!IsAgentReady()) return;

            if (hasEvadedPlayer && resumeGlobalHuntAfterEvade && IsPlayerAlive())
            {
                evadeWanderTimer -= Time.deltaTime;
                if (evadeWanderTimer <= 0f)
                {
                    ChangeState(EnemyState.Chasing);
                    return;
                }
            }

            if (!hasWanderTarget)
            {
                if (wanderPauseTimer > 0f)
                {
                    wanderPauseTimer -= Time.deltaTime;
                    SetAgentStopped(true);
                    if (gotHitLockTimer <= 0f) PlayIdleAnimation();
                    return;
                }

                bool picked = hasEvadedPlayer && hasLastKnownPlayerPos
                    ? TryPickWanderDestinationAwayFrom(lastKnownPlayerPos, out Vector3 dest)
                    : TryPickWanderDestination(out dest);

                if (picked)
                {
                    hasWanderTarget = true;
                    SetAgentSpeed(patrolSpeed);
                    SetAgentStopped(false);
                    agent.SetDestination(dest);
                    if (gotHitLockTimer <= 0f) PlayAnimState(walkHash);
                }
                else
                {
                    wanderPauseTimer = 0.5f;
                    if (gotHitLockTimer <= 0f) PlayIdleAnimation();
                }
                return;
            }

            if (!agent.pathPending && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, 0.75f))
            {
                hasWanderTarget = false;
                wanderPauseTimer = UnityEngine.Random.Range(wanderPauseMin, wanderPauseMax);
                SetAgentStopped(true);
                if (gotHitLockTimer <= 0f) PlayIdleAnimation();
            }
            else if (gotHitLockTimer <= 0f)
            {
                PlayLocomotionByVelocity(walkHash);
            }
        }

        private void ProcessSearchingState()
        {
            if (!IsAgentReady()) return;

            if (!reachedLastKnownPos)
            {
                // Reach the last known position (e.g. outside a wardrobe) before starting the local search timer
                bool arrived = !agent.pathPending && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, 1.5f);
                bool timedOutApproaching = stateTime >= searchDuration + 8f;

                if (arrived || timedOutApproaching)
                {
                    reachedLastKnownPos = true;
                    searchAroundTimer = 0f;
                    SetAgentSpeed(patrolSpeed);
                }
                else
                {
                    if (gotHitLockTimer <= 0f)
                        PlayLocomotionByVelocity(runHash);
                    return;
                }
            }

            searchAroundTimer += Time.deltaTime;
            if (searchAroundTimer >= searchDuration)
            {
                // Local search finished without sighting the player; evade succeeded, wander away
                hasEvadedPlayer = true;
                evadeWanderTimer = evadeWanderDuration;
                ChangeState(EnemyState.Patrol);
                return;
            }

            if (!agent.pathPending && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, 1.25f))
            {
                Vector3 center = hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position;
                if (TrySampleNearbyPoint(center, searchRadius, out Vector3 searchPoint))
                {
                    agent.SetDestination(searchPoint);
                }
            }

            if (gotHitLockTimer <= 0f)
                PlayLocomotionByVelocity(walkHash);
        }

        private void ProcessChasingState()
        {
            if (!IsPlayerAlive())
            {
                ChangeState(EnemyState.Patrol);
                return;
            }

            Vector3 toPlayer = playerTransform.position - transform.position;
            float sqrDist = toPlayer.sqrMagnitude;

            // Only attack when within attackRange and with unobstructed line of sight (prevents hitting through wardrobes/doors)
            if (sqrDist <= attackRange * attackRange && HasLineOfSightToPlayer())
            {
                FacePlayerSmooth();
                if (Time.time >= lastAttackTime + attackCooldown)
                {
                    StartAttack();
                }
                else
                {
                    SetAgentStopped(true);
                    if (gotHitLockTimer <= 0f) PlayIdleAnimation();
                }
                return;
            }

            if (IsAgentReady())
            {
                SetAgentStopped(false);
                SetAgentSpeed(chaseSpeed);

                repathTimer -= Time.deltaTime;
                if (repathTimer <= 0f)
                {
                    repathTimer = repathInterval;
                    agent.SetDestination(playerTransform.position);
                }
            }

            if (gotHitLockTimer <= 0f)
                PlayLocomotionByVelocity(runHash);
        }

        #endregion

        #region Global Hunt & Wardrobe Line-of-Sight

        private void EvaluateLineOfSightAndTransitions()
        {
            if (!IsPlayerAlive())
            {
                cachedCanSeePlayer = false;
                if (currentState == EnemyState.Chasing || currentState == EnemyState.Searching)
                    ChangeState(EnemyState.Patrol);
                return;
            }

            float flatSqrDist = GetFlatSqrDistance(transform.position, playerTransform.position);
            float autoTrackSqr = stopAutoTrackDistance * stopAutoTrackDistance;
            bool inSensoryRange = flatSqrDist <= autoTrackSqr;

            if (currentState == EnemyState.Chasing)
            {
                // Phase 1: Outside stopAutoTrackDistance, converge on the player globally
                if (!inSensoryRange)
                {
                    cachedCanSeePlayer = false;
                    return;
                }

                // Phase 2: Within stopAutoTrackDistance, require direct line of sight (blocked by wardrobes, walls, or doors)
                cachedCanSeePlayer = HasLineOfSightToPlayer();
                if (cachedCanSeePlayer)
                {
                    lastKnownPlayerPos = playerTransform.position;
                    hasLastKnownPlayerPos = true;
                }
                else
                {
                    // Player is hidden or occluded; move to the last known position to search before wandering away
                    if (!hasLastKnownPlayerPos)
                    {
                        lastKnownPlayerPos = playerTransform.position;
                        hasLastKnownPlayerPos = true;
                    }

                    ChangeState(EnemyState.Searching);
                }
                return;
            }

            // While searching or patrolling, only resume chasing if direct line of sight is re-established
            if (inSensoryRange)
            {
                cachedCanSeePlayer = HasLineOfSightToPlayer();
                if (cachedCanSeePlayer)
                {
                    lastKnownPlayerPos = playerTransform.position;
                    hasLastKnownPlayerPos = true;
                    ChangeState(EnemyState.Chasing);
                }
            }
            else
            {
                cachedCanSeePlayer = false;
            }
        }

        private static float GetFlatSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        private bool HasLineOfSightToPlayer()
        {
            if (playerTransform == null) return false;

            Vector3 origin = transform.position + Vector3.up * eyeHeight;
            Vector3 target = playerTransform.position + Vector3.up * eyeHeight;
            Vector3 dir = target - origin;
            float dist = dir.magnitude;
            if (dist <= 0.05f) return true;

            if (Physics.Raycast(origin, dir / dist, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform == transform)
                    return true;
                if (hit.collider.transform.IsChildOf(playerTransform) || hit.collider.transform == playerTransform)
                    return true;

                return false;
            }

            return true;
        }

        #endregion

        #region Melee Attack

        private void StartAttack()
        {
            if (isAttacking || isDespawning || IsDeadOrStunned()) return;

            StopActiveCombatCoroutines();
            attackCoroutine = StartCoroutine(AttackRoutine());
        }

        private IEnumerator AttackRoutine()
        {
            isAttacking = true;
            lastAttackTime = Time.time;
            ChangeState(EnemyState.Attacking);

            PlayAnimState(attackHash, forceRestart: true);
            PlayOneShot(attackClip);

            float totalDuration = ResolveAttackDuration();
            float impactTime = Mathf.Clamp(attackImpactDelay, 0f, totalDuration);

            // Wind-up phase before hit impact
            float elapsed = 0f;
            while (elapsed < impactTime)
            {
                if (isDespawning || IsDeadOrStunned())
                {
                    isAttacking = false;
                    attackCoroutine = null;
                    yield break;
                }

                FacePlayerSmooth();
                elapsed += Time.deltaTime;
                yield return null;
            }

            // Apply melee hit at impact window
            TryDealMeleeDamage();

            // Recovery phase until attack animation finishes
            float remaining = Mathf.Max(0f, totalDuration - impactTime);
            elapsed = 0f;
            while (elapsed < remaining)
            {
                if (isDespawning || IsDeadOrStunned())
                {
                    isAttacking = false;
                    attackCoroutine = null;
                    yield break;
                }

                FacePlayerSmooth();
                elapsed += Time.deltaTime;
                yield return null;
            }

            isAttacking = false;
            attackCoroutine = null;

            if (!isDespawning && !IsDeadOrStunned())
            {
                ChangeState(IsPlayerAlive() ? EnemyState.Chasing : EnemyState.Patrol);
            }
        }

        private void TryDealMeleeDamage()
        {
            if (isDespawning || IsDeadOrStunned() || !IsPlayerAlive()) return;

            float sqrDist = (playerTransform.position - transform.position).sqrMagnitude;
            if (sqrDist > attackHitRange * attackHitRange) return;

            // Re-verify line of sight at impact time to prevent hitting through closed wardrobe doors
            if (!HasLineOfSightToPlayer()) return;

            if (damageDealer != null)
            {
                damageDealer.DealDamageTo(playerTransform.gameObject);
            }
            else if (fallbackAttackDamage > 0f)
            {
                IDamageable damageable = playerTransform.GetComponent<IDamageable>();
                if (damageable == null)
                    damageable = playerTransform.GetComponentInParent<IDamageable>();

                damageable?.TakeDamage(fallbackAttackDamage, gameObject);
            }
        }

        private float ResolveAttackDuration()
        {
            float duration = attackAnimDuration;
            if (!useAnimatorClipLength || animator == null || !animator.isActiveAndEnabled)
                return duration;

            AnimatorClipInfo[] clips = animator.GetNextAnimatorClipInfo(0);
            if (clips == null || clips.Length == 0)
                clips = animator.GetCurrentAnimatorClipInfo(0);

            if (clips != null && clips.Length > 0 && clips[0].clip != null && clips[0].clip.length > 0.05f)
            {
                duration = clips[0].clip.length;
            }

            return Mathf.Max(0.15f, duration);
        }

        #endregion

        #region Damage, Stun, Death & Event Despawn

        private void HandleTakeDamage()
        {
            if (isDespawning || currentState == EnemyState.Dead) return;

            PlayOneShot(gotHitClip);

            if (playGotHitAnimation && !isAttacking && currentState != EnemyState.Stun && HasAnimState(gotHitHash))
            {
                gotHitLockTimer = gotHitAnimLockDuration;
                PlayAnimState(gotHitHash, forceRestart: true);
            }
        }

        public override void ApplyStun(float duration)
        {
            if (isDespawning || currentState == EnemyState.Dead) return;

            StopActiveCombatCoroutines();
            isAttacking = false;
            gotHitLockTimer = 0f;

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            base.ApplyStun(duration);
        }

        protected override void HandleDeath()
        {
            if (currentState == EnemyState.Dead) return;

            ChangeState(EnemyState.Dead);
            StopAllCoroutines();
            attackCoroutine = null;
            isAttacking = false;

            DisableNavigationAndColliders();

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();
            PlayOneShot(deathClip);

            PlayDeathAnimation();
            NotifyRemovedOnce();

            if (deathDespawnDelay <= 0f)
            {
                Destroy(gameObject);
            }
            else
            {
                deathCoroutine = StartCoroutine(DeathDespawnRoutine());
            }
        }

        /// <summary>
        /// Called by NightParadeDirector when map lights restore and the blackout event ends.
        /// </summary>
        public void DespawnByEvent()
        {
            if (isDespawning) return;
            isDespawning = true;

            StopAllCoroutines();
            attackCoroutine = null;
            deathCoroutine = null;
            isAttacking = false;

            ChangeState(EnemyState.Dead);
            DisableNavigationAndColliders();

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            if (eventDespawnClip != null)
                AudioSource.PlayClipAtPoint(eventDespawnClip, transform.position);

            if (eventDespawnVfxPrefab != null)
                Instantiate(eventDespawnVfxPrefab, transform.position, transform.rotation);

            NotifyRemovedOnce();
            Destroy(gameObject);
        }

        private IEnumerator DeathDespawnRoutine()
        {
            yield return new WaitForSeconds(deathDespawnDelay);
            Destroy(gameObject);
        }

        private void DisableNavigationAndColliders()
        {
            if (agent != null)
            {
                if (agent.isActiveAndEnabled && agent.isOnNavMesh)
                    agent.isStopped = true;
                agent.enabled = false;
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                    colliders[i].enabled = false;
            }
        }

        private void NotifyRemovedOnce()
        {
            if (notifiedRemoval) return;
            notifiedRemoval = true;
            OnRemovedFromWorld?.Invoke(this);
        }

        #endregion

        #region Animation & Utility Helpers

        private void CacheAnimationHashes()
        {
            idleHash = HashOrZero(idleAnimState);
            fallbackIdleHash = HashOrZero(fallbackIdleAnimState);
            walkHash = HashOrZero(walkAnimState);
            runHash = HashOrZero(runAnimState);
            attackHash = HashOrZero(attackAnimState);
            gotHitHash = HashOrZero(gotHitAnimState);
            dieHash = HashOrZero(dieAnimState);
            altDieHash = HashOrZero(altDieAnimState);
        }

        private static int HashOrZero(string stateName)
        {
            return string.IsNullOrWhiteSpace(stateName) ? 0 : Animator.StringToHash(stateName);
        }

        private bool HasAnimState(int stateHash)
        {
            return stateHash != 0 && animator != null && animator.isActiveAndEnabled && animator.HasState(0, stateHash);
        }

        private void PlayIdleAnimation()
        {
            if (HasAnimState(idleHash))
                PlayAnimState(idleHash);
            else if (HasAnimState(fallbackIdleHash))
                PlayAnimState(fallbackIdleHash);
        }

        private void PlayDeathAnimation()
        {
            bool hasPrimary = HasAnimState(dieHash);
            bool hasAlt = HasAnimState(altDieHash);

            if (hasPrimary && hasAlt)
            {
                int chosen = UnityEngine.Random.value < 0.5f ? dieHash : altDieHash;
                PlayAnimState(chosen, forceRestart: true);
            }
            else if (hasPrimary)
            {
                PlayAnimState(dieHash, forceRestart: true);
            }
            else if (hasAlt)
            {
                PlayAnimState(altDieHash, forceRestart: true);
            }
        }

        private void PlayLocomotionByVelocity(int movingHash)
        {
            if (!IsAgentReady()) return;

            if (agent.velocity.sqrMagnitude > 0.04f)
            {
                if (HasAnimState(movingHash))
                    PlayAnimState(movingHash);
                else if (HasAnimState(walkHash))
                    PlayAnimState(walkHash);
                else if (HasAnimState(runHash))
                    PlayAnimState(runHash);
            }
            else
            {
                PlayIdleAnimation();
            }
        }

        private void PlayAnimState(int stateHash, bool forceRestart = false)
        {
            if (!HasAnimState(stateHash)) return;
            if (!forceRestart && currentAnimHash == stateHash) return;

            currentAnimHash = stateHash;

            if (animCrossFadeDuration > 0f)
                animator.CrossFadeInFixedTime(stateHash, animCrossFadeDuration, 0);
            else
                animator.Play(stateHash, 0, 0f);
        }

        private void EnsurePlayerReference()
        {
            if (playerTransform != null) return;

            playerRetryTimer -= Time.deltaTime;
            if (playerRetryTimer > 0f) return;

            playerRetryTimer = 1f;
            LocatePlayer();
            BindPlayerHealth();
        }

        private void BindPlayerHealth()
        {
            playerHealth = playerTransform != null
                ? playerTransform.GetComponentInParent<HealthComponent>()
                : null;
        }

        private bool IsPlayerAlive()
        {
            return playerTransform != null && (playerHealth == null || !playerHealth.IsDead);
        }

        private bool IsDeadOrStunned()
        {
            return currentState == EnemyState.Dead
                || currentState == EnemyState.Stun
                || (healthComponent != null && healthComponent.IsDead);
        }

        private bool IsAgentReady()
        {
            return agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
        }

        private void SetAgentSpeed(float speed)
        {
            if (agent != null)
                agent.speed = Mathf.Max(0.1f, speed);
        }

        private void SetAgentStopped(bool stopped)
        {
            if (IsAgentReady())
                agent.isStopped = stopped;
        }

        private void TrySetDestination(Vector3 targetPos)
        {
            if (IsAgentReady())
                agent.SetDestination(targetPos);
        }

        private bool TryPickWanderDestination(out Vector3 result)
        {
            return TrySampleNearbyPoint(transform.position, wanderRadius, out result);
        }

        private bool TryPickWanderDestinationAwayFrom(Vector3 avoidPos, out Vector3 result)
        {
            float minDistSqr = evadeWalkAwayMinDistance * evadeWalkAwayMinDistance;
            Vector3 bestPoint = transform.position;
            float bestDistSqr = -1f;
            bool foundAny = false;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector2 circle = UnityEngine.Random.insideUnitCircle * wanderRadius;
                Vector3 candidate = new Vector3(transform.position.x + circle.x, transform.position.y, transform.position.z + circle.y);

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, Mathf.Min(wanderRadius, 6f), NavMesh.AllAreas))
                    continue;

                float distSqr = GetFlatSqrDistance(hit.position, avoidPos);
                if (distSqr >= minDistSqr)
                {
                    result = hit.position;
                    return true;
                }

                if (distSqr > bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    bestPoint = hit.position;
                    foundAny = true;
                }
            }

            result = bestPoint;
            return foundAny;
        }

        private static bool TrySampleNearbyPoint(Vector3 center, float radius, out Vector3 result)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 circle = UnityEngine.Random.insideUnitCircle * radius;
                Vector3 candidate = new Vector3(center.x + circle.x, center.y, center.z + circle.y);

                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, Mathf.Min(radius, 6f), NavMesh.AllAreas))
                {
                    result = hit.position;
                    return true;
                }
            }

            result = center;
            return false;
        }

        private void FacePlayerSmooth()
        {
            if (playerTransform == null) return;

            Vector3 dir = playerTransform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            Quaternion targetRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
        }

        private void PlayOneShot(AudioClip clip)
        {
            if (clip != null && audioSource != null)
                audioSource.PlayOneShot(clip);
        }

        private void StopActiveCombatCoroutines()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
        }

        #endregion
    }
}
