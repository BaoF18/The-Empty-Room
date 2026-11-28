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
        private float wanderTimer = 0f;
        private bool isWandering = false;

        [Header("Combat Settings (GDD 5.2)")]
        public float attackDamage = 20f;
        public float attackRange = 2.0f;
        public float attackCooldown = 1.5f;
        [HideInInspector] public float difficultyMultiplier = 1f;
        private float lastAttackTime = -99f;

        [Header("Audio Settings")]
        public AudioClip lookClip;
        public AudioClip crackClip;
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

        [Header("AoE Damage Settings")]
        [Tooltip("Seconds between contact-aura ticks while this enemy is not super chasing. Each target keeps its own timer.")]
        public float aoeDamageTickRate = 1.0f;
        private readonly Dictionary<int, float> auraNextTickByTarget = new Dictionary<int, float>(8);
        private DamageDealer damageDealer;

        protected override bool ParticipatesInPatrolSeparation => true;

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            damageDealer = GetComponent<DamageDealer>();
            cachedReverbZone = GetComponentInChildren<AudioReverbZone>(true);

            // Ensure doors and wardrobes always block direct-stare line of sight.
            if (obstacleMask.value == 0)
            {
                obstacleMask = LayerMask.GetMask("Wall", "Door", "Wardrobes", "Default");
            }
            else
            {
                obstacleMask |= LayerMask.GetMask("Door", "Wardrobes");
            }

            ConfigureLocalAudio();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            AllEnemies.Add(this);
            ConfigureLocalAudio();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            AllEnemies.Remove(this);
            auraNextTickByTarget.Clear();
            StopChaseAndResetAudio(forceClearPenalty: false);
        }

        protected override void HandleStateMachine()
        {
            if (IsPlayerDead())
            {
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
                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                    {
                        agent.isStopped = false;
                        SetDestinationThrottled(playerTransform.position, ref nextRepathTime, 0.2f);
                    }

                    if (Time.time >= lastAttackTime + attackCooldown &&
                        Vector3.Distance(transform.position, playerTransform.position) <= attackRange)
                    {
                        PerformAttack();
                    }
                }
                return;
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

                if (currentAnger >= maxToleranceTime) TriggerSuperChase();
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
            if (starrer != null && !isSuperChasing)
            {
                playerTransform = starrer;
            }
        }

        private void TriggerSuperChase()
        {
            isSuperChasing = true;
            nextRepathTime = 0f;
            ResetSmartPatrolState();
            if (agent != null && agent.enabled) agent.speed = moveSpeed * 2f;

            if (buildUpSource != null) buildUpSource.Stop();
            if (cachedReverbZone != null) cachedReverbZone.enabled = true;

            if (screamSource != null && crackClip != null)
            {
                screamSource.PlayOneShot(crackClip);
            }

            if (chaseAudioCoroutine != null) StopCoroutine(chaseAudioCoroutine);
            chaseAudioCoroutine = StartCoroutine(PlayChaseAudioRoutine());
            OnSuperChaseTriggered?.Invoke(true);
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
                agent.speed = moveSpeed;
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
            if (currentState == EnemyState.Dead || (healthComponent != null && healthComponent.IsDead))
                return;

            lastAttackTime = Time.time;

            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsListening &&
                !NetworkManager.Singleton.IsServer)
                return;

            if (playerTransform == null)
                return;

            HealthComponent hc = playerTransform.GetComponentInParent<HealthComponent>();
            hc?.TakeDamage(attackDamage * difficultyMultiplier, gameObject);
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
        /// Contact aura used while wandering. Super chase deals damage only through PerformAttack.
        /// Each valid target has its own tick. Enemies, downed players, and dead players are ignored.
        /// </summary>
        private void OnTriggerStay(Collider other)
        {
            if (isSuperChasing) return;
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun) return;
            if (healthComponent != null && healthComponent.IsDead) return;
            if (damageDealer == null) return;

            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsListening &&
                !NetworkManager.Singleton.IsServer)
                return;

            if (!TryGetAuraTarget(other, out HealthComponent health)) return;

            int targetId = health.GetInstanceID();
            if (auraNextTickByTarget.TryGetValue(targetId, out float nextTick) && Time.time < nextTick)
                return;

            auraNextTickByTarget[targetId] = Time.time + aoeDamageTickRate;
            damageDealer.DealDamageTo(health.gameObject);
        }

        /// <summary>
        /// Resolves the health object behind a trigger contact.
        /// Rejects enemies and players who are downed, dead, or respawn-protected.
        /// </summary>
        private static bool TryGetAuraTarget(Collider other, out HealthComponent health)
        {
            health = null;
            if (other == null) return false;
            if (other.GetComponentInParent<EnemyBase>() != null) return false;

            health = other.GetComponentInParent<HealthComponent>();
            if (health == null || health.IsDead || health.IsRespawnProtected)
                return false;

            PlayerSurvivalState survival = health.GetComponent<PlayerSurvivalState>();
            if (survival == null)
                survival = health.GetComponentInParent<PlayerSurvivalState>();
            if (survival != null && (survival.IsDowned || survival.IsCompletelyDead))
                return false;

            return true;
        }

        /// <summary>
        /// Overrides the base death handler to halt audio emissions and reset sensory variables.
        /// Ensures that the scream and music sources are stopped when the enemy is neutralized.
        /// </summary>
        protected override void HandleDeath()
        {
            base.HandleDeath();
            StopChaseAndResetAudio(forceClearPenalty: false);

            Debug.Log("[SensoryBorrowEnemy] Died. All activations muted.");
        }

        /// <summary>
        /// Overrides the base stun handler to safely abort sensory buildups and reset pursuit mechanics.
        /// Reverts the enemy to a pacified state while processing the standard stun duration.
        /// </summary>
        public override void ApplyStun(float duration)
        {
            StopChaseAndResetAudio(forceClearPenalty: false);
            base.ApplyStun(duration);

            Debug.Log("[SensoryBorrowEnemy] Stunned! Anger reset, audio muted, and penalties cleared.");
        }
    }
}
