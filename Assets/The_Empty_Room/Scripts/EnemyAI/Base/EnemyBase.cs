using System.Collections;
using System.Collections.Generic;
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
        protected static readonly List<EnemyBase> ActiveEnemies = new List<EnemyBase>();

        private static int patrolBudgetFrame = -1;
        private static int patrolPathChecksThisFrame = 0;

        private const int MaxPatrolPathChecksPerFrame = 6;
        private const int PatrolCandidateCount = 5;
        private const float DefaultPatrolSampleRadius = 2.0f;
        private const float WallEdgeResampleRadius = 0.5f;
        private const float ForwardConeHalfAngle = 75f;
        private const float ForwardBiasChance = 0.7f;

        [Header("Identity")]
        public string enemyID;
        public string enemyName;

        [Header("Movement Settings")]
        public float moveSpeed = 3.5f;
        public float acceleration = 8f;
        public float stoppingDistance = 1.0f;

        [Header("Smart Patrol Settings")]
        [Tooltip("Soft radius around this enemy's territory anchor used to keep roaming distributed across zones.")]
        [Min(4f)] public float territoryRadius = 22f;

        [Tooltip("Minimum clearance maintained away from NavMesh wall edges when choosing patrol points.")]
        [Min(0f)] public float wallClearance = 0.8f;

        [Tooltip("Separation radius used to avoid clumping with other roaming enemies during patrol.")]
        [Min(1f)] public float patrolSeparationRadius = 14f;

        [Tooltip("Passive buffer radius around the player avoided during idle patrol (ignored while chasing or alerted).")]
        [Min(0f)] public float patrolAvoidPlayerRadius = 10f;

        [Tooltip("Minimum idle pause duration (seconds) after reaching a patrol destination.")]
        [Min(0.1f)] public float patrolPauseMin = 2.5f;

        [Tooltip("Maximum idle pause duration (seconds) after reaching a patrol destination.")]
        [Min(0.1f)] public float patrolPauseMax = 4.5f;

        [Tooltip("Seconds of near-zero movement before a patrol leg is treated as stuck and repicked.")]
        [Min(0.5f)] public float patrolStuckTimeout = 1.5f;

        [Header("Animation & Death Settings")]
        [Tooltip("Optional controller automatically applied to the child Animator if unassigned on an FBX model.")]
        [SerializeField] private RuntimeAnimatorController animatorControllerOverride;

        [Tooltip("Delay (seconds) before removing the enemy body after death so the Dead animation can finish.")]
        [Min(0f)] public float deathAnimationDespawnDelay = 4.0f;

        [Tooltip("Minimum interval (seconds) between GotHit animation triggers to prevent flinch spam.")]
        [Min(0f)] public float hitAnimCooldown = 0.4f;

        [Header("Locomotion Foot-Sync Settings")]
        [Tooltip("NavMesh speed (m/s) at which the Walking clip plays naturally at 1.0x without foot sliding.")]
        [Min(0.2f)] public float walkAnimReferenceSpeed = 1.8f;

        [Tooltip("NavMesh speed (m/s) at which the Running clip plays naturally at 1.0x without foot sliding.")]
        [Min(0.5f)] public float runAnimReferenceSpeed = 4.2f;

        [Min(0.2f)] public float minLocomotionAnimSpeed = 0.6f;
        [Min(0.5f)] public float maxLocomotionAnimSpeed = 2.3f;

        [Header("Combat Reaction Audio (3D)")]
        [Tooltip("3D sound clips played when this enemy takes damage (random if multiple are assigned).")]
        public AudioClip[] hitClips;

        [Tooltip("3D sound clips played once when this enemy dies (persists past despawn).")]
        public AudioClip[] deathClips;

        [Range(0f, 1f)] public float hitAudioVolume = 1f;
        [Range(0f, 1f)] public float deathAudioVolume = 1f;
        [Min(0.1f)] public float reactionAudioMinDistance = 2.5f;
        [Min(1f)] public float reactionAudioMaxDistance = 22f;
        [Tooltip("Minimum interval (seconds) between hit SFX plays to prevent audio stacking.")]
        [Min(0f)] public float hitAudioCooldown = 0.25f;

        [Header("Stun VFX")]
        [Tooltip("When enabled, spawns orbiting 3D golden stars above the enemy's head while stunned.")]
        public bool enableStunStarsVfx = true;

        [Tooltip("Optional custom VFX/Particle prefab to use instead of the built-in spinning 3D stars.")]
        public GameObject customStunVfxPrefab;

        [Tooltip("Vertical offset (meters) above the head bone when displaying stun stars.")]
        [Min(0f)] public float stunVfxHeadOffset = 0.35f;

        [Tooltip("Orbit radius (meters) of the spinning stars halo around the head.")]
        [Min(0.15f)] public float stunStarsRadius = 0.38f;

        [Tooltip("Number of spinning stars displayed when using the built-in stun VFX.")]
        [Range(2, 8)] public int stunStarCount = 4;

        protected NavMeshAgent agent;
        protected HealthComponent healthComponent;
        protected Transform playerTransform;
        protected Animator enemyAnimator;

        protected EnemyState currentState;
        protected EnemyState previousState;
        protected float stateTime;

        protected Vector3 territoryAnchor;
        protected bool hasTerritoryAnchor;
        protected Vector3 currentPatrolDestination;
        protected bool hasPatrolDestination;

        private Coroutine stunCoroutine;
        private Transform cachedPlayerHealthOwner;
        private HealthComponent cachedPlayerHealth;
        private TER.Player.Survival.PlayerSurvivalState cachedPlayerSurvival;
        private NavMeshPath reusableNavPath;
        private NavMeshQueryFilter navQueryFilter;
        private bool isPatrolMoving;
        private float patrolPauseTimer;
        private float patrolStuckTimer;
        private bool hasPendingAvoidOrigin;
        private Vector3 pendingAvoidOrigin;
        private bool updateTerritoryOnNextPatrolPick;
        private bool hasRequestedDestination;
        private Vector3 lastRequestedDestination;

        private static readonly int AnimHashSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimHashIsMoving = Animator.StringToHash("IsMoving");
        private static readonly int AnimHashIsChasing = Animator.StringToHash("IsChasing");
        private static readonly int AnimHashWalkAnimSpeed = Animator.StringToHash("WalkAnimSpeed");
        private static readonly int AnimHashRunAnimSpeed = Animator.StringToHash("RunAnimSpeed");
        private static readonly int AnimHashAttackSpeed = Animator.StringToHash("AttackSpeed");
        private static readonly int AnimHashGotHit = Animator.StringToHash("GotHit");
        private static readonly int AnimHashIsStunned = Animator.StringToHash("IsStunned");
        private static readonly int AnimHashDie = Animator.StringToHash("Die");
        private static readonly int AnimHashIsDead = Animator.StringToHash("IsDead");

        private bool animatorParamsCached;
        private bool hasSpeedParam;
        private bool hasIsMovingParam;
        private bool hasIsChasingParam;
        private bool hasWalkAnimSpeedParam;
        private bool hasRunAnimSpeedParam;
        private bool hasAttackSpeedParam;
        private bool hasGotHitParam;
        private bool hasIsStunnedParam;
        private bool hasDieParam;
        private bool hasIsDeadParam;
        private float nextHitAnimTime;
        private bool hasTriggeredDeathAnim;
        private AudioSource reactionAudioSource;
        private float nextHitAudioTime;
        private bool hasPlayedDeathAudio;
        private GameObject stunVfxInstance;
        private EnemyStunStarsVfx stunStarsVfx;
        private Transform cachedHeadBone;

        /// <summary>
        /// Whether this enemy can play the GotHit reaction without breaking an active cinematic or strike.
        /// Allowed during Stun so hits visibly flinch the enemy before returning to the Stunned pose.
        /// </summary>
        protected virtual bool CanPlayHitReaction => currentState != EnemyState.Dead;

        /// <summary>
        /// Whether this enemy participates in passive patrol separation scoring.
        /// Defaults to false so hidden, boss, or event-driven enemies do not repel roaming enemies.
        /// </summary>
        protected virtual bool ParticipatesInPatrolSeparation => false;

        /// <summary>
        /// True only when Netcode for GameObjects is actively running a multiplayer session.
        /// Always false in single-player mode.
        /// </summary>
        protected bool IsMultiplayerActive =>
            Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening;

        /// <summary>
        /// True on the authoritative Server in multiplayer, or always true in single-player.
        /// Use this to guard damage execution and authoritative AI state transitions.
        /// </summary>
        protected bool IsServerOrOffline =>
            !IsMultiplayerActive || Unity.Netcode.NetworkManager.Singleton.IsServer;

        /// <summary>
        /// True if the target transform belongs to the local player controlling this machine
        /// (always true in single-player). Prevents host-side 2D UI/audio leaks when targeting remote clients.
        /// </summary>
        protected bool IsTargetLocalPlayer(Transform target)
        {
            if (!IsMultiplayerActive) return true;
            if (target == null) return false;
            var netObj = target.GetComponentInParent<Unity.Netcode.NetworkObject>();
            return netObj != null && netObj.IsOwner;
        }

        public EnemyState CurrentState => currentState;
        public Transform CurrentTargetPlayer => playerTransform;

        /// <summary>
        /// Assigns the active target player from Server-side multiplayer target selection.
        /// </summary>
        public void SetNetworkTarget(Transform target)
        {
            if (IsServerOrOffline)
                playerTransform = target;
        }

        /// <summary>
        /// Mirrors the Server-authoritative state on Clients for visual/audio checks without running AI logic.
        /// </summary>
        public void SetSyncedStateForClient(EnemyState state)
        {
            if (!IsServerOrOffline)
                currentState = state;
        }

        /// <summary>
        /// Configures an AudioSource for true 3D spatial audio with Linear rolloff
        /// so distant players across the map hear 0% volume and nearby players get accurate stereo direction.
        /// </summary>
        public static void Configure3DAudioSource(
            AudioSource source,
            float minDistance = 2.5f,
            float maxDistance = 22f,
            bool loop = false,
            float spread = 30f)
        {
            if (source == null) return;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            source.spread = spread;
            source.loop = loop;
            source.playOnAwake = false;
        }

        /// <summary>
        /// Finds or creates a child GameObject at head height (Y = 1.5m) with a 3D-configured AudioSource
        /// registered with AudioManager so UI Settings volume sliders control it live.
        /// </summary>
        protected AudioSource GetOrCreateChild3DAudioSource(
            string childName,
            float minDistance = 2.5f,
            float maxDistance = 22f,
            bool loop = false,
            float spread = 30f,
            AudioType audioType = AudioType.SFX)
        {
            Transform child = transform.Find(childName);
            if (child == null)
            {
                GameObject go = new GameObject(childName);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                child = go.transform;
            }

            AudioSource source = child.GetComponent<AudioSource>();
            if (source == null) source = child.gameObject.AddComponent<AudioSource>();
            Configure3DAudioSource(source, minDistance, maxDistance, loop, spread);
            AudioManager.RegisterManagedSource(source, audioType);
            return source;
        }

        /// <summary>
        /// Plays a one-shot 3D audio clip at a fixed world position with strict Linear rolloff
        /// and AudioManager channel scaling (replaces unmanaged AudioSource.PlayClipAtPoint).
        /// </summary>
        public static void PlayClipAtPoint3D(
            AudioClip clip,
            Vector3 worldPosition,
            float volume = 1f,
            float minDistance = 3f,
            float maxDistance = 24f,
            AudioType audioType = AudioType.SFX)
        {
            if (clip == null) return;

            GameObject tempObj = new GameObject("Temp3DAudio_" + clip.name);
            tempObj.transform.position = worldPosition;
            AudioSource src = tempObj.AddComponent<AudioSource>();
            Configure3DAudioSource(src, minDistance, maxDistance, loop: false);
            src.clip = clip;
            AudioManager.RegisterManagedSource(src, audioType, Mathf.Clamp01(volume));
            src.Play();
            Object.Destroy(tempObj, clip.length + 0.1f);
        }

        protected virtual void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = moveSpeed;
            agent.acceleration = acceleration;
            agent.stoppingDistance = stoppingDistance;

            healthComponent = GetComponent<HealthComponent>();
            CacheAnimator();

            reusableNavPath = new NavMeshPath();
            navQueryFilter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };
        }

        /// <summary>
        /// Ensures the child Animator has the configured RuntimeAnimatorController assigned and caches parameters.
        /// Safe to call from EnemyNetworkSync before reading Animator parameters on Clients.
        /// </summary>
        public void EnsureAnimatorSetup()
        {
            CacheAnimator();
        }

        protected void CacheAnimator()
        {
            if (enemyAnimator == null)
            {
                enemyAnimator = GetComponentInChildren<Animator>(true);
            }

            if (enemyAnimator == null)
            {
                return;
            }

            // Always disable Animator Root Motion on NavMeshAgent-driven enemies so animation root deltas
            // never fight agent.nextPosition and cause forward stuttering.
            enemyAnimator.applyRootMotion = false;

            if (animatorControllerOverride != null && enemyAnimator.runtimeAnimatorController != animatorControllerOverride)
            {
                enemyAnimator.runtimeAnimatorController = animatorControllerOverride;
                animatorParamsCached = false;
            }

            // Defer parameter caching while the child Animator is inactive (e.g. hidden 3D model),
            // because Unity returns an empty parameter array on inactive Animators.
            if (animatorParamsCached || enemyAnimator.runtimeAnimatorController == null || !enemyAnimator.isActiveAndEnabled)
            {
                return;
            }

            animatorParamsCached = true;
            hasSpeedParam = false;
            hasIsMovingParam = false;
            hasIsChasingParam = false;
            hasWalkAnimSpeedParam = false;
            hasRunAnimSpeedParam = false;
            hasAttackSpeedParam = false;
            hasGotHitParam = false;
            hasIsStunnedParam = false;
            hasDieParam = false;
            hasIsDeadParam = false;

            AnimatorControllerParameter[] parameters = enemyAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                AnimatorControllerParameterType type = parameters[i].type;

                if (hash == AnimHashSpeed && type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
                else if (hash == AnimHashIsMoving && type == AnimatorControllerParameterType.Bool) hasIsMovingParam = true;
                else if (hash == AnimHashIsChasing && type == AnimatorControllerParameterType.Bool) hasIsChasingParam = true;
                else if (hash == AnimHashWalkAnimSpeed && type == AnimatorControllerParameterType.Float) hasWalkAnimSpeedParam = true;
                else if (hash == AnimHashRunAnimSpeed && type == AnimatorControllerParameterType.Float) hasRunAnimSpeedParam = true;
                else if (hash == AnimHashAttackSpeed && type == AnimatorControllerParameterType.Float) hasAttackSpeedParam = true;
                else if (hash == AnimHashGotHit && type == AnimatorControllerParameterType.Trigger) hasGotHitParam = true;
                else if (hash == AnimHashIsStunned && type == AnimatorControllerParameterType.Bool) hasIsStunnedParam = true;
                else if (hash == AnimHashDie && type == AnimatorControllerParameterType.Trigger) hasDieParam = true;
                else if (hash == AnimHashIsDead && type == AnimatorControllerParameterType.Bool) hasIsDeadParam = true;
            }
        }

        protected virtual void OnEnable()
        {
            hasTriggeredDeathAnim = false;
            hasPlayedDeathAudio = false;
            nextHitAnimTime = 0f;
            nextHitAudioTime = 0f;
            SetStunVfxActive(false);

            // Subscribe to health events automatically.
            if (healthComponent != null)
            {
                healthComponent.OnTakeDamage.AddListener(HandleTakeDamage);
                healthComponent.OnDie.AddListener(HandleDeath);
            }

            ElevatorTransition.ExitElevatorSealChanged += HandleExitElevatorSealChanged;

            if (ParticipatesInPatrolSeparation && !ActiveEnemies.Contains(this))
            {
                ActiveEnemies.Add(this);
            }
        }

        protected virtual void OnDisable()
        {
            ElevatorTransition.ExitElevatorSealChanged -= HandleExitElevatorSealChanged;

            if (healthComponent != null)
            {
                healthComponent.OnTakeDamage.RemoveListener(HandleTakeDamage);
                healthComponent.OnDie.RemoveListener(HandleDeath);
            }

            SetStunVfxActive(false);
            ActiveEnemies.Remove(this);
            ResetSmartPatrolState();
            cachedPlayerHealthOwner = null;
            cachedPlayerHealth = null;
            cachedPlayerSurvival = null;
        }

        protected virtual void Start()
        {
            LocatePlayer();
            territoryAnchor = transform.position;
            hasTerritoryAnchor = true;
            // Stagger initial patrol picks so enemies spawned on the same frame do not query paths simultaneously.
            patrolPauseTimer = Random.Range(0.15f, 1.5f);
            ChangeState(EnemyState.Idle);
        }

        protected virtual void Update()
        {
            if (!IsServerOrOffline) return;

            stateTime += Time.deltaTime;

            // [CRITICAL EXCEPTION]
            // Short-circuit the state machine if the enemy is dead or currently stunned.
            // This prevents subclasses from accidentally moving or attacking during these states.
            if (currentState == EnemyState.Dead) return;

            if (currentState == EnemyState.Stun)
            {
                UpdateLocomotionAnimation();
                return;
            }

            HandleStateMachine();
            UpdateLocomotionAnimation();
        }

        /// <summary>
        /// Updates shared locomotion parameters (Speed and IsMoving) from the active NavMeshAgent velocity.
        /// </summary>
        protected virtual void UpdateLocomotionAnimation()
        {
            if (enemyAnimator == null || !animatorParamsCached)
            {
                CacheAnimator();
                if (enemyAnimator == null) return;
            }

            float currentSpeed = (agent != null && agent.enabled && agent.isOnNavMesh)
                ? agent.velocity.magnitude
                : 0f;

            if (hasSpeedParam)
            {
                enemyAnimator.SetFloat(AnimHashSpeed, currentSpeed, 0.1f, Time.deltaTime);
            }

            if (hasIsMovingParam)
            {
                enemyAnimator.SetBool(AnimHashIsMoving, currentSpeed > 0.15f);
            }

            ApplyLocomotionAnimSpeed(currentSpeed);
        }

        /// <summary>
        /// Scales Walking and Running playback speed against actual world movement speed to reduce foot sliding.
        /// Safe to call from both local UpdateLocomotionAnimation and EnemyNetworkSync on Clients.
        /// </summary>
        public void ApplyLocomotionAnimSpeed(float currentSpeed)
        {
            if (enemyAnimator == null || !animatorParamsCached)
            {
                CacheAnimator();
                if (enemyAnimator == null) return;
            }

            if (hasWalkAnimSpeedParam)
            {
                float walkMult = currentSpeed > 0.05f
                    ? Mathf.Clamp(currentSpeed / Mathf.Max(0.2f, walkAnimReferenceSpeed), minLocomotionAnimSpeed, maxLocomotionAnimSpeed)
                    : 1f;
                enemyAnimator.SetFloat(AnimHashWalkAnimSpeed, walkMult, 0.08f, Time.deltaTime);
            }

            if (hasRunAnimSpeedParam)
            {
                float runMult = currentSpeed > 0.05f
                    ? Mathf.Clamp(currentSpeed / Mathf.Max(0.5f, runAnimReferenceSpeed), minLocomotionAnimSpeed, maxLocomotionAnimSpeed)
                    : 1f;
                enemyAnimator.SetFloat(AnimHashRunAnimSpeed, runMult, 0.08f, Time.deltaTime);
            }
        }

        /// <summary>
        /// Sets the IsChasing Animator bool when defined (switches Walking patrol to Running chase).
        /// </summary>
        public void SetChasingAnimation(bool isChasing)
        {
            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            if (enemyAnimator != null && hasIsChasingParam)
            {
                enemyAnimator.SetBool(AnimHashIsChasing, isChasing);
            }
        }

        /// <summary>
        /// Applies an attack animation speed multiplier when the controller defines AttackSpeed.
        /// </summary>
        protected void SetAttackAnimationSpeed(float speedMultiplier)
        {
            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            if (enemyAnimator != null && hasAttackSpeedParam)
            {
                enemyAnimator.SetFloat(AnimHashAttackSpeed, Mathf.Max(0.1f, speedMultiplier));
            }
        }

        private void HandleTakeDamage()
        {
            TriggerHitFeedback();
        }

        /// <summary>
        /// Plays hit audio feedback and triggers the GotHit animation when allowed.
        /// Safe to call from both local HealthComponent events and remote network health callbacks.
        /// </summary>
        public void TriggerHitFeedback(bool ignoreCooldown = false)
        {
            PlayHitAudio(ignoreCooldown);
            TriggerGotHitAnimation(ignoreCooldown);
        }

        /// <summary>
        /// Plays a 3D hit reaction clip on a dedicated spatialized AudioSource with anti-spam cooldown.
        /// Override in subclasses for custom hit audio behavior.
        /// </summary>
        protected virtual void PlayHitAudio(bool ignoreCooldown = false)
        {
            if (currentState == EnemyState.Dead || hasTriggeredDeathAnim) return;
            if (healthComponent != null && (healthComponent.IsDead || healthComponent.CurrentHealth <= 0f)) return;
            if (hitClips == null || hitClips.Length == 0) return;
            if (!ignoreCooldown && Time.time < nextHitAudioTime) return;

            AudioClip clip = PickRandomClip(hitClips);
            if (clip == null) return;

            if (reactionAudioSource == null)
            {
                reactionAudioSource = GetOrCreateChild3DAudioSource(
                    "CombatReactionAudio3D",
                    reactionAudioMinDistance,
                    reactionAudioMaxDistance,
                    loop: false);
            }

            nextHitAudioTime = Time.time + hitAudioCooldown;
            reactionAudioSource.PlayOneShot(clip, hitAudioVolume);
        }

        /// <summary>
        /// Plays a detached 3D death clip once so audio finishes cleanly even after Despawn/Destroy.
        /// Override in subclasses for custom death audio behavior.
        /// </summary>
        protected virtual void PlayDeathAudio()
        {
            if (hasPlayedDeathAudio || deathClips == null || deathClips.Length == 0) return;
            hasPlayedDeathAudio = true;

            AudioClip clip = PickRandomClip(deathClips);
            if (clip == null) return;

            PlayClipAtPoint3D(
                clip,
                transform.position + Vector3.up * 1.5f,
                deathAudioVolume,
                reactionAudioMinDistance,
                reactionAudioMaxDistance);
        }

        private static AudioClip PickRandomClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            AudioClip chosen = clips[Random.Range(0, clips.Length)];
            if (chosen != null) return chosen;

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) return clips[i];
            }
            return null;
        }

        /// <summary>
        /// Triggers the GotHit flinch animation with cooldown throttling and death/state guards.
        /// Safe to call from both local HealthComponent events and remote network health callbacks.
        /// </summary>
        public void TriggerGotHitAnimation(bool ignoreCooldown = false)
        {
            if (currentState == EnemyState.Dead || hasTriggeredDeathAnim) return;
            if (healthComponent != null && (healthComponent.IsDead || healthComponent.CurrentHealth <= 0f)) return;
            if (!CanPlayHitReaction) return;
            if (!ignoreCooldown && Time.time < nextHitAnimTime) return;

            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            if (enemyAnimator == null || !hasGotHitParam) return;

            nextHitAnimTime = Time.time + hitAnimCooldown;
            enemyAnimator.SetTrigger(AnimHashGotHit);
        }

        /// <summary>
        /// Toggles the looped Stunned animation state and spinning stun stars VFX above the enemy's head.
        /// Safe to call on both Server/Single-player and Clients.
        /// </summary>
        public void SetStunAnimation(bool stunned)
        {
            bool effectiveStun = stunned && !hasTriggeredDeathAnim;
            SetStunVfxActive(effectiveStun);

            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            if (enemyAnimator == null) return;

            if (hasIsStunnedParam)
            {
                enemyAnimator.SetBool(AnimHashIsStunned, effectiveStun);
            }
        }

        /// <summary>
        /// Activates or deactivates the overhead stun stars VFX (or custom stun VFX prefab when assigned).
        /// Lazy-initializes once on first stun with zero per-frame allocations while inactive.
        /// </summary>
        public void SetStunVfxActive(bool active)
        {
            if (!active)
            {
                if (stunVfxInstance != null && stunVfxInstance.activeSelf)
                {
                    stunVfxInstance.SetActive(false);
                }
                return;
            }

            if (hasTriggeredDeathAnim) return;
            if (!enableStunStarsVfx && customStunVfxPrefab == null) return;

            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            ResolveHeadBone();

            if (stunVfxInstance == null)
            {
                float fallbackHeight = ResolveStunVfxFallbackHeight();

                if (customStunVfxPrefab != null)
                {
                    Transform parent = cachedHeadBone != null ? cachedHeadBone : transform;
                    stunVfxInstance = Instantiate(customStunVfxPrefab, parent, false);
                    stunVfxInstance.name = "CustomStunVFX";
                    stunVfxInstance.transform.localPosition = cachedHeadBone != null
                        ? Vector3.up * stunVfxHeadOffset
                        : Vector3.up * fallbackHeight;
                }
                else
                {
                    GameObject vfxObj = new GameObject("StunStarsVFX");
                    vfxObj.transform.SetParent(transform, false);
                    stunStarsVfx = vfxObj.AddComponent<EnemyStunStarsVfx>();
                    stunStarsVfx.Initialize(
                        transform,
                        cachedHeadBone,
                        stunVfxHeadOffset,
                        fallbackHeight,
                        stunStarCount,
                        stunStarsRadius);
                    stunVfxInstance = vfxObj;
                }
            }
            else if (stunStarsVfx != null)
            {
                stunStarsVfx.SetTrackedHeadBone(cachedHeadBone);
            }

            if (stunVfxInstance != null && !stunVfxInstance.activeSelf)
            {
                stunVfxInstance.SetActive(true);
            }
        }

        private void ResolveHeadBone()
        {
            if (cachedHeadBone != null) return;
            if (enemyAnimator != null && enemyAnimator.isHuman)
            {
                cachedHeadBone = enemyAnimator.GetBoneTransform(HumanBodyBones.Head);
            }
        }

        private float ResolveStunVfxFallbackHeight()
        {
            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                return capsule.center.y + (capsule.height * 0.5f) + stunVfxHeadOffset;
            }

            Collider col = GetComponentInChildren<Collider>();
            if (col != null)
            {
                return (col.bounds.max.y - transform.position.y) + stunVfxHeadOffset;
            }

            return 1.9f + stunVfxHeadOffset;
        }

        /// <summary>
        /// Triggers the Dead animation and 3D death audio once, locking locomotion parameters to zero.
        /// Safe to call on both Server/Single-player and Clients.
        /// </summary>
        public void TriggerDeathAnimation()
        {
            if (hasTriggeredDeathAnim) return;
            hasTriggeredDeathAnim = true;

            SetStunVfxActive(false);
            PlayDeathAudio();

            if (enemyAnimator == null || !animatorParamsCached) CacheAnimator();
            if (enemyAnimator == null) return;

            if (hasSpeedParam) enemyAnimator.SetFloat(AnimHashSpeed, 0f);
            if (hasIsMovingParam) enemyAnimator.SetBool(AnimHashIsMoving, false);
            if (hasIsChasingParam) enemyAnimator.SetBool(AnimHashIsChasing, false);
            if (hasIsStunnedParam) enemyAnimator.SetBool(AnimHashIsStunned, false);
            if (hasGotHitParam) enemyAnimator.ResetTrigger(AnimHashGotHit);
            if (hasIsDeadParam) enemyAnimator.SetBool(AnimHashIsDead, true);
            if (hasDieParam) enemyAnimator.SetTrigger(AnimHashDie);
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
        /// Returns true when the currently targeted player is dead or temporarily protected after respawning.
        /// Caches the HealthComponent per playerTransform to avoid repeated hierarchy lookups.
        /// </summary>
        protected bool IsPlayerDead()
        {
            if (playerTransform == null)
            {
                cachedPlayerHealthOwner = null;
                cachedPlayerHealth = null;
                cachedPlayerSurvival = null;
                return false;
            }

            if (cachedPlayerHealthOwner != playerTransform)
            {
                cachedPlayerHealthOwner = playerTransform;
                cachedPlayerHealth = playerTransform.GetComponentInParent<HealthComponent>();
                cachedPlayerSurvival = playerTransform.GetComponentInParent<TER.Player.Survival.PlayerSurvivalState>();
            }

            if (cachedPlayerSurvival != null && !cachedPlayerSurvival.IsAlive)
                return true;

            return cachedPlayerHealth != null && (cachedPlayerHealth.IsDead || cachedPlayerHealth.IsRespawnProtected);
        }

        /// <summary>
        /// Returns true while the player is sealed inside a departing exit elevator.
        /// </summary>
        protected bool IsPlayerSealedInExitElevator => ElevatorTransition.IsAnyExitElevatorSealed;

        /// <summary>
        /// Unified targetability guard covering player death, post-respawn protection, and sealed exit elevators.
        /// </summary>
        protected bool IsPlayerUntargetable()
        {
            return IsPlayerDead() || IsPlayerSealedInExitElevator;
        }

        private void HandleExitElevatorSealChanged(bool isSealed)
        {
            if (!isSealed || currentState == EnemyState.Dead)
                return;

            OnPlayerSealedInExitElevator();
        }

        /// <summary>
        /// Virtual hook invoked on all active enemies the moment the player seals an exit elevator to depart.
        /// Subclasses with active jumpscare or attack coroutines should override this to abort cleanly.
        /// </summary>
        protected virtual void OnPlayerSealedInExitElevator()
        {
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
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
            if (!IsServerOrOffline) return;

            // Do not stun an entity that is already dead
            if (currentState == EnemyState.Dead || healthComponent.IsDead) return;

            if (stunCoroutine != null) StopCoroutine(stunCoroutine);
            stunCoroutine = StartCoroutine(StunRoutine(duration));
        }

        /// <summary>
        /// Immediately cancels any running stun routine and disables stun animation and overhead VFX.
        /// Subclasses that override HandleDeath or implement respawn/reset logic should call this to prevent stuck VFX.
        /// </summary>
        protected void ClearActiveStun()
        {
            if (stunCoroutine != null)
            {
                StopCoroutine(stunCoroutine);
                stunCoroutine = null;
            }

            SetStunAnimation(false);
        }

        private IEnumerator StunRoutine(float duration)
        {
            ChangeState(EnemyState.Stun);
            ResetSmartPatrolState();

            // Halt any current NavMesh pathing
            if (agent.isOnNavMesh) agent.isStopped = true;

            SetStunAnimation(true);
            Debug.Log($"[EnemyBase] {enemyName} is STUNNED for {duration} seconds!");

            yield return new WaitForSeconds(duration);

            // Only recover if the enemy wasn't killed during the stun duration
            if (currentState != EnemyState.Dead)
            {
                SetStunAnimation(false);
                // Revert to Idle state, allowing the HandleStateMachine to re-evaluate what to do next
                ResetSmartPatrolState(Random.Range(0.3f, 1.0f));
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
            ActiveEnemies.Remove(this);
            ResetSmartPatrolState();

            ClearActiveStun();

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

            TriggerDeathAnimation();

            // EnemyDeathReporter registers the kill and handles delayed Despawn/Destroy.
            if (GetComponent<TER.Combat.EnemyDeathReporter>() == null)
                Destroy(gameObject, deathAnimationDespawnDelay);

            Debug.Log($"[EnemyBase] {enemyName} has DIED.");
        }

        #endregion

        #region Smart Patrol & Navigation Helpers

        private static bool HasPatrolPathBudget()
        {
            int frame = Time.frameCount;
            if (patrolBudgetFrame != frame)
            {
                patrolBudgetFrame = frame;
                patrolPathChecksThisFrame = 0;
            }

            return patrolPathChecksThisFrame < MaxPatrolPathChecksPerFrame;
        }

        private static bool TryConsumePatrolPathBudget()
        {
            if (!HasPatrolPathBudget()) return false;
            patrolPathChecksThisFrame++;
            return true;
        }

        protected static float FlatSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// Updates the soft territory anchor explicitly (for example after teleport/warp relocation).
        /// </summary>
        protected void SetTerritoryAnchor(Vector3 anchorPosition)
        {
            territoryAnchor = anchorPosition;
            hasTerritoryAnchor = true;
        }

        /// <summary>
        /// Resets active smart-patrol leg tracking when transitioning into or out of combat/alert states.
        /// </summary>
        protected void ResetSmartPatrolState(float pauseDuration = -1f)
        {
            isPatrolMoving = false;
            hasPatrolDestination = false;
            patrolStuckTimer = 0f;
            hasPendingAvoidOrigin = false;
            updateTerritoryOnNextPatrolPick = false;
            hasRequestedDestination = false;
            if (pauseDuration >= 0f)
            {
                patrolPauseTimer = pauseDuration;
            }
        }

        /// <summary>
        /// Queues a post-search or post-evade dispersal pick that moves away from the given cluster origin
        /// and updates the territory anchor only after the dispersed destination is chosen.
        /// </summary>
        protected void QueuePostDispersePatrol(
            Vector3 originToAvoid,
            bool updateTerritoryAnchorAfterDisperse = true,
            float initialPauseJitterMax = 0.4f)
        {
            hasPendingAvoidOrigin = true;
            pendingAvoidOrigin = originToAvoid;
            updateTerritoryOnNextPatrolPick = updateTerritoryAnchorAfterDisperse;
            isPatrolMoving = false;
            hasPatrolDestination = false;
            hasRequestedDestination = false;
            patrolStuckTimer = 0f;
            patrolPauseTimer = initialPauseJitterMax > 0f ? Random.Range(0f, initialPauseJitterMax) : 0f;
        }

        /// <summary>
        /// Returns true when the NavMeshAgent has finished computing its path and reached its destination.
        /// </summary>
        protected bool HasReachedDestination(float tolerance = 0.25f)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
            if (agent.pathPending) return false;
            if (!agent.hasPath) return true;

            return agent.remainingDistance <= agent.stoppingDistance + tolerance;
        }

        /// <summary>
        /// Throttles NavMeshAgent pursuit repathing against the last requested target position (not Unity's
        /// clamped PathPartial destination) and applies updates synchronously via SetPath to avoid pathPending stalls.
        /// </summary>
        protected void SetDestinationThrottled(
            Vector3 destination,
            ref float nextRepathTime,
            float interval = 0.25f,
            float minTargetMoveDistance = 0.45f)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
            if (agent.pathPending) return;
            if (Time.time < nextRepathTime) return;

            bool hasUsablePath = agent.hasPath && agent.pathStatus != NavMeshPathStatus.PathInvalid;
            bool stalledOnPartialPath = agent.hasPath
                && agent.pathStatus == NavMeshPathStatus.PathPartial
                && agent.velocity.sqrMagnitude < 0.04f;

            float minMoveSq = minTargetMoveDistance * minTargetMoveDistance;
            if (hasUsablePath && !stalledOnPartialPath && hasRequestedDestination &&
                FlatSqrDistance(destination, lastRequestedDestination) < minMoveSq)
            {
                nextRepathTime = Time.time + Mathf.Max(0.05f, interval);
                return;
            }

            nextRepathTime = Time.time + Mathf.Max(0.05f, interval);
            Vector3 rawDestination = destination;

            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 2.0f, navQueryFilter))
            {
                destination = hit.position;
            }

            if (reusableNavPath == null)
            {
                reusableNavPath = new NavMeshPath();
            }

            // Use synchronous CalculatePath + SetPath so NavMeshAgent never enters pathPending or brakes mid-stride.
            if (agent.CalculatePath(destination, reusableNavPath) &&
                reusableNavPath.status != NavMeshPathStatus.PathInvalid)
            {
                agent.SetPath(reusableNavPath);
            }
            else
            {
                agent.SetDestination(destination);
            }

            lastRequestedDestination = rawDestination;
            hasRequestedDestination = true;
        }

        /// <summary>
        /// Samples a flat NavMesh point, pushes it away from wall edges when possible, and verifies a complete path.
        /// </summary>
        protected bool TrySampleCleanPoint(
            Vector3 rawTarget,
            float sampleRadius,
            out Vector3 cleanPoint,
            bool usePatrolBudget = false)
        {
            cleanPoint = default;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

            if (reusableNavPath == null)
            {
                reusableNavPath = new NavMeshPath();
                navQueryFilter = new NavMeshQueryFilter
                {
                    agentTypeID = agent.agentTypeID,
                    areaMask = agent.areaMask
                };
            }

            if (usePatrolBudget && !TryConsumePatrolPathBudget()) return false;

            if (!NavMesh.SamplePosition(rawTarget, out NavMeshHit hit, sampleRadius, navQueryFilter))
                return false;

            Vector3 candidate = hit.position;
            bool pushedFromEdge = false;

            // Push points away from NavMesh boundaries so roaming enemies stay centered in corridors.
            if (wallClearance > 0.01f && NavMesh.FindClosestEdge(candidate, out NavMeshHit edgeHit, navQueryFilter))
            {
                if (edgeHit.distance < wallClearance)
                {
                    Vector3 pushDir = edgeHit.normal;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude > 0.0001f)
                    {
                        Vector3 pushed = candidate + pushDir.normalized * (wallClearance - edgeHit.distance);
                        if (NavMesh.SamplePosition(pushed, out NavMeshHit pushedHit, WallEdgeResampleRadius, navQueryFilter))
                        {
                            candidate = pushedHit.position;
                            pushedFromEdge = true;
                        }
                    }
                }
            }

            if (agent.CalculatePath(candidate, reusableNavPath) &&
                reusableNavPath.status == NavMeshPathStatus.PathComplete)
            {
                cleanPoint = candidate;
                return true;
            }

            // Fallback to the unpushed point in tight corridors if the edge push crossed an obstacle.
            if (pushedFromEdge &&
                agent.CalculatePath(hit.position, reusableNavPath) &&
                reusableNavPath.status == NavMeshPathStatus.PathComplete)
            {
                cleanPoint = hit.position;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Evaluates clean 2D patrol candidates using forward momentum, soft territory bounds,
        /// enemy separation, passive player avoidance, and optional dispersal away from a cluster origin.
        /// </summary>
        protected bool TryPickPatrolDestination(
            float minRadius,
            float maxRadius,
            out Vector3 bestDestination,
            Vector3? avoidOrigin = null)
        {
            bestDestination = default;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
            if (!HasPatrolPathBudget()) return false;

            Vector3 origin = transform.position;
            if (!hasTerritoryAnchor)
            {
                territoryAnchor = origin;
                hasTerritoryAnchor = true;
            }

            float clampedMax = Mathf.Max(2f, maxRadius);
            float clampedMin = Mathf.Clamp(minRadius, 1f, clampedMax);

            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                Vector2 randomDir2D = Random.insideUnitCircle.normalized;
                forward = new Vector3(randomDir2D.x, 0f, randomDir2D.y);
            }
            else
            {
                forward.Normalize();
            }

            bool isOutsideTerritory = !avoidOrigin.HasValue &&
                FlatSqrDistance(origin, territoryAnchor) > territoryRadius * territoryRadius;

            float sepRadius = Mathf.Max(1f, patrolSeparationRadius);
            float sepRadiusSq = sepRadius * sepRadius;
            float playerAvoidSq = patrolAvoidPlayerRadius * patrolAvoidPlayerRadius;

            bool foundAny = false;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < PatrolCandidateCount; i++)
            {
                if (!HasPatrolPathBudget()) break;

                Vector3 dir;
                if (isOutsideTerritory && i == 0)
                {
                    Vector3 toAnchor = territoryAnchor - origin;
                    toAnchor.y = 0f;
                    if (toAnchor.sqrMagnitude > 0.01f)
                    {
                        dir = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * toAnchor.normalized;
                    }
                    else
                    {
                        Vector2 fallback = Random.insideUnitCircle.normalized;
                        dir = new Vector3(fallback.x, 0f, fallback.y);
                    }
                }
                else if (!avoidOrigin.HasValue && i < 3 && Random.value < ForwardBiasChance)
                {
                    float angle = Random.Range(-ForwardConeHalfAngle, ForwardConeHalfAngle);
                    dir = Quaternion.Euler(0f, angle, 0f) * forward;
                }
                else
                {
                    float angle = Random.Range(0f, 360f);
                    dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                }

                float distance = Random.Range(clampedMin, clampedMax);
                Vector3 rawCandidate = origin + dir * distance;
                rawCandidate.y = origin.y;

                if (!TrySampleCleanPoint(rawCandidate, DefaultPatrolSampleRadius, out Vector3 clean, usePatrolBudget: true))
                    continue;

                float score = 0f;

                Vector3 step = clean - origin;
                step.y = 0f;
                if (step.sqrMagnitude > 0.01f)
                {
                    score += Vector3.Dot(forward, step.normalized) * 2.5f;
                }

                if (!avoidOrigin.HasValue)
                {
                    float distFromAnchor = Mathf.Sqrt(FlatSqrDistance(clean, territoryAnchor));
                    if (distFromAnchor > territoryRadius)
                    {
                        score -= (distFromAnchor - territoryRadius) * 0.6f;
                    }
                }
                else
                {
                    float distFromAvoid = Mathf.Sqrt(FlatSqrDistance(clean, avoidOrigin.Value));
                    score += Mathf.Min(distFromAvoid, clampedMax) * 0.9f;
                }

                // Penalize candidates close to other active roaming enemies or their active patrol destinations.
                for (int e = 0; e < ActiveEnemies.Count; e++)
                {
                    EnemyBase other = ActiveEnemies[e];
                    if (other == null || other == this || !other.isActiveAndEnabled || !other.gameObject.activeInHierarchy)
                        continue;
                    if (other.currentState == EnemyState.Dead || (other.healthComponent != null && other.healthComponent.IsDead))
                        continue;
                    if (other.agent == null || !other.agent.enabled || !other.agent.isOnNavMesh)
                        continue;

                    float otherPosSq = FlatSqrDistance(clean, other.transform.position);
                    if (otherPosSq < sepRadiusSq)
                    {
                        float factor = 1f - Mathf.Sqrt(otherPosSq) / sepRadius;
                        score -= factor * 18f;
                    }

                    if (other.hasPatrolDestination)
                    {
                        float otherDestSq = FlatSqrDistance(clean, other.currentPatrolDestination);
                        if (otherDestSq < sepRadiusSq)
                        {
                            float factor = 1f - Mathf.Sqrt(otherDestSq) / sepRadius;
                            score -= factor * 14f;
                        }
                    }
                }

                // Passive buffer around the player during idle patrol to prevent unnatural constant run-ins.
                if (patrolAvoidPlayerRadius > 0.1f && playerTransform != null)
                {
                    float playerSq = FlatSqrDistance(clean, playerTransform.position);
                    if (playerSq < playerAvoidSq)
                    {
                        float factor = 1f - Mathf.Sqrt(playerSq) / patrolAvoidPlayerRadius;
                        score -= factor * 12f;
                    }
                }

                if (!foundAny || score > bestScore)
                {
                    foundAny = true;
                    bestScore = score;
                    bestDestination = clean;

                    if (bestScore >= 2.0f && i >= 2)
                        break;
                }
            }

            return foundAny;
        }

        /// <summary>
        /// Drives arrival-based patrol with corridor flow, stuck detection, paced pauses, and territory dispersal.
        /// </summary>
        protected void TickSmartPatrol(
            float minRadius,
            float maxRadius,
            float pauseMin,
            float pauseMax,
            out bool isPaused)
        {
            isPaused = true;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;

            if (isPatrolMoving)
            {
                if (HasReachedDestination())
                {
                    agent.isStopped = true;
                    isPatrolMoving = false;
                    hasPatrolDestination = false;
                    patrolStuckTimer = 0f;
                    patrolPauseTimer = Random.Range(pauseMin, Mathf.Max(pauseMin, pauseMax));
                    isPaused = true;
                    return;
                }

                if (!agent.pathPending)
                {
                    if (agent.velocity.sqrMagnitude < 0.02f)
                    {
                        patrolStuckTimer += Time.deltaTime;
                        if (patrolStuckTimer >= patrolStuckTimeout)
                        {
                            agent.ResetPath();
                            agent.isStopped = true;
                            isPatrolMoving = false;
                            hasPatrolDestination = false;
                            patrolStuckTimer = 0f;
                            patrolPauseTimer = 0.25f;
                            isPaused = true;
                            return;
                        }
                    }
                    else
                    {
                        patrolStuckTimer = 0f;
                    }
                }

                isPaused = false;
                return;
            }

            patrolPauseTimer -= Time.deltaTime;
            if (patrolPauseTimer > 0f)
            {
                if (!agent.isStopped) agent.isStopped = true;
                isPaused = true;
                return;
            }

            Vector3? avoid = hasPendingAvoidOrigin ? (Vector3?)pendingAvoidOrigin : null;
            if (TryPickPatrolDestination(minRadius, maxRadius, out Vector3 nextDestination, avoid))
            {
                // Anchor the new territory at the dispersed destination rather than the crowded origin.
                if (updateTerritoryOnNextPatrolPick)
                {
                    territoryAnchor = nextDestination;
                    hasTerritoryAnchor = true;
                    updateTerritoryOnNextPatrolPick = false;
                }
                hasPendingAvoidOrigin = false;

                currentPatrolDestination = nextDestination;
                hasPatrolDestination = true;
                hasRequestedDestination = false;
                isPatrolMoving = true;
                patrolStuckTimer = 0f;
                agent.isStopped = false;
                agent.SetDestination(nextDestination);
                isPaused = false;
            }
            else
            {
                // Retry next frame when deferred by global frame budget; back off slightly if genuinely boxed in.
                patrolPauseTimer = HasPatrolPathBudget() ? 0.5f : 0f;
                isPaused = true;
            }
        }

        private static readonly RaycastHit[] losHitBuffer = new RaycastHit[16];

        /// <summary>
        /// Checks whether line of sight between two points is unobstructed by the given obstacle mask.
        /// Casts in both directions using RaycastNonAlloc so single-sided non-convex MeshCollider walls
        /// block vision from either side even when Physics.queriesHitBackfaces is disabled, and ignored
        /// self/target colliders never mask walls behind them.
        /// </summary>
        public static bool HasBidirectionalLineOfSight(
            Vector3 origin,
            Vector3 target,
            LayerMask obstacleMask,
            Transform selfRoot,
            Transform targetRoot)
        {
            if (obstacleMask.value == 0)
                return true;

            Vector3 delta = target - origin;
            float dist = delta.magnitude;
            if (dist <= 0.05f)
                return true;

            Vector3 dir = delta / dist;

            if (HasBlockingHitAlongRay(origin, dir, dist, obstacleMask, selfRoot, targetRoot))
                return false;

            // Reverse cast catches single-sided wall meshes whose normals face the opposite direction.
            if (HasBlockingHitAlongRay(target, -dir, dist, obstacleMask, selfRoot, targetRoot))
                return false;

            return true;
        }

        private static bool HasBlockingHitAlongRay(
            Vector3 origin,
            Vector3 dir,
            float dist,
            LayerMask obstacleMask,
            Transform selfRoot,
            Transform targetRoot)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, dir, losHitBuffer, dist, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = losHitBuffer[i].collider;
                if (col == null)
                    continue;

                if (!IsIgnoredLosHit(col.transform, selfRoot, targetRoot))
                    return true;
            }

            return false;
        }

        private static bool IsIgnoredLosHit(Transform hitTransform, Transform selfRoot, Transform targetRoot)
        {
            if (selfRoot != null && (hitTransform == selfRoot || hitTransform.IsChildOf(selfRoot)))
                return true;

            if (targetRoot != null && (hitTransform == targetRoot || hitTransform.IsChildOf(targetRoot) || hitTransform.root == targetRoot.root))
                return true;

            return false;
        }

        #endregion
    }
}