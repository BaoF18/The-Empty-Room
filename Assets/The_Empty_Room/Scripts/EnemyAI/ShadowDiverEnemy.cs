using System.Collections;
using System.Collections.Generic;
using TER.EnemyAI.Base;
using TER.Player.Core;
using TER.Flashlight;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace TER.EnemyAI
{
    [RequireComponent(typeof(AudioSource))]
    public class ShadowDiverEnemy : EnemyBase
    {
        private float lightCheckTimer = 0f;
        public float lightCheckInterval = 0.2f;
        public static List<ShadowDiverEnemy> activeDivers = new List<ShadowDiverEnemy>();
        private static ShadowDiverEnemy activeReachDiver = null;
        private static float globalReachCooldownUntil = 0f;
        private static float nextGlobalAutoHuntTime = 0f;

        [Header("Debug")]
        public bool forceHuntingMode = false;

        [Header("Hunting & LoS Settings")]
        [Tooltip("The maximum distance at which the enemy can sense the player's presence and sustain an active chase.")]
        public float stopAutoTrackDistance = 15f;
        [Tooltip("Maximum distance around the player within which a stalking diver can automatically enter Hunting mode on the periodic hunt cadence.")]
        [Min(1f)] public float huntActivationRadius = 20f;
        [Tooltip("Extra distance buffer beyond huntActivationRadius before an unspotted Phase-1 approach cancels, preventing boundary thrashing.")]
        [Min(0f)] public float huntApproachCancelBuffer = 2f;
        [Tooltip("Duration (seconds) to rotate 360 degrees at the Last Known Position before giving up and dispersing. Set to 0 to disperse immediately.")]
        [Min(0f)] public float lkpLookAroundTime = 1.5f;
        [Tooltip("Maximum time (seconds) spent traveling toward an obscured LKP before giving up and dispersing.")]
        [Min(1f)] public float lkpMaxTravelTime = 8f;
        [Tooltip("Seconds of near-zero movement while traveling to LKP before treating the path as blocked.")]
        [Min(0.5f)] public float lkpStuckTimeout = 2f;
        [Tooltip("Grace period (seconds) after a Shadow Diver finishes or cancels a reach kill before another diver can lock the player.")]
        [Min(0f)] public float postReachGraceDuration = 4f;

        [Header("Hunter Rotation Settings")]
        [Tooltip("Maximum number of Shadow Divers allowed in Hunting mode at the same time across the map.")]
        [Min(1)] public int maxConcurrentHunters = 1;
        [Tooltip("Minimum cooldown (seconds) before this diver can enter Hunting mode again after losing the player, fleeing, or finishing a kill.")]
        [Min(1f)] public float rehuntCooldown = 15f;
        [Tooltip("Interval (seconds) between automatic Hunting activations for the closest eligible diver within huntActivationRadius when a hunter slot is open.")]
        [Min(2f)] public float rehuntCheckInterval = 18f;
        [Tooltip("If enabled, a stalking diver that directly spots the player within sensory range after its rehunt cooldown will start hunting when a hunter slot is open.")]
        public bool spotToHuntAfterCooldown = true;

        private bool isTrackingLKP = false; // LKP = Last Known Position
        private Vector3 lastKnownPosition;
        private bool hasEverSpottedPlayerDuringHunt = false;
        private bool isLookingAroundAtLkp = false;
        private float lkpLookTimer = 0f;
        private float lkpTravelTimer = 0f;
        private float lkpStuckTimer = 0f;
        private float nextChaseRepathTime = 0f;
        private float nextAllowedHuntTime = 0f;
        private float nextStalkSpotCheckTime = 0f;
        private Transform cachedPlayerForRefs;

        [Header("Shadow Diver Settings")]
        public float vanishRadius = 2.5f;
        public float reachRadius = 6f;
        public LayerMask lightLayer;
        public LayerMask obstacleLayer;

        [Header("Sanity & Glitch")]
        public float glitchTriggerRadius = 15f;

        [Header("Stalking Jumpscare (Punishment)")]
        [Tooltip("2D source for screen-space jumpscare stingers. Spatial blend is forced to 0 at runtime.")]
        public AudioSource audioSource;
        public AudioClip[] jumpscareClips;
        [Tooltip("Scales the single jumpscare one-shot. 5 plays at full volume. The clip is not stacked.")]
        [Range(1, 5)] public int jumpscareVolumeBoost = 2;
        public AudioClip[] caveSoundClips;
        [Range(0f, 1f)] public float caveSoundVolume = 0.4f;

        [Header("Kill Jumpscare (Hunting Cinematic)")]
        public AudioClip corruptionClip;
        public AudioClip approachingClip;
        public AudioClip[] attackJumpscareClips;

        [Header("Ambience & Vanish Audio (3D)")]
        public AudioSource ambientSource;
        public AudioClip[] ambientClips;
        public AudioClip vanishClip;
        public float minAmbientInterval = 3f;
        public float maxAmbientInterval = 8f;
        private static float globalAmbientNextTime = 0f;

        [Header("Chase Audio Settings")]
        [Tooltip("Legacy reference. Chase music is played from one shared 2D source so it does not follow an enemy or stack.")]
        public AudioSource chaseAudioSource;

        [Tooltip("3D scream while this diver can see the player. A child source is created if this reference is shared with another slot.")]
        public AudioSource screamAudioSource;

        public AudioClip chaseMusicClip;
        public AudioClip spotScreamClip;

        private const float VoiceMinDistance = 3f;
        private const float VoiceMaxDistance = 24f;
        private const float AmbientMinDistance = 1.5f;
        private const float AmbientMaxDistance = 16f;
        private const float ChaseMusicMinDistance = 3f;
        private const float ChaseMusicMaxDistance = 20f;

        // One 2D chase bed (Single-player only). Multiplayer uses 3D AudioSource attached to this enemy.
        private static AudioSource sharedChaseMusic;
        private static ShadowDiverEnemy chaseMusicOwner;
        private AudioSource chaseMusic3DSource;

        // Encapsulates the active chase state to prevent redundant audio triggers
        private bool isActivelyChasing = false;

        // --- NEW FLEE SETTINGS ---
        [Header("Flee Behavior")]
        [Tooltip("The movement speed applied when the entity runs away from the flashlight.")]
        public float fleeSpeed = 12f;
        [Tooltip("How long the entity will run away before resuming normal behaviors.")]
        public float fleeDuration = 3.5f;

        private bool isFleeing = false;
        private float fleeTimer = 0f;
        private float defaultSpeed = 3.5f; // Cached normal speed
        private Vector3 fleeThreatPosition;
        private bool hasFleeThreatPosition = false;
        // -------------------------

        public bool IsHuntingMode => isHuntingMode;
        public bool IsReaching => isReaching;
        public bool IsJumpscaring => isJumpscaring;
        public bool IsActivelyChasing => isActivelyChasing;
        public bool IsFleeing => isFleeing;

        [Header("Integration Hooks")]
        public ParticleSystem reachParticles;

        [Header("Debug")]
        [Tooltip("Draw Scene-view Line-of-Sight raycast lines (green = clear, red = blocked).")]
        [SerializeField] private bool drawDebugLos = false;
        [Tooltip("Draw flat color-coded XZ range rings in the Scene view when this Shadow Diver is selected.")]
        [SerializeField] private bool drawRangeGizmos = true;
        [Tooltip("Keep drawing range rings even when this Shadow Diver is not selected.")]
        [SerializeField] private bool alwaysDrawRangeGizmos = false;
        [Tooltip("Show text labels on each range ring in the Scene view.")]
        [SerializeField] private bool drawRangeLabels = true;

        private bool isHuntingMode = false;
        private bool isReaching = false;
        private bool isJumpscaring = false;

        private GameObject cachedStalkJumpscareUI;
        private GameObject cachedKillJumpscareUI;
        private CameraGlitchEffect cameraGlitch;

        [Header("Stalking Behavior")]
        public float wanderRadius = 15f;
        public float stareTime = 4f;
        public float wanderTime = 6f;
        private float stalkTimer = 0f;
        private bool isWandering = false;

        private MaterialPropertyBlock propBlock;
        private Dictionary<Renderer, Color> originalEmissions = new Dictionary<Renderer, Color>();
        private readonly HashSet<Collider> darkenedLights = new HashSet<Collider>();
        private DamageDealer damageDealer;

        protected override bool ParticipatesInPatrolSeparation => true;
        protected override bool CanPlayHitReaction => base.CanPlayHitReaction && !isJumpscaring && !isReaching;

        protected override void Awake()
        {
            base.Awake();
            // Cache the DamageDealer from the child component and prevent unintended trigger-contact hits.
            damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer != null)
            {
                damageDealer.damageOnTriggerEnter = false;
            }

            // Ensure wardrobes and doors always block line of sight even if omitted on a prefab.
            if (obstacleLayer.value == 0)
            {
                obstacleLayer = LayerMask.GetMask("Wall", "Door", "Wardrobes", "Default");
            }
            else
            {
                obstacleLayer |= LayerMask.GetMask("Door", "Wardrobes");
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            activeDivers.Add(this);
            propBlock = new MaterialPropertyBlock();

            EnsureAudioSources();

            if (globalAmbientNextTime == 0f)
            {
                globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);
            }

            if (nextGlobalAutoHuntTime <= 0f)
            {
                nextGlobalAutoHuntTime = Time.time + rehuntCheckInterval;
            }

            // Cache the original agent speed to restore after fleeing
            if (agent != null) defaultSpeed = agent.speed;

            nextAllowedHuntTime = 0f;
            nextStalkSpotCheckTime = 0f;
            DecideBehavior();
        }

        public override void SetGddSpeed(float speed)
        {
            base.SetGddSpeed(speed);
            defaultSpeed = moveSpeed;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            activeDivers.Remove(this);
            if (activeDivers.Count == 0)
            {
                nextGlobalAutoHuntTime = 0f;
            }
            RestoreDarkenedLights();
            EndChaseState();
            if (audioSource != null) audioSource.Stop();
            ReleaseReachLock(applyGraceCooldown: true);
            hasEverSpottedPlayerDuringHunt = false;
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            nextChaseRepathTime = 0f;
            nextAllowedHuntTime = 0f;
            nextStalkSpotCheckTime = 0f;
            cachedPlayerForRefs = null;
            hasFleeThreatPosition = false;
            SetChasingAnimation(false);
        }

        private void DecideBehavior(bool allowHunting = true)
        {
            EndChaseState(); // Ensure all chase audio is stopped upon state transition

            isHuntingMode = allowHunting && forceHuntingMode && CanEnterHuntingMode();
            isReaching = false;
            isJumpscaring = false;
            isFleeing = false;
            hasFleeThreatPosition = false;
            SetChasingAnimation(false);
            isTrackingLKP = false; // Reset the tracking state
            hasEverSpottedPlayerDuringHunt = false;
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            nextChaseRepathTime = 0f;
            ResetSmartPatrolState();

            ChangeState(isHuntingMode ? EnemyState.Chasing : EnemyState.Idle);
        }

        private void ScheduleNextGlobalAutoHunt()
        {
            nextGlobalAutoHuntTime = Mathf.Max(nextGlobalAutoHuntTime, Time.time + rehuntCheckInterval);
        }

        private bool IsClosestEligibleAutoHunter(float myDistance)
        {
            for (int i = 0; i < activeDivers.Count; i++)
            {
                ShadowDiverEnemy other = activeDivers[i];
                if (other == null || other == this || !other.isActiveAndEnabled || !other.gameObject.activeInHierarchy)
                    continue;
                if (other.currentState == EnemyState.Dead || other.currentState == EnemyState.Stun ||
                    (other.healthComponent != null && other.healthComponent.IsDead))
                    continue;
                if (other.isHuntingMode || other.isReaching || other.isJumpscaring || other.isFleeing)
                    continue;
                if (other.playerTransform == null || Time.time < other.nextAllowedHuntTime)
                    continue;

                float otherDistance = other.GetFlatDistance(other.transform.position, other.playerTransform.position);
                if (otherDistance > other.huntActivationRadius)
                    continue;

                if (otherDistance < myDistance - 0.05f)
                    return false;
                if (Mathf.Abs(otherDistance - myDistance) <= 0.05f && other.GetInstanceID() < GetInstanceID())
                    return false;
            }

            return true;
        }

        private int CountActiveHunters()
        {
            int count = 0;
            for (int i = 0; i < activeDivers.Count; i++)
            {
                ShadowDiverEnemy diver = activeDivers[i];
                if (diver == null || diver == this || !diver.isActiveAndEnabled || !diver.gameObject.activeInHierarchy)
                    continue;
                if (diver.currentState == EnemyState.Dead || (diver.healthComponent != null && diver.healthComponent.IsDead))
                    continue;
                if (diver.isHuntingMode || diver.isReaching)
                    count++;
            }
            return count;
        }

        private bool CanEnterHuntingMode()
        {
            if (IsPlayerDead() || IsAnotherDiverReaching() || IsInGlobalReachGrace())
                return false;
            if (Time.time < nextAllowedHuntTime)
                return false;

            return forceHuntingMode || CountActiveHunters() < Mathf.Max(1, maxConcurrentHunters);
        }

        private void EnterHuntingMode(bool spottedDirectly)
        {
            isHuntingMode = true;
            isReaching = false;
            isJumpscaring = false;
            isFleeing = false;
            isTrackingLKP = false;
            hasEverSpottedPlayerDuringHunt = spottedDirectly;
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            nextChaseRepathTime = 0f;
            if (spottedDirectly && playerTransform != null)
            {
                lastKnownPosition = playerTransform.position;
            }

            ResetSmartPatrolState();
            ScheduleNextGlobalAutoHunt();
            ChangeState(EnemyState.Chasing);
        }

        private static void CleanupStaleReachLock()
        {
            if (activeReachDiver != null &&
                (!activeReachDiver.isActiveAndEnabled ||
                 !activeReachDiver.gameObject.activeInHierarchy ||
                 activeReachDiver.currentState == EnemyState.Dead ||
                 !activeReachDiver.isReaching))
            {
                activeReachDiver = null;
            }
        }

        private bool IsAnotherDiverReaching()
        {
            CleanupStaleReachLock();
            return activeReachDiver != null && activeReachDiver != this;
        }

        private bool CanStartReachKill()
        {
            CleanupStaleReachLock();
            return activeReachDiver == null && Time.time >= globalReachCooldownUntil;
        }

        private bool IsInGlobalReachGrace()
        {
            return Time.time < globalReachCooldownUntil;
        }

        private void ReleaseReachLock(bool applyGraceCooldown)
        {
            if (activeReachDiver == this)
            {
                activeReachDiver = null;
                if (applyGraceCooldown)
                {
                    globalReachCooldownUntil = Time.time + postReachGraceDuration;
                }
            }
        }

        private void GiveUpHuntAndDisperse(Vector3 avoidPoint)
        {
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            isTrackingLKP = false;
            hasEverSpottedPlayerDuringHunt = false;
            isHuntingMode = false;
            nextAllowedHuntTime = Time.time + rehuntCooldown;
            ScheduleNextGlobalAutoHunt();

            EndChaseState();
            QueuePostDispersePatrol(avoidPoint, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.3f);
            ChangeState(EnemyState.Idle);
        }

        protected override void HandleStateMachine()
        {
            CheckFlashlightExposure();
            if (isJumpscaring) return;

            // --- FLEEING LOGIC INJECTION ---
            if (isFleeing)
            {
                fleeTimer -= Time.deltaTime;
                if (fleeTimer <= 0)
                {
                    // Fleeing finished: restore normal speed, apply rehunt cooldown, and disperse into stalking patrol.
                    bool wasHuntingBeforeFlee = isHuntingMode;
                    Vector3 avoidPoint = hasFleeThreatPosition
                        ? fleeThreatPosition
                        : (playerTransform != null ? playerTransform.position : transform.position);
                    isFleeing = false;
                    hasFleeThreatPosition = false;
                    SetChasingAnimation(false);
                    agent.speed = defaultSpeed;
                    nextAllowedHuntTime = Time.time + rehuntCooldown;
                    if (wasHuntingBeforeFlee)
                    {
                        ScheduleNextGlobalAutoHunt();
                    }
                    DecideBehavior(allowHunting: false);
                    QueuePostDispersePatrol(avoidPoint, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.3f);
                }
                else if (!agent.pathPending && agent.remainingDistance < 2f)
                {
                    // If it reaches the flee destination too quickly, assign a new point further away
                    AssignFleeDestination();
                }
                return; // Suspend hunting/stalking logic while fleeing
            }
            // -------------------------------

            if (playerTransform == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) playerTransform = player.transform;
            }

            if (playerTransform != null && cachedPlayerForRefs != playerTransform)
            {
                cachedPlayerForRefs = playerTransform;
                cachedStalkJumpscareUI = null;
                cachedKillJumpscareUI = null;

                Transform[] allChildren = playerTransform.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < allChildren.Length; i++)
                {
                    Transform child = allChildren[i];
                    if (child.name == "Jumpscare_Screen") cachedStalkJumpscareUI = child.gameObject;
                    else if (child.name == "KillJumpscare_Screen") cachedKillJumpscareUI = child.gameObject;
                }

                cameraGlitch = playerTransform.GetComponentInChildren<CameraGlitchEffect>(true);
            }

            if (playerTransform == null) return;

            PlayAmbientSounds();

            float distanceToPlayer = GetFlatDistance(transform.position, playerTransform.position);

            if (distanceToPlayer <= glitchTriggerRadius)
            {
                float glitchIntensity = 1f - (distanceToPlayer / glitchTriggerRadius);
            }

            if (!isHuntingMode) ProcessStalking(distanceToPlayer);
            else ProcessHunting(distanceToPlayer);
        }

        private void PlayAmbientSounds()
        {
            if (ambientClips == null || ambientClips.Length == 0 || ambientSource == null || playerTransform == null) return;
            if (Time.time < globalAmbientNextTime) return;

            float myDistance = GetFlatDistance(transform.position, playerTransform.position);
            if (myDistance > AmbientMaxDistance) return;

            // One whisper per interval, from the closest diver the player can actually hear.
            for (int i = 0; i < activeDivers.Count; i++)
            {
                ShadowDiverEnemy other = activeDivers[i];
                if (other == null || other == this || !other.isActiveAndEnabled || other.playerTransform == null) continue;

                float otherDistance = other.GetFlatDistance(other.transform.position, other.playerTransform.position);
                if (otherDistance > AmbientMaxDistance) continue;
                if (otherDistance < myDistance - 0.05f) return;
                if (Mathf.Abs(otherDistance - myDistance) <= 0.05f && other.GetInstanceID() < GetInstanceID()) return;
            }

            int clipIndex = Random.Range(0, ambientClips.Length);
            globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);

            if (IsMultiplayerActive && IsServerOrOffline)
            {
                var netSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
                if (netSync != null && netSync.IsSpawned)
                {
                    netSync.PlayShadowAmbient3DClientRpc(clipIndex);
                    return;
                }
            }

            PlayAmbientClip3D(clipIndex);
        }

        /// <summary>
        /// Plays a 3D ambient whisper clip directly on this enemy's spatialized ambientSource.
        /// </summary>
        public void PlayAmbientClip3D(int clipIndex)
        {
            if (ambientSource == null || ambientClips == null || clipIndex < 0 || clipIndex >= ambientClips.Length)
                return;

            AudioClip clip = ambientClips[clipIndex];
            if (clip != null)
                ambientSource.PlayOneShot(clip, 1f);
        }

        private void ProcessStalking(float distance)
        {
            if (distance <= vanishRadius && !IsPlayerDead() && HasLineOfSight() &&
                !IsAnotherDiverReaching() && !IsInGlobalReachGrace())
            {
                StartCoroutine(StalkingJumpscareRoutine());
                return;
            }

            if (CanEnterHuntingMode())
            {
                if (spotToHuntAfterCooldown &&
                    distance <= stopAutoTrackDistance &&
                    Time.time >= nextStalkSpotCheckTime)
                {
                    nextStalkSpotCheckTime = Time.time + 0.2f;
                    if (HasLineOfSight())
                    {
                        EnterHuntingMode(spottedDirectly: true);
                        return;
                    }
                }

                if (forceHuntingMode)
                {
                    EnterHuntingMode(spottedDirectly: false);
                    return;
                }

                if (distance <= huntActivationRadius &&
                    Time.time >= nextGlobalAutoHuntTime &&
                    IsClosestEligibleAutoHunter(distance))
                {
                    EnterHuntingMode(spottedDirectly: false);
                    return;
                }
            }

            float maxDist = Mathf.Max(4f, wanderRadius);
            float minDist = Mathf.Clamp(maxDist * 0.45f, 3f, maxDist);
            float pauseMax = Mathf.Max(1f, stareTime);
            float pauseMin = Mathf.Max(0.5f, pauseMax * 0.75f);

            TickSmartPatrol(minDist, maxDist, pauseMin, pauseMax, out bool isPaused);
            isWandering = !isPaused;

            if (isPaused)
            {
                Vector3 lookPos = playerTransform.position;
                lookPos.y = transform.position.y;
                Vector3 lookDir = lookPos - transform.position;
                if (lookDir.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 5f);
                }
            }
        }

        private IEnumerator StalkingJumpscareRoutine()
        {
            if (playerTransform == null) yield break;

            isJumpscaring = true;
            agent.isStopped = true;

            var netSync = IsMultiplayerActive ? GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>() : null;
            bool useNetworkPipeline = netSync != null && netSync.IsSpawned && IsServerOrOffline;

            if (useNetworkPipeline)
            {
                var victimNet = playerTransform.GetComponentInParent<Unity.Netcode.NetworkObject>();
                if (victimNet == null)
                {
                    isJumpscaring = false;
                    VanishAndRelocate();
                    yield break;
                }

                ulong victimId = victimNet.OwnerClientId;
                int clipIdx = (jumpscareClips != null && jumpscareClips.Length > 0)
                    ? Random.Range(0, jumpscareClips.Length)
                    : 0;

                netSync.ServerBeginJumpscare(victimId, isLethalReach: false);
                netSync.ServerTriggerJumpscareApex(victimId, clipIdx, isLethalReach: false);

                float stalkTimer = 0f;
                while (stalkTimer < 0.5f)
                {
                    if (IsVictimInvalidForReach(victimId))
                    {
                        CancelCinematicAttack();
                        VanishAndRelocate();
                        yield break;
                    }
                    stalkTimer += Time.deltaTime;
                    yield return null;
                }

                Vector3 vanishPos = transform.position;
                bool victimStillAlive = !IsVictimInvalidForReach(victimId);
                netSync.ServerEndJumpscare(playVanishAtCurrentPos: true, vanishPos, victimStillAlive, stopAttackAudio: false);
                VanishAndRelocate();
                yield break;
            }

            // Single-player original stalking jumpscare preserved 100%.
            if (audioSource != null)
            {
                if (jumpscareClips != null && jumpscareClips.Length > 0)
                    PlayJumpscareClip(jumpscareClips[Random.Range(0, jumpscareClips.Length)]);
                if (caveSoundClips != null && caveSoundClips.Length > 0)
                {
                    AudioClip caveClip = caveSoundClips[Random.Range(0, caveSoundClips.Length)];
                    audioSource.PlayOneShot(caveClip, caveSoundVolume);
                }
            }

            if (cachedStalkJumpscareUI != null) cachedStalkJumpscareUI.SetActive(true);
            yield return new WaitForSeconds(0.5f);
            if (cachedStalkJumpscareUI != null) cachedStalkJumpscareUI.SetActive(false);

            VanishAndRelocate();
        }

        private void ProcessHunting(float distance)
        {
            if (isReaching || !agent.isOnNavMesh) return;

            // Abort hunting and disperse when the player is dead, another diver is killing, or during post-reach grace.
            if (IsPlayerDead() || IsAnotherDiverReaching() || IsInGlobalReachGrace())
            {
                GiveUpHuntAndDisperse(playerTransform.position);
                return;
            }

            bool canSeePlayer = HasLineOfSight();
            bool inSensoryRange = distance <= stopAutoTrackDistance;

            // Phase 1: Approaching silently before first sight (capped to huntActivationRadius + hysteresis buffer)
            if (!hasEverSpottedPlayerDuringHunt && !inSensoryRange && !isTrackingLKP)
            {
                float maxApproachDistance = huntActivationRadius + huntApproachCancelBuffer;
                if (!forceHuntingMode && distance > maxApproachDistance)
                {
                    GiveUpHuntAndDisperse(transform.position);
                    return;
                }

                agent.isStopped = false;
                SetDestinationThrottled(playerTransform.position, ref nextChaseRepathTime, 1.0f, 2.0f);

                // Halt chase audio if active during unspotted approach
                if (isActivelyChasing)
                {
                    EndChaseState();
                }
            }
            // Phase 2: Within sensory range (Line-of-sight tracking) or escaped past 15m after being spotted (LKP break-off)
            else
            {
                if (canSeePlayer && inSensoryRange)
                {
                    // Player spotted: cancel any LKP look-around, update destination, and trigger chase audio
                    hasEverSpottedPlayerDuringHunt = true;
                    isLookingAroundAtLkp = false;
                    lkpLookTimer = 0f;
                    lkpTravelTimer = 0f;
                    lkpStuckTimer = 0f;
                    agent.isStopped = false;
                    SetDestinationThrottled(playerTransform.position, ref nextChaseRepathTime, 0.25f);
                    lastKnownPosition = playerTransform.position;
                    isTrackingLKP = false;

                    TriggerChaseState();
                }
                else
                {
                    // Never lock onto the player's hidden position if this diver never actually saw them.
                    if (!hasEverSpottedPlayerDuringHunt)
                    {
                        GiveUpHuntAndDisperse(transform.position);
                        return;
                    }

                    // Halt chase audio once the player opens distance beyond stopAutoTrackDistance (15m).
                    if (!inSensoryRange && isActivelyChasing)
                    {
                        EndChaseState();
                    }

                    if (!isTrackingLKP)
                    {
                        // Player just broke LoS: keep the last visible position instead of cheating with hidden coords.
                        isTrackingLKP = true;
                        isLookingAroundAtLkp = false;
                        lkpLookTimer = 0f;
                        lkpTravelTimer = 0f;
                        lkpStuckTimer = 0f;
                        agent.isStopped = false;
                        if (!agent.hasPath || FlatSqrDistance(lastKnownPosition, agent.destination) >= 0.25f)
                        {
                            agent.SetDestination(lastKnownPosition);
                        }
                    }
                    else if (isLookingAroundAtLkp)
                    {
                        // Rotate 360 degrees at LKP to check surroundings before giving up
                        agent.isStopped = true;
                        float degreesPerSecond = 360f / Mathf.Max(lkpLookAroundTime, 0.1f);
                        transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f);
                        lkpLookTimer += Time.deltaTime;

                        if (lkpLookTimer >= lkpLookAroundTime)
                        {
                            GiveUpHuntAndDisperse(lastKnownPosition);
                            return;
                        }
                    }
                    else
                    {
                        agent.isStopped = false;
                        lkpTravelTimer += Time.deltaTime;

                        if (!agent.pathPending)
                        {
                            if (agent.velocity.sqrMagnitude < 0.02f)
                                lkpStuckTimer += Time.deltaTime;
                            else
                                lkpStuckTimer = 0f;
                        }

                        bool reachedLkp = !agent.pathPending && agent.remainingDistance <= 1.5f;
                        bool blockedOrTimedOut = lkpStuckTimer >= lkpStuckTimeout || lkpTravelTimer >= lkpMaxTravelTime;

                        // Inspect LKP upon arrival or if blocked by doors/wardrobes/other divers.
                        if (reachedLkp || blockedOrTimedOut)
                        {
                            if (lkpLookAroundTime > 0.05f)
                            {
                                isLookingAroundAtLkp = true;
                                lkpLookTimer = 0f;
                                agent.ResetPath();
                                agent.isStopped = true;
                            }
                            else
                            {
                                GiveUpHuntAndDisperse(lastKnownPosition);
                                return;
                            }
                        }
                    }
                }
            }

            // Trigger Cinematic Jumpscare only when no other diver is actively reaching and grace window elapsed.
            if (distance <= reachRadius && canSeePlayer && CanStartReachKill())
            {
                activeReachDiver = this;
                EndChaseState(); // Yield audio control to the jumpscare routine
                StartCoroutine(ShadowReachRoutine());
            }
        }


        private IEnumerator ShadowReachRoutine()
        {
            if (playerTransform == null)
            {
                ReleaseReachLock(applyGraceCooldown: false);
                yield break;
            }

            var netSync = IsMultiplayerActive ? GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>() : null;
            bool useNetworkPipeline = netSync != null && netSync.IsSpawned && IsServerOrOffline;
            ulong victimId = ulong.MaxValue;

            if (useNetworkPipeline)
            {
                var victimNet = playerTransform.GetComponentInParent<Unity.Netcode.NetworkObject>();
                if (victimNet == null)
                {
                    ReleaseReachLock(applyGraceCooldown: false);
                    yield break;
                }
                victimId = victimNet.OwnerClientId;
            }

            activeReachDiver = this;
            isReaching = true;
            isJumpscaring = true;
            agent.isStopped = true;

            PlayerMovementController singlePlayerMovement = null;
            if (useNetworkPipeline)
            {
                // Step 1 & 2 (Server): Lock victim movement/camera/interactions & broadcast 3D cues to teammates.
                netSync.ServerBeginJumpscare(victimId, isLethalReach: true);
            }
            else
            {
                // Single-player reach start: interrupt any open minigame/UI and lock victim controls cleanly.
                PlayerInteractionLock.ForceInterruptAll();
                if (reachParticles != null) reachParticles.Play();
                singlePlayerMovement = playerTransform.GetComponent<PlayerMovementController>();
                SetSinglePlayerVictimLocked(playerTransform, locked: true);
                if (cameraGlitch != null) cameraGlitch.StartCinematicGlitch();
                if (audioSource != null && corruptionClip != null)
                    audioSource.PlayOneShot(corruptionClip, 1f);
            }

            float targetDistance = 1.2f;
            float distanceToCover = GetFlatDistance(transform.position, playerTransform.position) - targetDistance;
            if (distanceToCover < 0) distanceToCover = 0;

            float originalSpeed = agent.speed;
            float originalStoppingDist = agent.stoppingDistance;

            agent.speed = Mathf.Max(0.1f, distanceToCover / 6f);
            agent.stoppingDistance = targetDistance;
            if (agent.isOnNavMesh) agent.isStopped = false;

            float timer = 0f;

            while (timer < 1f)
            {
                if (IsVictimInvalidForReach(victimId))
                {
                    CancelCinematicAttack();
                    yield break;
                }
                RotateTowardTargetFlat(playerTransform.position, 10f);
                timer += Time.deltaTime;
                yield return null;
            }

            if (useNetworkPipeline)
            {
                netSync.ServerTriggerJumpscareApproaching(victimId);
            }
            else if (audioSource != null && approachingClip != null)
            {
                audioSource.PlayOneShot(approachingClip, 1f);
            }

            while (timer < 6f)
            {
                if (IsVictimInvalidForReach(victimId))
                {
                    CancelCinematicAttack();
                    yield break;
                }
                SetDestinationThrottled(playerTransform.position, ref nextChaseRepathTime, 0.25f);
                RotateTowardTargetFlat(playerTransform.position, 10f);
                timer += Time.deltaTime;
                yield return null;
            }

            agent.isStopped = true;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetTrigger("Attack");
            }

            int apexClipIdx = (attackJumpscareClips != null && attackJumpscareClips.Length > 0)
                ? Random.Range(0, attackJumpscareClips.Length)
                : 0;

            if (useNetworkPipeline)
            {
                // Step 2.5 (Server): Synchronized Jumpscare Apex (victim full-screen UI + 2D max SFX, teammates 3D scream + lunge).
                netSync.ServerTriggerJumpscareApex(victimId, apexClipIdx, isLethalReach: true);
            }
            else
            {
                if (attackJumpscareClips != null && attackJumpscareClips.Length > 0)
                    PlayJumpscareClip(attackJumpscareClips[apexClipIdx]);
                if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(true);
            }

            float apexTimer = 0f;
            while (apexTimer < 2f)
            {
                if (IsVictimInvalidForReach(victimId))
                {
                    CancelCinematicAttack();
                    yield break;
                }
                RotateTowardTargetFlat(playerTransform.position, 14f);
                apexTimer += Time.deltaTime;
                yield return null;
            }

            // Step 4 (Server Resolution): Apply damage strictly on Server, then unlock victim and relocate.
            if (IsServerOrOffline && playerTransform != null && damageDealer != null)
            {
                damageDealer.DealDamageTo(playerTransform.gameObject);
                Debug.Log("[ShadowDiverEnemy] Jumpscare finished. Damage triggered via OOP DamageDealer!");
            }

            if (useNetworkPipeline)
            {
                bool victimStillAlive = !IsVictimInvalidForReach(victimId);
                netSync.ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position, victimStillAlive, stopAttackAudio: false);
            }
            else
            {
                if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(false);
                if (reachParticles != null) reachParticles.Stop();
                if (cameraGlitch != null) cameraGlitch.StopCinematicGlitch();
            }

            isReaching = false;
            isJumpscaring = false;
            nextAllowedHuntTime = Time.time + rehuntCooldown;
            ScheduleNextGlobalAutoHunt();
            ReleaseReachLock(applyGraceCooldown: true);
            ResetAgentState(originalSpeed, originalStoppingDist, singlePlayerMovement);
            RelocateToFarPoint(allowHuntingAfterRelocate: false);
        }

        /// <summary>
        /// Configures all ShadowDiver AudioSources for 3D multiplayer spatial audio.
        /// Called by EnemyNetworkSync.OnNetworkSpawn on both Server and Clients.
        /// </summary>
        public void ConfigureMultiplayerAudio()
        {
            EnsureAudioSources();
        }

        private void EnsureAudioSources()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource != null)
            {
                // Kept 2D strictly for targeted local-victim jumpscare stingers.
                audioSource.spatialBlend = 0f;
                audioSource.loop = false;
                audioSource.playOnAwake = false;
                audioSource.dopplerLevel = 0f;
                AudioManager.RegisterManagedSource(audioSource, AudioType.SFX);
            }

            bool screamIsShared = screamAudioSource == null
                || screamAudioSource == audioSource
                || screamAudioSource == chaseAudioSource
                || screamAudioSource == ambientSource;
            if (screamIsShared)
                screamAudioSource = GetOrCreateChild3DAudioSource("VoiceAudio3D", VoiceMinDistance, VoiceMaxDistance, loop: true, audioType: AudioType.SFX);
            else
            {
                Configure3DAudioSource(screamAudioSource, VoiceMinDistance, VoiceMaxDistance, loop: true);
                AudioManager.RegisterManagedSource(screamAudioSource, AudioType.SFX);
            }

            bool ambientIsShared = ambientSource == null || ambientSource == audioSource || ambientSource == screamAudioSource;
            if (ambientIsShared)
                ambientSource = GetOrCreateChild3DAudioSource("AmbientAudio3D", AmbientMinDistance, AmbientMaxDistance, loop: false, audioType: AudioType.Ambient);
            else
            {
                Configure3DAudioSource(ambientSource, AmbientMinDistance, AmbientMaxDistance, loop: false);
                AudioManager.RegisterManagedSource(ambientSource, AudioType.Ambient);
            }

            if (IsMultiplayerActive)
            {
                bool chaseIsShared = chaseAudioSource == null
                    || chaseAudioSource == audioSource
                    || chaseAudioSource == screamAudioSource
                    || chaseAudioSource == ambientSource;
                if (chaseIsShared)
                    chaseMusic3DSource = GetOrCreateChild3DAudioSource("ChaseMusic3D", ChaseMusicMinDistance, ChaseMusicMaxDistance, loop: true, audioType: AudioType.BGM);
                else
                {
                    chaseMusic3DSource = chaseAudioSource;
                    Configure3DAudioSource(chaseMusic3DSource, ChaseMusicMinDistance, ChaseMusicMaxDistance, loop: true);
                    AudioManager.RegisterManagedSource(chaseMusic3DSource, AudioType.BGM);
                }
            }
        }

        private AudioSource GetOrCreateChildSource(string childName)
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
            return source;
        }

        private static void Configure3D(AudioSource source, float minDistance, float maxDistance)
        {
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
        }

        private void PlayJumpscareClip(AudioClip clip)
        {
            if (audioSource == null || clip == null) return;
            float volume = Mathf.Clamp(jumpscareVolumeBoost / 5f, 0.2f, 1f);
            audioSource.PlayOneShot(clip, volume);
        }

        private void PlayVanishSound()
        {
            if (vanishClip == null) return;
            PlayClipAtPoint3D(vanishClip, transform.position + Vector3.up * 1.5f, 1f, VoiceMinDistance, VoiceMaxDistance);
        }

        private void AcquireSharedChaseMusic()
        {
            if (chaseMusicClip == null) return;
            EnsureSharedChaseMusic();

            if (chaseMusicOwner != null && chaseMusicOwner != this && chaseMusicOwner.isActiveAndEnabled && chaseMusicOwner.isActivelyChasing)
                return;

            chaseMusicOwner = this;
            if (!sharedChaseMusic.isPlaying || sharedChaseMusic.clip != chaseMusicClip)
            {
                sharedChaseMusic.clip = chaseMusicClip;
                sharedChaseMusic.loop = true;
                AudioManager.SetManagedSourceVolume(sharedChaseMusic, 1f, AudioType.BGM);
                sharedChaseMusic.Play();
            }
        }

        private void ReleaseSharedChaseMusic()
        {
            if (chaseMusicOwner != this) return;

            ShadowDiverEnemy nextOwner = null;
            float nearestSqr = float.MaxValue;
            Vector3 listenerPosition = playerTransform != null ? playerTransform.position : transform.position;
            for (int i = 0; i < activeDivers.Count; i++)
            {
                ShadowDiverEnemy other = activeDivers[i];
                if (other == null || other == this || !other.isActiveAndEnabled || !other.isActivelyChasing || other.chaseMusicClip == null)
                    continue;

                float sqr = (other.transform.position - listenerPosition).sqrMagnitude;
                if (sqr < nearestSqr)
                {
                    nearestSqr = sqr;
                    nextOwner = other;
                }
            }

            if (nextOwner != null)
            {
                chaseMusicOwner = nextOwner;
                if (sharedChaseMusic != null && sharedChaseMusic.clip != nextOwner.chaseMusicClip)
                {
                    sharedChaseMusic.clip = nextOwner.chaseMusicClip;
                    sharedChaseMusic.loop = true;
                    sharedChaseMusic.Play();
                }
                return;
            }

            chaseMusicOwner = null;
            if (sharedChaseMusic != null) sharedChaseMusic.Stop();
        }

        private static void EnsureSharedChaseMusic()
        {
            if (sharedChaseMusic != null) return;

            GameObject audioObject = new GameObject("ShadowDiver_ChaseMusic");
            sharedChaseMusic = audioObject.AddComponent<AudioSource>();
            sharedChaseMusic.spatialBlend = 0f;
            sharedChaseMusic.loop = true;
            sharedChaseMusic.playOnAwake = false;
            sharedChaseMusic.dopplerLevel = 0f;
            AudioManager.RegisterManagedSource(sharedChaseMusic, AudioType.BGM, 1f);
        }

        /// <summary>
        /// Encapsulates the logic for initiating the active chase state, including continuous audio cues.
        /// Prevents redundant audio triggers if the enemy is already in a chase state.
        /// </summary>
        private void TriggerChaseState()
        {
            if (isActivelyChasing) return;

            isActivelyChasing = true;
            SetChasingAnimation(true);

            // 3D scream follows this diver.
            if (screamAudioSource != null && spotScreamClip != null)
            {
                screamAudioSource.clip = spotScreamClip;
                screamAudioSource.loop = true;
                AudioManager.SetManagedSourceVolume(screamAudioSource, 1f, AudioType.SFX);
                screamAudioSource.Play();
            }

            if (IsMultiplayerActive)
            {
                if (chaseMusic3DSource == null)
                    EnsureAudioSources();

                if (chaseMusic3DSource != null && chaseMusicClip != null)
                {
                    chaseMusic3DSource.clip = chaseMusicClip;
                    chaseMusic3DSource.loop = true;
                    AudioManager.SetManagedSourceVolume(chaseMusic3DSource, 1f, AudioType.BGM);
                    chaseMusic3DSource.Play();
                }
            }
            else
            {
                AcquireSharedChaseMusic();
            }

            Debug.Log("[ShadowDiverEnemy] Chase State TRIGGERED. Playing looping scream and chase music.");
        }

        /// <summary>
        /// Unconditionally stops all 3D chase/scream AudioSources on this diver (safe during death or network despawn).
        /// </summary>
        public void ForceStopAllChaseAudio()
        {
            isActivelyChasing = false;

            if (screamAudioSource != null && screamAudioSource != audioSource && screamAudioSource.isPlaying)
                screamAudioSource.Stop();

            if (chaseAudioSource != null && chaseAudioSource.isPlaying)
                chaseAudioSource.Stop();

            if (chaseMusic3DSource != null && chaseMusic3DSource.isPlaying)
                chaseMusic3DSource.Stop();

            if (!IsMultiplayerActive)
                ReleaseSharedChaseMusic();
        }

        /// <summary>
        /// Cleans up the chase state, halting all continuous chase audio and resetting tracking flags.
        /// </summary>
        private void EndChaseState()
        {
            if (!isActivelyChasing) return;

            isActivelyChasing = false;
            SetChasingAnimation(isFleeing);

            if (screamAudioSource != null && screamAudioSource != audioSource)
                screamAudioSource.Stop();

            if (chaseMusic3DSource != null && chaseMusic3DSource.isPlaying)
                chaseMusic3DSource.Stop();

            if (!IsMultiplayerActive)
                ReleaseSharedChaseMusic();

            Debug.Log("[ShadowDiverEnemy] Chase State ENDED. Halting all chase audio.");
        }

        /// <summary>
        /// Overloaded method to reset the agent state, including restoring player movement
        /// and cancelling any ongoing cinematic glitch effects upon premature death.
        /// </summary>
        protected override void HandleDeath()
        {
            if (isHuntingMode || isReaching)
            {
                ScheduleNextGlobalAutoHunt();
            }
            EndChaseState();
            ReleaseReachLock(applyGraceCooldown: true);

            if (isReaching || isJumpscaring)
            {
                CancelCinematicAttack();
                Debug.Log("[ShadowDiverEnemy] Killed mid-jumpscare! Attack canceled.");
            }
            else if (IsMultiplayerActive && IsServerOrOffline)
            {
                // Failsafe: release any lingering server jumpscare lock even if local flags already cleared.
                var netSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
                if (netSync != null && netSync.IsLockingVictimOnServer)
                {
                    netSync.ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position);
                }
            }

            base.HandleDeath();
            RestoreDarkenedLights();
        }


        private float GetFlatDistance(Vector3 pos1, Vector3 pos2)
        {
            pos1.y = 0;
            pos2.y = 0;
            return Vector3.Distance(pos1, pos2);
        }

        private void ResetAgentState(float speed, float stopDist, PlayerMovementController playerMovement)
        {
            agent.speed = speed;
            agent.stoppingDistance = stopDist;
            if (playerMovement != null)
            {
                SetSinglePlayerVictimLocked(playerMovement.transform, locked: false);
            }
        }

        private bool IsVictimInvalidForReach(ulong victimId)
        {
            if (playerTransform == null || IsPlayerDead())
                return true;

            if (IsMultiplayerActive && victimId != ulong.MaxValue)
            {
                var survival = playerTransform.GetComponentInParent<TER.Player.Survival.PlayerSurvivalState>();
                if (survival != null && !survival.IsAlive)
                    return true;

                if (Unity.Netcode.NetworkManager.Singleton == null ||
                    !Unity.Netcode.NetworkManager.Singleton.ConnectedClients.ContainsKey(victimId))
                    return true;
            }

            return false;
        }

        private void RotateTowardTargetFlat(Vector3 worldTarget, float turnSpeed)
        {
            Vector3 dir = worldTarget - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(dir.normalized),
                    Time.deltaTime * turnSpeed);
            }
        }

        private static void SetSinglePlayerVictimLocked(Transform victim, bool locked)
        {
            if (victim == null) return;

            if (victim.TryGetComponent<PlayerMovementController>(out var movement))
                movement.enabled = !locked;

            if (victim.TryGetComponent<TER.Interaction.PlayerInteractor>(out var interactor))
                interactor.enabled = !locked;

            if (victim.TryGetComponent<TER.Combat.PlayerMeleeAttack>(out var melee))
                melee.enabled = !locked;

            if (victim.TryGetComponent<TER.TDKHOA.Items.ItemThrowController>(out var throwCtrl))
            {
                if (locked) throwCtrl.CancelCharge();
                throwCtrl.enabled = !locked;
            }

            if (victim.TryGetComponent<TER.TDKHOA.Items.ItemDropController>(out var dropCtrl))
                dropCtrl.enabled = !locked;

            if (victim.TryGetComponent<TER.Items.PlayerBombHandler>(out var bombHandler))
            {
                if (locked) bombHandler.CancelBombArming();
                bombHandler.enabled = !locked;
            }
        }

        private bool HasLineOfSight()
        {
            // Elevate the raycast origin to approximate eye level, preventing lower obstacles from triggering a false negative.
            Vector3 origin = transform.position + (Vector3.up * 1.6f);
            Vector3 target = playerTransform.position + (Vector3.up * 1.6f);

            bool clear = HasBidirectionalLineOfSight(origin, target, obstacleLayer, transform, playerTransform);
            if (drawDebugLos)
                Debug.DrawLine(origin, target, clear ? Color.green : Color.red);

            return clear;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (currentState == EnemyState.Dead || (healthComponent != null && healthComponent.IsDead)) return;
            if (((1 << other.gameObject.layer) & lightLayer) != 0)
            {
                darkenedLights.Add(other);
                ToggleLight(other, false);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (((1 << other.gameObject.layer) & lightLayer) != 0)
            {
                darkenedLights.Remove(other);
                if (!IsLightCoveredByAnotherLivingDiver(other))
                {
                    ToggleLight(other, true);
                }
            }
        }

        /// <summary>
        /// Restores all lights previously darkened by this diver unless another living diver still covers them.
        /// Unity does not invoke OnTriggerExit when colliders are disabled on death or despawn.
        /// </summary>
        public void RestoreDarkenedLights()
        {
            if (darkenedLights.Count == 0) return;

            foreach (Collider lightCol in darkenedLights)
            {
                if (lightCol == null) continue;
                if (!IsLightCoveredByAnotherLivingDiver(lightCol))
                {
                    ToggleLight(lightCol, true);
                }
            }

            darkenedLights.Clear();
        }

        private bool IsLightCoveredByAnotherLivingDiver(Collider lightCol)
        {
            if (lightCol == null) return false;
            Vector3 lightPos = lightCol.transform.position;

            for (int i = 0; i < activeDivers.Count; i++)
            {
                ShadowDiverEnemy diver = activeDivers[i];
                if (diver == null || diver == this || !diver.gameObject.activeInHierarchy) continue;
                if (diver.currentState == EnemyState.Dead || (diver.healthComponent != null && diver.healthComponent.IsDead)) continue;

                if (Vector3.Distance(diver.transform.position, lightPos) <= 12f)
                {
                    return true;
                }
            }

            return false;
        }

        private void ToggleLight(Collider c, bool turnOn)
        {
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            Light[] lights = c.GetComponentsInChildren<Light>();
            foreach (Light l in lights) l.enabled = turnOn;

            Renderer[] renderers = c.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers)
            {
                if (!originalEmissions.ContainsKey(r))
                {
                    Material sharedMat = r.sharedMaterial;
                    if (sharedMat != null && sharedMat.HasProperty("_EmissiveColor"))
                        originalEmissions[r] = sharedMat.GetColor("_EmissiveColor");
                    else
                        originalEmissions[r] = Color.black;
                }

                r.GetPropertyBlock(propBlock);
                Color targetColor = turnOn ? originalEmissions[r] : Color.black;
                propBlock.SetColor("_EmissiveColor", targetColor);
                r.SetPropertyBlock(propBlock);
            }
        }

        private void CancelCinematicAttack()
        {
            StopAllCoroutines();

            isReaching = false;
            isJumpscaring = false;
            ReleaseReachLock(applyGraceCooldown: true);

            if (reachParticles != null) reachParticles.Stop();

            if (IsMultiplayerActive && IsServerOrOffline)
            {
                var netSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
                if (netSync != null && netSync.IsSpawned)
                {
                    netSync.ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position);
                }
            }
            else if (IsTargetLocalPlayer(playerTransform))
            {
                if (cameraGlitch != null) cameraGlitch.StopCinematicGlitch();
                if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(false);
                if (cachedStalkJumpscareUI != null) cachedStalkJumpscareUI.SetActive(false);
                if (audioSource != null) audioSource.Stop();

                if (playerTransform != null)
                {
                    SetSinglePlayerVictimLocked(playerTransform, locked: false);
                }
            }

            // IMPORTANT: Restore nominal agent state and pathfinding behavior after a stun interruption.
            if (agent != null && agent.isOnNavMesh)
            {
                agent.speed = defaultSpeed;
                agent.stoppingDistance = stoppingDistance;
            }
        }

        private void VanishAndRelocate()
        {
            RelocateToFarPoint(allowHuntingAfterRelocate: true);
        }

        private void RelocateToFarPoint(bool allowHuntingAfterRelocate)
        {
            Vector3 anchorCenter = playerTransform != null ? playerTransform.position : transform.position;
            const float minWarpDistanceSq = 15f * 15f;
            const float minPlayerDistanceSq = 18f * 18f;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                float angle = Random.Range(0f, 360f);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                float dist = Random.Range(20f, 40f);
                Vector3 candidate = new Vector3(
                    anchorCenter.x + dir.x * dist,
                    transform.position.y,
                    anchorCenter.z + dir.z * dist);

                if (TrySampleCleanPoint(candidate, 3.0f, out Vector3 cleanPoint, usePatrolBudget: false) &&
                    FlatSqrDistance(cleanPoint, transform.position) >= minWarpDistanceSq &&
                    FlatSqrDistance(cleanPoint, anchorCenter) >= minPlayerDistanceSq)
                {
                    agent.Warp(cleanPoint);
                    SetTerritoryAnchor(cleanPoint);
                    DecideBehavior(allowHunting: allowHuntingAfterRelocate);
                    return;
                }
            }

            // Fallback to a flat 2D NavMesh sample if no clean complete-path candidate succeeded.
            Vector3 fallbackDir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            Vector3 fallbackPoint = new Vector3(
                anchorCenter.x + fallbackDir.x * 35f,
                transform.position.y,
                anchorCenter.z + fallbackDir.z * 35f);

            if (NavMesh.SamplePosition(fallbackPoint, out NavMeshHit hit, 15f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                SetTerritoryAnchor(hit.position);
                DecideBehavior(allowHunting: allowHuntingAfterRelocate);
            }
        }

        private void CheckFlashlightExposure()
        {
            // In multiplayer, EnemyNetworkSync.UpdateLocalPlayerInteractions() handles flashlight checks
            // uniformly for both Host and Client so vanish/rescue synchronization stays consistent.
            if (IsMultiplayerActive) return;

            if (Time.time < lightCheckTimer) return;
            lightCheckTimer = Time.time + lightCheckInterval;

            if (FlashlightController.Local != null && FlashlightController.Local.IsOn)
            {
                Vector3 targetPoint = transform.position + Vector3.up * 1.5f;
                LayerMask obstacleMask = LayerMask.GetMask("Default", "Wall", "Obstacle");

                bool isHitByLight = FlashlightController.Local.IsIlluminating(targetPoint, this.transform, obstacleMask);

                if (isHitByLight)
                {
                    // Refresh flee duration without spamming vanish audio or re-triggering flee every check interval.
                    if (isFleeing)
                    {
                        fleeTimer = fleeDuration;
                        return;
                    }

                    Debug.Log("Shadow Diver exposed to flashlight! Initiating flee protocol.");

                    PlayVanishSound();

                    if (isReaching || isJumpscaring)
                    {
                        CancelCinematicAttack();
                    }

                    // Replace relocation with dynamic fleeing
                    InitiateFleeSequence();
                }
            }
        }

        /// <summary>
        /// Server-authoritative flashlight reaction used in Multiplayer.
        /// Mirrors Single-player flee behavior: cancels any active grab and sprints away from the shiner,
        /// returning true only on the initial transition into fleeing so 3D audio is not spammed.
        /// </summary>
        public bool TryApplyFlashlightExposureFromServer(Vector3 shinerWorldPos)
        {
            if (!IsServerOrOffline) return false;
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun) return false;
            if (healthComponent != null && healthComponent.IsDead) return false;

            fleeThreatPosition = shinerWorldPos;
            hasFleeThreatPosition = true;

            if (isFleeing)
            {
                fleeTimer = fleeDuration;
                if (agent != null && agent.enabled && agent.isOnNavMesh &&
                    !agent.pathPending && agent.remainingDistance < 3f)
                {
                    AssignFleeDestination();
                }
                return false;
            }

            if (isReaching || isJumpscaring)
            {
                CancelCinematicAttack();
            }

            InitiateFleeSequence(shinerWorldPos);
            return true;
        }

        public void CancelCinematicAttackFromNetwork()
        {
            CancelCinematicAttack();
        }

        public void TriggerChaseAudioFromNetwork()
        {
            TriggerChaseState();
        }

        public void EndChaseAudioFromNetwork()
        {
            EndChaseState();
        }

        /// <summary>
        /// Forces the entity into a panicked state, running directly away from the threat/flashlight position.
        /// </summary>
        private void InitiateFleeSequence(Vector3? threatWorldPos = null)
        {
            EndChaseState();
            isFleeing = true;
            fleeTimer = fleeDuration;
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            isTrackingLKP = false;
            hasEverSpottedPlayerDuringHunt = false;
            nextChaseRepathTime = 0f;
            ResetSmartPatrolState();

            if (threatWorldPos.HasValue)
            {
                fleeThreatPosition = threatWorldPos.Value;
                hasFleeThreatPosition = true;
            }
            else if (playerTransform != null)
            {
                fleeThreatPosition = playerTransform.position;
                hasFleeThreatPosition = true;
            }

            SetChasingAnimation(true);

            if (agent != null && agent.isOnNavMesh)
            {
                agent.speed = fleeSpeed;
                agent.isStopped = false;
                AssignFleeDestination();
            }
        }

        /// <summary>
        /// Calculates an optimal NavMesh point to flee towards.
        /// Uses multi-angle NavMesh raycasting to prevent the entity from getting stuck against walls.
        /// </summary>
        private void AssignFleeDestination()
        {
            if (agent == null || !agent.isOnNavMesh) return;

            Vector3 threatPos = hasFleeThreatPosition
                ? fleeThreatPosition
                : (playerTransform != null ? playerTransform.position : transform.position - transform.forward);

            // Determine the flat base direction strictly away from the shiner/player.
            Vector3 baseFleeDirection = transform.position - threatPos;
            baseFleeDirection.y = 0f;
            baseFleeDirection = baseFleeDirection.sqrMagnitude > 0.001f
                ? baseFleeDirection.normalized
                : -transform.forward;

            Vector3 bestFleePoint = transform.position;
            float maxDistanceFromThreat = -1f;

            // Evaluate multiple escape angles (0 straight back, 45/-45 diagonal, 90/-90 sideways, etc.)
            float[] escapeAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f };

            foreach (float angle in escapeAngles)
            {
                // Rotate the base flee direction by the current angle
                Vector3 testDirection = Quaternion.Euler(0, angle, 0) * baseFleeDirection;
                Vector3 testTargetPos = transform.position + testDirection * 20f;

                NavMeshHit hit;

                // Cast a ray strictly on the NavMesh.
                // Returns true if the path is obstructed by a NavMesh boundary (e.g., a wall).
                bool isBlocked = NavMesh.Raycast(transform.position, testTargetPos, out hit, NavMesh.AllAreas);

                // If blocked by a wall, use the point right before the wall. Otherwise, use the full target.
                Vector3 validPoint = isBlocked ? hit.position : testTargetPos;

                float distToThreat = Vector3.Distance(validPoint, threatPos);

                // Select the evaluated point that keeps the entity furthest from the threat.
                if (distToThreat > maxDistanceFromThreat)
                {
                    maxDistanceFromThreat = distToThreat;
                    bestFleePoint = validPoint;
                }
            }
            // Command the agent to move to the best evaluated escape route
            agent.SetDestination(bestFleePoint);
        }

        /// <summary>
        /// Override methods of EnemyBase to handle stun behavior specific to ShadowDiverEnemy.
        /// </summary>
        public override void ApplyStun(float duration)
        {
            // 1. Interrupt any ongoing cinematic jumpscare routines
            if (isReaching || isJumpscaring)
            {
                CancelCinematicAttack();
                Debug.Log("[ShadowDiverEnemy] Jumpscare interrupted by STUN!");
            }
            else if (IsMultiplayerActive && IsServerOrOffline)
            {
                var netSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
                if (netSync != null && netSync.IsLockingVictimOnServer)
                {
                    netSync.ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position);
                }
            }

            // 2. Halt the active chase state and its associated continuous audio
            if (isActivelyChasing)
            {
                EndChaseState();
                Debug.Log("[ShadowDiverEnemy] Chase state aborted due to STUN.");
            }

            // 3. Force stop all local coroutines (failsafe against ongoing reaching delays)
            StopAllCoroutines();
            if (isFleeing && agent != null)
            {
                agent.speed = defaultSpeed;
            }
            isLookingAroundAtLkp = false;
            lkpLookTimer = 0f;
            lkpTravelTimer = 0f;
            lkpStuckTimer = 0f;
            isTrackingLKP = false;
            hasEverSpottedPlayerDuringHunt = false;
            isFleeing = false;
            hasFleeThreatPosition = false;
            SetChasingAnimation(false);
            nextChaseRepathTime = 0f;

            // 4. Execute base stun logic (stops agent, plays stun animation, etc.)
            base.ApplyStun(duration);
        }

#if UNITY_EDITOR
        private static GUIStyle rangeLabelStyle;

        private void OnDrawGizmos()
        {
            if (drawRangeGizmos && alwaysDrawRangeGizmos)
            {
                DrawRangeRings();
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (drawRangeGizmos && !alwaysDrawRangeGizmos)
            {
                DrawRangeRings();
            }
        }

        private void DrawRangeRings()
        {
            Vector3 center = transform.position + Vector3.up * 0.15f;
            Color prevColor = UnityEditor.Handles.color;

            if (vanishRadius > 0f)
                DrawFlatRangeRing(center, vanishRadius, new Color(1f, 0.25f, 0.25f, 0.95f), 2.5f, 20f, $"Stalk Jumpscare ({vanishRadius:0.#}m)");

            if (reachRadius > 0f)
                DrawFlatRangeRing(center, reachRadius, new Color(1f, 0.58f, 0.05f, 0.95f), 2.5f, 55f, $"Reach Kill ({reachRadius:0.#}m)");

            if (stopAutoTrackDistance > 0f)
                DrawFlatRangeRing(center, stopAutoTrackDistance, new Color(1f, 0.9f, 0.15f, 0.95f), 3f, 90f, $"Spot / Break-off ({stopAutoTrackDistance:0.#}m)");

            if (huntActivationRadius > 0f)
                DrawFlatRangeRing(center, huntActivationRadius, new Color(1f, 0.2f, 0.7f, 0.95f), 3f, 125f, $"Auto-Hunt ({huntActivationRadius:0.#}m)");

            if (huntApproachCancelBuffer > 0.01f)
            {
                float cancelRadius = huntActivationRadius + huntApproachCancelBuffer;
                DrawFlatRangeRing(center, cancelRadius, new Color(0.72f, 0.45f, 1f, 0.8f), 1.5f, 155f, $"Phase-1 Cancel ({cancelRadius:0.#}m)");
            }

            UnityEditor.Handles.color = prevColor;
        }

        private void DrawFlatRangeRing(Vector3 center, float radius, Color color, float thickness, float labelAngleDeg, string label)
        {
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.DrawWireDisc(center, Vector3.up, radius, thickness);

            if (!drawRangeLabels) return;

            if (rangeLabelStyle == null)
            {
                rangeLabelStyle = new GUIStyle(UnityEditor.EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            rangeLabelStyle.normal.textColor = color;
            float rad = labelAngleDeg * Mathf.Deg2Rad;
            Vector3 labelPos = center + new Vector3(Mathf.Cos(rad) * radius, 0.25f, Mathf.Sin(rad) * radius);
            UnityEditor.Handles.Label(labelPos, label, rangeLabelStyle);
        }
#endif
    }
}