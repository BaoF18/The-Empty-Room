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

        protected NavMeshAgent agent;
        protected HealthComponent healthComponent;
        protected Transform playerTransform;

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
        private NavMeshPath reusableNavPath;
        private NavMeshQueryFilter navQueryFilter;
        private bool isPatrolMoving;
        private float patrolPauseTimer;
        private float patrolStuckTimer;
        private bool hasPendingAvoidOrigin;
        private Vector3 pendingAvoidOrigin;
        private bool updateTerritoryOnNextPatrolPick;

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
        /// Finds or creates a child GameObject at head height (Y = 1.5m) with a 3D-configured AudioSource.
        /// </summary>
        protected AudioSource GetOrCreateChild3DAudioSource(
            string childName,
            float minDistance = 2.5f,
            float maxDistance = 22f,
            bool loop = false,
            float spread = 30f)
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
            return source;
        }

        /// <summary>
        /// Plays a one-shot 3D audio clip at a fixed world position with strict Linear rolloff
        /// (replaces AudioSource.PlayClipAtPoint which uses 500m Logarithmic rolloff).
        /// </summary>
        public static void PlayClipAtPoint3D(
            AudioClip clip,
            Vector3 worldPosition,
            float volume = 1f,
            float minDistance = 3f,
            float maxDistance = 24f)
        {
            if (clip == null) return;

            GameObject tempObj = new GameObject("Temp3DAudio_" + clip.name);
            tempObj.transform.position = worldPosition;
            AudioSource src = tempObj.AddComponent<AudioSource>();
            Configure3DAudioSource(src, minDistance, maxDistance, loop: false);
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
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

            reusableNavPath = new NavMeshPath();
            navQueryFilter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };
        }

        protected virtual void OnEnable()
        {
            // Subscribe to the death event automatically
            if (healthComponent != null)
            {
                healthComponent.OnDie.AddListener(HandleDeath);
            }

            if (ParticipatesInPatrolSeparation && !ActiveEnemies.Contains(this))
            {
                ActiveEnemies.Add(this);
            }
        }

        protected virtual void OnDisable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnDie.RemoveListener(HandleDeath);
            }

            ActiveEnemies.Remove(this);
            ResetSmartPatrolState();
            cachedPlayerHealthOwner = null;
            cachedPlayerHealth = null;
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
            stateTime += Time.deltaTime;

            // [CRITICAL EXCEPTION]
            // Short-circuit the state machine if the enemy is dead or currently stunned.
            // This prevents subclasses from accidentally moving or attacking during these states.
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun) return;

            HandleStateMachine();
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
                return false;
            }

            if (cachedPlayerHealthOwner != playerTransform)
            {
                cachedPlayerHealthOwner = playerTransform;
                cachedPlayerHealth = playerTransform.GetComponentInParent<HealthComponent>();
            }

            return cachedPlayerHealth != null && (cachedPlayerHealth.IsDead || cachedPlayerHealth.IsRespawnProtected);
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
            // Do not stun an entity that is already dead
            if (currentState == EnemyState.Dead || healthComponent.IsDead) return;

            if (stunCoroutine != null) StopCoroutine(stunCoroutine);
            stunCoroutine = StartCoroutine(StunRoutine(duration));
        }

        private IEnumerator StunRoutine(float duration)
        {
            ChangeState(EnemyState.Stun);
            ResetSmartPatrolState();

            // Halt any current NavMesh pathing
            if (agent.isOnNavMesh) agent.isStopped = true;

            // TODO: Trigger Stun Animation/VFX here (e.g., Animator.SetTrigger("Stun"))
            Debug.Log($"[EnemyBase] {enemyName} is STUNNED for {duration} seconds!");

            yield return new WaitForSeconds(duration);

            // Only recover if the enemy wasn't killed during the stun duration
            if (currentState != EnemyState.Dead)
            {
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

            if (stunCoroutine != null) StopCoroutine(stunCoroutine);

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

            // EnemyDeathReporter đăng kill rồi Despawn/Destroy. Không có reporter thì tự xóa.
            if (GetComponent<TER.Combat.EnemyDeathReporter>() == null)
                Destroy(gameObject);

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
        /// Throttles NavMeshAgent.SetDestination calls during active pursuit to avoid per-frame repath spikes.
        /// </summary>
        protected void SetDestinationThrottled(Vector3 destination, ref float nextRepathTime, float interval = 0.2f)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
            if (Time.time < nextRepathTime) return;

            nextRepathTime = Time.time + Mathf.Max(0.05f, interval);
            agent.SetDestination(destination);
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

        #endregion
    }
}