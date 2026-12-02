using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using TER.EnemyAI.Base;
using TER.Player.Survival;
using TER.Player.Visibility;

namespace TER.EnemyAI
{
    public enum SensoryAggroReason : byte
    {
        Stare = 0,
        Proximity = 1
    }

    public class SensoryBorrowEnemy : EnemyBase
    {
        public static List<SensoryBorrowEnemy> AllEnemies = new List<SensoryBorrowEnemy>();
        public static event Action<bool> OnSuperChaseTriggered;

        [Header("Dual Detection Settings")]
        public float maxToleranceTime = 5.0f;
        public float centerScreenTolerance = 0.2f;

        [Tooltip("The maximum distance at which the enemy can detect the player staring at it.")]
        public float maxStareDistance = 20f;

        public LayerMask obstacleMask;

        [Header("Wander Settings (Idle)")]
        public float wanderRadius = 15f;
        public float wanderTime = 6f;
        public float idleWaitTime = 4f;
        [Tooltip("Calm patrol walk speed (m/s) matched to the Walking stride to prevent foot sliding.")]
        [Min(0.5f)] public float patrolWalkSpeed = 2.1f;
        [Tooltip("Chase sprint speed (m/s) used during Super Chase.")]
        [Min(1f)] public float superChaseSpeed = 7.0f;
        private float wanderTimer = 0f;
        private bool isWandering = false;

        [Header("Combat Settings (GDD 5.2)")]
        public float attackDamage = 20f;
        public float attackRange = 2.6f;
        [Tooltip("Cooldown (seconds) between continuous melee strikes while super chasing.")]
        public float attackCooldown = 0.85f;
        [Tooltip("Seconds from swing start until melee damage impact is evaluated.")]
        [Min(0.05f)] public float attackImpactDelay = 0.30f;
        [Tooltip("Seconds movement/state stays locked during a fast melee swing.")]
        [Min(0.1f)] public float attackLockDuration = 0.65f;
        [Tooltip("Animator AttackSpeed multiplier for rapid furious strikes.")]
        [Min(0.5f)] public float attackAnimSpeed = 1.6f;
        [Tooltip("Eye height offset used for line-of-sight checks against walls, doors, and wardrobes.")]
        [Min(0.1f)] public float eyeHeight = 1.5f;
        [HideInInspector] public float difficultyMultiplier = 1f;
        private float lastAttackTime = -99f;

        [Header("Personal Space Agitation (Calm State)")]
        [Tooltip("Distance within which standing near this enemy (with LoS) rapidly builds anger even without looking at it.")]
        [Min(1f)] public float personalSpaceRadius = 3.5f;
        [Tooltip("Distance within which bumping into this enemy triggers Super Chase immediately.")]
        [Min(0.5f)] public float instantAggroRadius = 1.6f;
        [Tooltip("Anger build-up speed multiplier while a player invades personal space.")]
        [Min(1f)] public float proximityAngerMultiplier = 2.75f;
        [Tooltip("Angular speed (deg/s) for the creepy head snap toward a nearby player (allows full 180-degree neck twist).")]
        [Min(60f)] public float headSnapSpeed = 540f;
        [Tooltip("Angular speed (deg/s) for the head returning to forward alignment when calm or chasing.")]
        [Min(60f)] public float headReturnSpeed = 360f;
        [Tooltip("Duration (seconds) of the body whip-turn when Super Chase starts so the torso snaps to meet the head.")]
        [Min(0.05f)] public float chaseBodyWhipDuration = 0.22f;

        [Header("Audio Settings")]
        public AudioClip lookClip;
        [Tooltip("Legacy single crack clip (used automatically if crackClips array is empty).")]
        public AudioClip crackClip;
        [Tooltip("Bone-crack clips played on EVERY Super Chase trigger (picks randomly if multiple).")]
        public AudioClip[] crackClips;
        [Tooltip("Voice clips played simultaneously with crack ONLY when aggroed by staring or SensoryDevice.")]
        public AudioClip[] stareAggroVoiceClips;
        [Tooltip("Voice clips played simultaneously with crack ONLY when aggroed by standing too close / touching.")]
        public AudioClip[] proximityAggroVoiceClips;
        public AudioClip screamClip;
        public AudioClip musicClip;

        [Tooltip("2D buildup heard while this enemy is being watched. Volume follows anger.")]
        public AudioSource buildUpSource;
        [Tooltip("3D voice for the crack and the chase scream. Spatial blend is forced at runtime.")]
        public AudioSource screamSource;
        [Tooltip("Legacy reference. Chase music plays from one shared 2D source so several enemies do not stack it.")]
        public AudioSource musicSource;

        private const float VoiceMinDistance = 3f;
        private const float VoiceMaxDistance = 22f;
        private const float BuildUpMinDistance = 2f;
        private const float BuildUpMaxDistance = 18f;
        private const float ChaseMusicMinDistance = 3f;
        private const float ChaseMusicMaxDistance = 20f;
        private const float ReverbMinDistance = 3f;
        private const float ReverbMaxDistance = 7f;

        // One 2D chase bed (Single-player only). Multiplayer uses a 3D AudioSource attached to this enemy.
        private static AudioSource sharedChaseMusic;
        private static SensoryBorrowEnemy chaseMusicOwner;
        private AudioSource chaseMusic3DSource;
        private AudioReverbZone cachedReverbZone;

        public bool isObservedByDevice = false;
        public float DangerPercentage => currentAnger / maxToleranceTime;

        private float currentAnger = 0f;
        private bool isSuperChasing = false;
        private Camera mainCam;
        private float stareGraceTimer = 0f;
        private float nextRepathTime = 0f;
        private float nextStareCheckTime = 0f;
        private bool cachedDirectStare = false;
        private Coroutine chaseAudioCoroutine;
        private Coroutine attackCoroutine;
        private bool isCurrentlyAttacking = false;
        private bool attackImpactTriggered = false;
        private bool isHeadTwisting = false;
        private SensoryAggroReason lastAggroReason = SensoryAggroReason.Stare;
        private float bodyWhipTurnTimer = 0f;
        private float currentHeadYaw = 0f;
        private float currentHeadPitch = 0f;
        private Transform neckBone;
        private Transform headBone;
        private bool headBonesCached = false;
        private DamageDealer damageDealer;
        private TER.EnemyAI.Networking.EnemyNetworkSync cachedNetSync;

        public bool IsHeadTwisting => isHeadTwisting;
        public bool IsSuperChasing => isSuperChasing;
        public SensoryAggroReason LastAggroReason => lastAggroReason;

        public void SetSyncedAngerForClient(float anger)
        {
            if (!IsServerOrOffline)
                currentAnger = anger;
        }

        public void SetSyncedSuperChasingForClient(bool active)
        {
            if (!IsServerOrOffline)
                isSuperChasing = active;
        }

        public void StopChaseAndResetAudioFromNetwork(bool forceClearPenalty = false)
        {
            StopChaseAndResetAudio(forceClearPenalty);
        }

        protected override bool ParticipatesInPatrolSeparation => true;
        protected override bool CanPlayHitReaction => base.CanPlayHitReaction && !isCurrentlyAttacking;

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer != null)
            {
                damageDealer.damageOnTriggerEnter = false;
            }
            cachedNetSync = GetComponent<TER.EnemyAI.Networking.EnemyNetworkSync>();
            cachedReverbZone = GetComponentInChildren<AudioReverbZone>(true);
            CacheHeadBones();

            // Ensure doors and wardrobes always block direct-stare line of sight.
            if (obstacleMask.value == 0)
            {
                obstacleMask = LayerMask.GetMask("Wall", "Door", "Wardrobes", "Default");
            }
            else
            {
                obstacleMask |= LayerMask.GetMask("Door", "Wardrobes");
            }

            if (agent != null)
            {
                agent.speed = patrolWalkSpeed;
            }

            ConfigureLocalAudio();
        }

        public override void SetGddSpeed(float speed)
        {
            base.SetGddSpeed(speed);
            superChaseSpeed = Mathf.Max(superChaseSpeed, speed);
            patrolWalkSpeed = Mathf.Clamp(speed * 0.2f, 2.0f, 3.2f);
            if (agent != null)
            {
                agent.speed = isSuperChasing ? superChaseSpeed : patrolWalkSpeed;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            AllEnemies.Add(this);
            isHeadTwisting = false;
            bodyWhipTurnTimer = 0f;
            currentHeadYaw = 0f;
            currentHeadPitch = 0f;
            SetChasingAnimation(false);
            if (agent != null)
            {
                agent.speed = patrolWalkSpeed;
            }

            ConfigureLocalAudio();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            AllEnemies.Remove(this);
            isHeadTwisting = false;
            bodyWhipTurnTimer = 0f;
            currentHeadYaw = 0f;
            currentHeadPitch = 0f;
            if (agent != null) agent.updateRotation = true;
            CancelPendingAttack();
            StopChaseAndResetAudio(forceClearPenalty: false);
        }

        private void CacheHeadBones()
        {
            if (headBonesCached) return;
            CacheAnimator();
            if (enemyAnimator == null) return;

            headBonesCached = true;
            if (enemyAnimator.isHuman)
            {
                headBone = enemyAnimator.GetBoneTransform(HumanBodyBones.Head);
                neckBone = enemyAnimator.GetBoneTransform(HumanBodyBones.Neck);
            }
        }

        private void LateUpdate()
        {
            if (currentState == EnemyState.Dead || (healthComponent != null && healthComponent.IsDead))
            {
                currentHeadYaw = 0f;
                currentHeadPitch = 0f;
                return;
            }

            bool shouldLockHead = isHeadTwisting || (isSuperChasing && bodyWhipTurnTimer > 0f);
            TickHeadTwist(playerTransform, shouldLockHead);
        }

        /// <summary>
        /// Rotates Neck (25%) and Head (75%) in world space after Animator evaluation so the head can
        /// twist up to a full 180 degrees toward the target while the body holds its heading.
        /// Called from LateUpdate on Host/Single-player and from EnemyNetworkSync.LateUpdate on Clients.
        /// </summary>
        public void TickHeadTwist(Transform target, bool active)
        {
            if (!headBonesCached) CacheHeadBones();
            if (headBone == null) return;

            float targetYaw = 0f;
            float targetPitch = 0f;

            if (active && target != null)
            {
                Vector3 targetEye = target.position + Vector3.up * eyeHeight;
                Vector3 toTarget = targetEye - headBone.position;
                Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
                float flatDist = flatToTarget.magnitude;

                if (flatDist > 0.05f)
                {
                    targetYaw = Vector3.SignedAngle(transform.forward, flatToTarget / flatDist, Vector3.up);
                    targetPitch = Mathf.Clamp(-Mathf.Atan2(toTarget.y, flatDist) * Mathf.Rad2Deg, -25f, 25f);
                }
            }

            float speed = active ? headSnapSpeed : headReturnSpeed;
            currentHeadYaw = Mathf.MoveTowards(currentHeadYaw, targetYaw, speed * Time.deltaTime);
            currentHeadPitch = Mathf.MoveTowards(currentHeadPitch, targetPitch, speed * 0.5f * Time.deltaTime);

            if (Mathf.Abs(currentHeadYaw) < 0.05f && Mathf.Abs(currentHeadPitch) < 0.05f)
                return;

            if (neckBone != null)
            {
                Quaternion neckYaw = Quaternion.AngleAxis(currentHeadYaw * 0.25f, Vector3.up);
                neckBone.rotation = neckYaw * neckBone.rotation;

                Quaternion headYaw = Quaternion.AngleAxis(currentHeadYaw * 0.75f, Vector3.up);
                headBone.rotation = headYaw * headBone.rotation;
            }
            else
            {
                Quaternion fullYaw = Quaternion.AngleAxis(currentHeadYaw, Vector3.up);
                headBone.rotation = fullYaw * headBone.rotation;
            }

            if (Mathf.Abs(currentHeadPitch) >= 0.05f)
            {
                Vector3 pitchAxis = Quaternion.AngleAxis(currentHeadYaw, Vector3.up) * transform.right;
                Quaternion pitchRot = Quaternion.AngleAxis(currentHeadPitch, pitchAxis);
                headBone.rotation = pitchRot * headBone.rotation;
            }
        }

        protected override void HandleStateMachine()
        {
            if (IsPlayerDead())
            {
                isHeadTwisting = false;
                bodyWhipTurnTimer = 0f;
                if (agent != null) agent.updateRotation = true;
                CancelPendingAttack();
                if (isSuperChasing)
                {
                    Vector3 deadPos = playerTransform != null ? playerTransform.position : transform.position;
                    StopChaseAndResetAudio(forceClearPenalty: true);
                    QueuePostDispersePatrol(deadPos, updateTerritoryAnchorAfterDisperse: true, initialPauseJitterMax: 0.3f);
                }
                else
                {
                    // Remain passive when the player is already dead instead of building anger from a dead camera.
                    isObservedByDevice = false;
                    cachedDirectStare = false;
                    stareGraceTimer = 0f;
                    if (currentAnger > 0f) currentAnger = 0f;
                    if (buildUpSource != null && buildUpSource.isPlaying) buildUpSource.Stop();
                }

                ProcessWandering();
                return;
            }

            if (isSuperChasing)
            {
                if (playerTransform != null)
                {
                    // Whip-turn the body sharply to catch up with the twisted head at chase start.
                    if (bodyWhipTurnTimer > 0f)
                    {
                        bodyWhipTurnTimer -= Time.deltaTime;
                        RotateTowardsPlayer(24f);
                    }

                    if (isCurrentlyAttacking)
                    {
                        RotateTowardsPlayer(12f);
                        return;
                    }

                    float distToPlayer = GetFlatDistanceToPlayer();
                    bool inStrikeRange = distToPlayer <= attackRange && HasLineOfSightToPlayer();

                    if (inStrikeRange && Time.time >= lastAttackTime + attackCooldown)
                    {
                        PerformAttack();
                        return;
                    }

                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                    {
                        agent.isStopped = false;
                        SetDestinationThrottled(playerTransform.position, ref nextRepathTime, 0.15f);
                    }
                }
                return;
            }

            // Personal space agitation (calm state): freeze body heading while twisting only the head (up to 180 deg).
            bool isPersonalSpaceInvaded = false;
            if (playerTransform != null)
            {
                float verticalDelta = Mathf.Abs(playerTransform.position.y - transform.position.y);
                float flatDist = GetFlatDistanceToPlayer();

                if (verticalDelta <= 2.5f && flatDist <= personalSpaceRadius && HasLineOfSightToPlayer())
                {
                    isPersonalSpaceInvaded = true;
                    isHeadTwisting = true;

                    if (flatDist <= instantAggroRadius)
                    {
                        currentAnger = maxToleranceTime;
                        TriggerSuperChase(SensoryAggroReason.Proximity);
                        if (Time.time >= lastAttackTime + attackCooldown)
                        {
                            PerformAttack();
                        }
                        return;
                    }

                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                    {
                        agent.isStopped = true;
                        agent.updateRotation = false;
                    }
                    currentAnger += Time.deltaTime * proximityAngerMultiplier;
                    UpdateBuildUpAudio();

                    if (currentAnger >= maxToleranceTime)
                    {
                        TriggerSuperChase(SensoryAggroReason.Proximity);
                        return;
                    }
                }
            }

            if (isPersonalSpaceInvaded)
            {
                currentAnger = Mathf.Clamp(currentAnger, 0f, maxToleranceTime);
                return;
            }

            if (isHeadTwisting)
            {
                isHeadTwisting = false;
                if (agent != null) agent.updateRotation = true;
            }

            bool isStaredDirectly = false;
            if (!IsMultiplayerActive)
            {
                if (Time.time >= nextStareCheckTime)
                {
                    nextStareCheckTime = Time.time + 0.1f;
                    cachedDirectStare = CheckDirectStare();
                }
                isStaredDirectly = cachedDirectStare;
            }

            if (isStaredDirectly)
            {
                stareGraceTimer = 0.5f;
                if (playerTransform == null && mainCam != null)
                {
                    playerTransform = mainCam.transform.root;
                }
            }
            else if (stareGraceTimer > 0f)
            {
                stareGraceTimer -= Time.deltaTime;
                isStaredDirectly = true;
            }

            if (isObservedByDevice || isStaredDirectly)
            {
                currentAnger += Time.deltaTime;
                UpdateBuildUpAudio();

                if (currentAnger >= maxToleranceTime) TriggerSuperChase(SensoryAggroReason.Stare);
            }
            else
            {
                currentAnger -= Time.deltaTime * 1.5f;

                if (buildUpSource != null && buildUpSource.isPlaying)
                {
                    buildUpSource.volume = DangerPercentage;
                    if (currentAnger <= 0f) buildUpSource.Stop();
                }
            }

            currentAnger = Mathf.Clamp(currentAnger, 0f, maxToleranceTime);

            // Process idle wandering while not super chasing
            if (!isSuperChasing) ProcessWandering();
        }

        private void UpdateBuildUpAudio()
        {
            if (buildUpSource != null && lookClip != null)
            {
                if (!buildUpSource.isPlaying)
                {
                    buildUpSource.clip = lookClip;
                    buildUpSource.loop = true;
                    buildUpSource.Play();
                }
                buildUpSource.volume = DangerPercentage;
            }
        }

        private float GetFlatDistanceToPlayer()
        {
            if (playerTransform == null) return float.MaxValue;
            Vector3 a = transform.position;
            Vector3 b = playerTransform.position;
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void RotateTowardsPlayer(float turnSpeed)
        {
            if (playerTransform == null) return;
            Vector3 dir = playerTransform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(dir.normalized),
                    Time.deltaTime * turnSpeed);
            }
        }

        private bool HasLineOfSightToPlayer()
        {
            if (playerTransform == null) return false;

            Vector3 origin = transform.position + Vector3.up * eyeHeight;
            Vector3 target = playerTransform.position + Vector3.up * eyeHeight;
            Vector3 toTarget = target - origin;
            float dist = toTarget.magnitude;
            if (dist < 0.05f) return true;

            if (Physics.Raycast(origin, toTarget / dist, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.root == playerTransform.root)
                {
                    return true;
                }
                return false;
            }

            return true;
        }

        private void ProcessWandering()
        {
            float maxDist = Mathf.Max(4f, wanderRadius);
            float minDist = Mathf.Clamp(maxDist * 0.45f, 3f, maxDist);
            TickSmartPatrol(minDist, maxDist, patrolPauseMin, patrolPauseMax, out bool isPaused);
            isWandering = !isPaused;
        }

        /// <summary>
        /// Determines if the player is looking directly at the enemy within a specified distance limit.
        /// </summary>
        /// <returns>True if the enemy is near the center of the viewport and not obscured by environment.</returns>
        private bool CheckDirectStare()
        {
            if (mainCam == null || !mainCam.gameObject.activeInHierarchy)
            {
                mainCam = Camera.main;
                if (mainCam == null)
                {
                    var localPlayer = PlayerVisibilityController.ActivePlayers.Find(p => p != null && p.IsOwner);
                    if (localPlayer != null)
                    {
                        mainCam = localPlayer.GetComponentInChildren<Camera>(false);
                    }
                }
            }

            if (mainCam == null) return false;

            Vector3 startPos = mainCam.transform.position;
            Vector3 targetPos = transform.position + Vector3.up * 1.5f;
            float dist = Vector3.Distance(startPos, targetPos);

            // Immediately abort if the player is beyond the maximum staring detection range
            if (dist > maxStareDistance) return false;

            Vector3 vp = mainCam.WorldToViewportPoint(targetPos);

            // Verify if the enemy is in front of the camera and within the center tolerance zone
            if (vp.z > 0 && Mathf.Abs(vp.x - 0.5f) < centerScreenTolerance && Mathf.Abs(vp.y - 0.5f) < centerScreenTolerance)
            {
                Vector3 dir = (targetPos - startPos).normalized;

                if (Physics.Raycast(startPos, dir, out RaycastHit hit, dist, obstacleMask))
                {
                    // Ignore collisions with the enemy itself or its children
                    if (hit.collider.transform.IsChildOf(this.transform) || hit.collider.gameObject == this.gameObject) return true;
                    // Ignore collisions originating from the player/camera hierarchy
                    if (hit.collider.transform.root == mainCam.transform.root) return true;

                    // The line of sight is obstructed by the environment
                    return false;
                }

                // Clear path to the enemy
                return true;
            }
            return false;
        }

        /// <summary>
        /// Feeds a server-validated stare observation from any connected player (Host or Client)
        /// into the unified stare grace timer so anger builds at exact 1.0x single-player speed.
        /// </summary>
        public void NotifyNetworkStare(Transform starrer)
        {
            if (!IsServerOrOffline) return;
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun) return;
            if (healthComponent != null && healthComponent.IsDead) return;

            stareGraceTimer = 0.5f;
            // Preserve a nearby personal-space invader as primary target rather than flickering to a distant starrer.
            if (starrer != null && !isSuperChasing && !isHeadTwisting)
            {
                playerTransform = starrer;
            }
        }

        /// <summary>
        /// Called on remote Clients by EnemyNetworkSync so contextual aggro voice lines match the Server's trigger cause.
        /// </summary>
        public void TriggerSuperChaseFromNetwork(SensoryAggroReason reason)
        {
            TriggerSuperChase(reason);
        }

        private void TriggerSuperChase(SensoryAggroReason reason = SensoryAggroReason.Stare)
        {
            lastAggroReason = reason;
            isSuperChasing = true;
            isHeadTwisting = false;
            bodyWhipTurnTimer = chaseBodyWhipDuration;
            nextRepathTime = 0f;
            ResetSmartPatrolState();
            if (agent != null)
            {
                agent.updateRotation = true;
                if (agent.enabled) agent.speed = Mathf.Max(superChaseSpeed, moveSpeed * 2f);
            }

            SetChasingAnimation(true);

            if (buildUpSource != null) buildUpSource.Stop();
            if (cachedReverbZone != null) cachedReverbZone.enabled = true;

            if (screamSource != null)
            {
                AudioClip selectedCrack = PickRandomValidClip(crackClips) ?? crackClip;
                if (selectedCrack != null)
                {
                    screamSource.PlayOneShot(selectedCrack);
                }

                AudioClip[] contextualVoices = (reason == SensoryAggroReason.Proximity)
                    ? proximityAggroVoiceClips
                    : stareAggroVoiceClips;
                AudioClip selectedVoice = PickRandomValidClip(contextualVoices);
                if (selectedVoice != null)
                {
                    screamSource.PlayOneShot(selectedVoice);
                }
            }

            if (chaseAudioCoroutine != null) StopCoroutine(chaseAudioCoroutine);
            chaseAudioCoroutine = StartCoroutine(PlayChaseAudioRoutine());
            OnSuperChaseTriggered?.Invoke(true);
        }

        private static AudioClip PickRandomValidClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            AudioClip chosen = clips[UnityEngine.Random.Range(0, clips.Length)];
            if (chosen != null) return chosen;

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) return clips[i];
            }
            return null;
        }

        private bool AnyOtherEnemySuperChasing()
        {
            for (int i = 0; i < AllEnemies.Count; i++)
            {
                SensoryBorrowEnemy other = AllEnemies[i];
                if (other != null && other != this && other.isActiveAndEnabled && other.isSuperChasing)
                    return true;
            }
            return false;
        }

        private void StopChaseAndResetAudio(bool forceClearPenalty)
        {
            CancelPendingAttack();
            isHeadTwisting = false;
            bodyWhipTurnTimer = 0f;
            SetChasingAnimation(false);
            if (agent != null) agent.updateRotation = true;
            if (chaseAudioCoroutine != null)
            {
                StopCoroutine(chaseAudioCoroutine);
                chaseAudioCoroutine = null;
            }

            if (buildUpSource != null && buildUpSource.isPlaying) buildUpSource.Stop();
            if (screamSource != null && screamSource.isPlaying) screamSource.Stop();
            if (musicSource != null && musicSource.isPlaying) musicSource.Stop();
            if (chaseMusic3DSource != null && chaseMusic3DSource.isPlaying) chaseMusic3DSource.Stop();
            if (cachedReverbZone != null) cachedReverbZone.enabled = false;

            if (agent != null && agent.enabled)
            {
                agent.speed = patrolWalkSpeed;
            }

            isObservedByDevice = false;
            currentAnger = 0f;
            cachedDirectStare = false;
            nextStareCheckTime = 0f;
            nextRepathTime = 0f;
            stareGraceTimer = 0f;

            if (isSuperChasing)
            {
                isSuperChasing = false;
                if (forceClearPenalty || !AnyOtherEnemySuperChasing())
                {
                    OnSuperChaseTriggered?.Invoke(false);
                }
            }

            if (!IsMultiplayerActive)
            {
                ReleaseSharedChaseMusic();
            }
        }

        /// <summary>
        /// Enforces 3D Linear spatial audio and clamped Reverb Zone bounds on both Server and Clients in multiplayer.
        /// Called by EnemyNetworkSync.OnNetworkSpawn.
        /// </summary>
        public void ConfigureMultiplayerAudio()
        {
            if (buildUpSource != null)
            {
                Configure3DAudioSource(buildUpSource, BuildUpMinDistance, BuildUpMaxDistance, loop: true);
            }

            if (screamSource != null)
            {
                Configure3DAudioSource(screamSource, VoiceMinDistance, VoiceMaxDistance, loop: false);
            }

            bool musicIsDedicated = musicSource != null && musicSource != buildUpSource && musicSource != screamSource;
            if (musicIsDedicated)
            {
                chaseMusic3DSource = musicSource;
                Configure3DAudioSource(chaseMusic3DSource, ChaseMusicMinDistance, ChaseMusicMaxDistance, loop: true);
            }
            else if (chaseMusic3DSource == null)
            {
                chaseMusic3DSource = GetOrCreateChild3DAudioSource(
                    "SensoryChaseMusic3D",
                    ChaseMusicMinDistance,
                    ChaseMusicMaxDistance,
                    loop: true);
            }
            else
            {
                Configure3DAudioSource(chaseMusic3DSource, ChaseMusicMinDistance, ChaseMusicMaxDistance, loop: true);
            }

            if (cachedReverbZone == null)
            {
                cachedReverbZone = GetComponentInChildren<AudioReverbZone>(true);
            }

            if (cachedReverbZone != null)
            {
                cachedReverbZone.minDistance = Mathf.Clamp(cachedReverbZone.minDistance, 1f, ReverbMinDistance);
                cachedReverbZone.maxDistance = Mathf.Clamp(cachedReverbZone.maxDistance, ReverbMinDistance + 1f, ReverbMaxDistance);
                cachedReverbZone.enabled = isSuperChasing;
            }
        }

        private void ConfigureLocalAudio()
        {
            if (IsMultiplayerActive)
            {
                ConfigureMultiplayerAudio();
                return;
            }

            if (buildUpSource != null)
            {
                buildUpSource.spatialBlend = 0f;
                buildUpSource.loop = true;
                buildUpSource.playOnAwake = false;
                buildUpSource.dopplerLevel = 0f;
            }

            if (screamSource != null)
            {
                screamSource.spatialBlend = 1f;
                screamSource.rolloffMode = AudioRolloffMode.Linear;
                screamSource.minDistance = VoiceMinDistance;
                screamSource.maxDistance = VoiceMaxDistance;
                screamSource.dopplerLevel = 0f;
                screamSource.playOnAwake = false;
            }

            if (musicSource != null)
            {
                musicSource.playOnAwake = false;
                musicSource.Stop();
            }
        }

        private void AcquireSharedChaseMusic()
        {
            if (musicClip == null) return;
            EnsureSharedChaseMusic();

            if (chaseMusicOwner != null && chaseMusicOwner != this && chaseMusicOwner.isActiveAndEnabled && chaseMusicOwner.isSuperChasing)
                return;

            chaseMusicOwner = this;
            if (!sharedChaseMusic.isPlaying || sharedChaseMusic.clip != musicClip)
            {
                sharedChaseMusic.clip = musicClip;
                sharedChaseMusic.loop = true;
                sharedChaseMusic.volume = 1f;
                sharedChaseMusic.Play();
            }
        }

        private void ReleaseSharedChaseMusic()
        {
            if (chaseMusicOwner != this) return;

            SensoryBorrowEnemy nextOwner = null;
            float nearestSqr = float.MaxValue;
            Vector3 listenerPosition = playerTransform != null ? playerTransform.position : transform.position;
            for (int i = 0; i < AllEnemies.Count; i++)
            {
                SensoryBorrowEnemy other = AllEnemies[i];
                if (other == null || other == this || !other.isActiveAndEnabled || !other.isSuperChasing || other.musicClip == null)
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
                if (sharedChaseMusic != null && sharedChaseMusic.clip != nextOwner.musicClip)
                {
                    sharedChaseMusic.clip = nextOwner.musicClip;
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

            GameObject audioObject = new GameObject("SensoryBorrow_ChaseMusic");
            sharedChaseMusic = audioObject.AddComponent<AudioSource>();
            sharedChaseMusic.spatialBlend = 0f;
            sharedChaseMusic.loop = true;
            sharedChaseMusic.playOnAwake = false;
            sharedChaseMusic.dopplerLevel = 0f;
            sharedChaseMusic.volume = 1f;
        }

        private void PerformAttack()
        {
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun ||
                (healthComponent != null && healthComponent.IsDead))
                return;

            lastAttackTime = Time.time;
            attackImpactTriggered = false;
            isCurrentlyAttacking = true;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
            }

            SetAttackAnimationSpeed(attackAnimSpeed);
            if (enemyAnimator != null)
            {
                enemyAnimator.SetTrigger("Attack");
            }

            if (IsMultiplayerActive && IsServerOrOffline && cachedNetSync != null && cachedNetSync.IsSpawned)
            {
                cachedNetSync.TriggerAttackAnimClientRpc(attackAnimSpeed);
            }

            if (attackCoroutine != null) StopCoroutine(attackCoroutine);
            attackCoroutine = StartCoroutine(AttackSequenceRoutine());
        }

        private IEnumerator AttackSequenceRoutine()
        {
            yield return new WaitForSeconds(attackImpactDelay);
            TriggerAttackImpact();

            float remainingLock = Mathf.Max(0.05f, attackLockDuration - attackImpactDelay);
            yield return new WaitForSeconds(remainingLock);

            isCurrentlyAttacking = false;
            attackImpactTriggered = false;
            attackCoroutine = null;
        }

        /// <summary>
        /// Evaluates the melee strike impact at the swing apex. Server-authoritative in multiplayer.
        /// Can also be invoked by an Animation Event; guarded against duplicate triggers per swing.
        /// </summary>
        public void TriggerAttackImpact()
        {
            if (!IsServerOrOffline) return;
            if (attackImpactTriggered) return;
            attackImpactTriggered = true;

            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun ||
                (healthComponent != null && healthComponent.IsDead) || IsPlayerDead())
                return;

            if (playerTransform == null) return;

            float distToPlayer = GetFlatDistanceToPlayer();
            if (distToPlayer > attackRange + 0.8f || !HasLineOfSightToPlayer())
                return;

            if (damageDealer != null)
            {
                if (damageDealer.weaponData == null)
                {
                    damageDealer.damageAmount = attackDamage * difficultyMultiplier;
                }
                damageDealer.DealDamageTo(playerTransform.gameObject);
            }
            else
            {
                HealthComponent hc = playerTransform.GetComponentInParent<HealthComponent>();
                hc?.TakeDamage(attackDamage * difficultyMultiplier, gameObject);
            }
        }

        private void CancelPendingAttack()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
            isCurrentlyAttacking = false;
            attackImpactTriggered = false;
        }

        private IEnumerator PlayChaseAudioRoutine()
        {
            yield return new WaitForSeconds(1.0f);

            if (screamSource != null && screamClip != null)
            {
                screamSource.clip = screamClip;
                screamSource.loop = true;
                screamSource.volume = 1f;
                screamSource.Play();
            }

            if (IsMultiplayerActive)
            {
                if (chaseMusic3DSource == null)
                    ConfigureMultiplayerAudio();

                if (chaseMusic3DSource != null && musicClip != null)
                {
                    chaseMusic3DSource.clip = musicClip;
                    chaseMusic3DSource.loop = true;
                    chaseMusic3DSource.volume = 1f;
                    chaseMusic3DSource.Play();
                }
            }
            else
            {
                AcquireSharedChaseMusic();
            }
        }

        /// <summary>
        /// Overrides the base death handler to halt audio emissions and reset sensory variables.
        /// Ensures that the scream and music sources are stopped when the enemy is neutralized.
        /// </summary>
        protected override void HandleDeath()
        {
            CancelPendingAttack();
            StopChaseAndResetAudio(forceClearPenalty: false);
            base.HandleDeath();

            Debug.Log("[SensoryBorrowEnemy] Died. All activations muted.");
        }

        /// <summary>
        /// Overrides the base stun handler to safely abort sensory buildups and reset pursuit mechanics.
        /// Reverts the enemy to a pacified state while processing the standard stun duration.
        /// </summary>
        public override void ApplyStun(float duration)
        {
            CancelPendingAttack();
            StopChaseAndResetAudio(forceClearPenalty: false);
            base.ApplyStun(duration);

            Debug.Log("[SensoryBorrowEnemy] Stunned! Anger reset, audio muted, and penalties cleared.");
        }
    }
}
