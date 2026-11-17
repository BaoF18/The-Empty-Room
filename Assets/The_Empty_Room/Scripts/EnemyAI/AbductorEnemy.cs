using System.Collections.Generic;
using TER.EnemyAI.Base;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI
{
    /// <summary>
    /// Invisible abductor. Patrols unseen, spots a draggable target inside its view cone, runs in and grabs it,
    /// drags it away from the player for a set distance, lets go, then relocates and starts over.
    /// Targets are anything implementing <see cref="IDraggable"/>, so the player can be added later
    /// without changing this class.
    /// </summary>
    public class AbductorEnemy : EnemyBase
    {
        private enum Phase { Hunt, Approach, Investigate, Drag, Relocate }

        private const float RepathInterval = 0.2f;
        private const float PickRetryInterval = 0.5f;
        private const float NavSampleRadius = 2f;
        private const float ArriveTolerance = 0.1f;
        private const float LeashBlockedLimit = 0.5f;
        private const float StalledLimit = 1f;
        private const int RandomPointAttempts = 8;
        private static readonly float[] DragAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };

        [Header("Detection")]
        [Tooltip("Targets farther than this are never noticed.")]
        [Min(0f)] public float detectRadius = 12f;
        [Tooltip("Full width of the view cone in degrees, centred on the facing direction.")]
        [Range(1f, 360f)] public float viewAngle = 110f;
        [Tooltip("Targets this close are sensed even outside the view cone. Line of sight is still required.")]
        [Min(0f)] public float proximityRadius = 1.3f;
        [Tooltip("Seconds between detection scans while hunting.")]
        [Min(0.02f)] public float scanInterval = 0.2f;
        [Tooltip("How long the chase continues toward the last seen position after losing sight.")]
        [Min(0f)] public float loseSightTime = 2.5f;
        [Tooltip("How long it stands and turns around after losing the target, before patrolling again.")]
        [Min(0f)] public float lookAroundTime = 1.5f;
        [Tooltip("Layers that block sight (walls, obstacles). Do NOT include the enemy or target layers.")]
        public LayerMask obstacleMask;
        [Tooltip("Optional eye position. If empty, Eye Height above the feet is used.")]
        public Transform eyeTransform;
        [Min(0f)] public float eyeHeight = 1.6f;
        [Tooltip("Height above the target's feet that the sight line aims at (chest).")]
        [Min(0f)] public float targetAimHeight = 1f;

        [Header("Grab & Drag")]
        [Tooltip("Distance at which the target is grabbed. Must be larger than Stopping Distance.")]
        [Min(0f)] public float grabRange = 1.6f;
        [Tooltip("How far (metres walked) the victim is dragged before being released.")]
        [Min(0.5f)] public float dragDistance = 10f;
        [Min(0.1f)] public float dragSpeed = 2f;
        [Tooltip("How far behind the enemy the victim trails.")]
        [Min(0f)] public float leashDistance = 1f;
        [Tooltip("Damage taken during one drag that forces a release.")]
        [Min(0f)] public float damageToRelease = 30f;
        [Tooltip("Seconds before a released victim can be grabbed again by this enemy.")]
        [Min(0f)] public float regrabCooldown = 10f;

        [Header("Patrol & Relocate")]
        [Min(0.1f)] public float patrolSpeed = 1.5f;
        [Tooltip("Optional patrol route. If empty, random NavMesh points within Patrol Radius are used.")]
        public Transform[] waypoints;
        [Min(1f)] public float patrolRadius = 15f;
        [Tooltip("After releasing a victim, move at least this far away before hunting again.")]
        [Min(0f)] public float minRelocateDistance = 10f;

        [Header("Audio")]
        [Tooltip("3D AudioSource. If empty, one on this GameObject is used.")]
        public AudioSource audioSource;
        [Tooltip("Played once when a target is spotted. This is the only warning before the grab.")]
        public AudioClip detectClip;
        [Tooltip("Looped while dragging.")]
        public AudioClip dragLoopClip;
        public AudioClip[] footstepClips;
        [Tooltip("Metres walked between footstep sounds.")]
        [Min(0.1f)] public float stepDistance = 1.2f;
        [Range(0f, 1f)] public float footstepVolume = 0.5f;

        private Phase phase;
        private float phaseTime;

        private IDraggable target;
        private IDraggable victim;
        private readonly Dictionary<IDraggable, float> grabBlockedUntil = new Dictionary<IDraggable, float>();
        private readonly List<IDraggable> scanCandidates = new List<IDraggable>();

        private Vector3 lastKnownPosition;
        private bool chasingLastKnown;
        private float loseSightTimer;
        private float stalledTime;
        private float nextScanTime;
        private float nextRepathTime;
        private float nextPickTime;

        private Vector3 dragDestination;
        private Vector3 lastDragPosition;
        private float draggedDistance;
        private float healthAtGrab;
        private float leashBlockedTime;

        private int waypointIndex = -1;
        private float footstepTravel;

        private NavMeshPath navPath;
        private NavMeshQueryFilter navFilter;
        private Renderer[] renderers;
        private Canvas[] canvases;

        private Vector3 EyePosition => eyeTransform != null
            ? eyeTransform.position
            : transform.position + Vector3.up * eyeHeight;

        #region Lifecycle

        protected override void Awake()
        {
            base.Awake();

            navPath = new NavMeshPath();
            navFilter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            renderers = GetComponentsInChildren<Renderer>(true);
            canvases = GetComponentsInChildren<Canvas>(true);
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            if (obstacleMask.value == 0)
                Debug.LogWarning($"[AbductorEnemy] {name}: Obstacle Mask is empty, so it can see through walls.", this);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (healthComponent != null)
                healthComponent.OnTakeDamage.AddListener(HandleDamageTaken);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (healthComponent != null)
                healthComponent.OnTakeDamage.RemoveListener(HandleDamageTaken);

            // Never leave a victim locked if this enemy is disabled or despawned mid-drag.
            ReleaseVictim();
        }

        protected override void Start()
        {
            base.Start();
            SetVisible(false);
            EnterHunt();
        }

        private void OnValidate()
        {
            // The agent stops Stopping Distance short of its destination, so the grab has to reach past that.
            grabRange = Mathf.Max(grabRange, stoppingDistance + 0.2f);
        }

        public override void SetGddSpeed(float speed)
        {
            base.SetGddSpeed(speed);
            if (agent != null) agent.speed = SpeedFor(phase);
        }

        #endregion

        #region State machine

        protected override void HandleStateMachine()
        {
            if (!agent.isOnNavMesh) return;

            phaseTime += Time.deltaTime;

            switch (phase)
            {
                case Phase.Hunt: TickHunt(); break;
                case Phase.Approach: TickApproach(); break;
                case Phase.Investigate: TickInvestigate(); break;
                case Phase.Drag: TickDrag(); break;
                case Phase.Relocate: TickRelocate(); break;
            }

            UpdateFootsteps();
        }

        private void SetPhase(Phase newPhase)
        {
            phase = newPhase;
            phaseTime = 0f;
            agent.speed = SpeedFor(newPhase);

            // Keep the shared EnemyState roughly in step for anything that reads it (e.g. network sync).
            ChangeState(ToEnemyState(newPhase));
        }

        private float SpeedFor(Phase p)
        {
            switch (p)
            {
                case Phase.Approach: return moveSpeed;
                case Phase.Drag: return dragSpeed;
                default: return patrolSpeed;
            }
        }

        private static EnemyState ToEnemyState(Phase p)
        {
            switch (p)
            {
                case Phase.Approach: return EnemyState.Chasing;
                case Phase.Investigate: return EnemyState.Searching;
                case Phase.Drag: return EnemyState.Attacking;
                default: return EnemyState.Patrol;
            }
        }

        #endregion

        #region Hunt

        private void EnterHunt()
        {
            target = null;
            SetPhase(Phase.Hunt);
            ClearPath();
            nextPickTime = 0f;
        }

        private void TickHunt()
        {
            if (TryScan(out IDraggable found))
            {
                BeginApproach(found);
                return;
            }

            // Keep walking so the view cone sweeps the map instead of staring at one spot.
            if (!HasArrived() || Time.time < nextPickTime) return;

            nextPickTime = Time.time + PickRetryInterval;
            if (TryPickPatrolPoint(out Vector3 point))
                agent.SetDestination(point);
        }

        private bool TryPickPatrolPoint(out Vector3 point)
        {
            if (waypoints != null)
            {
                for (int i = 0; i < waypoints.Length; i++)
                {
                    waypointIndex = (waypointIndex + 1) % waypoints.Length;
                    Transform waypoint = waypoints[waypointIndex];
                    if (waypoint != null && TryReachable(waypoint.position, out point))
                        return true;
                }
            }

            return TryRandomReachablePoint(transform.position, patrolRadius * 0.3f, patrolRadius, out point);
        }

        #endregion

        #region Detection

        private bool TryScan(out IDraggable found)
        {
            found = null;
            if (Time.time < nextScanTime) return false;

            nextScanTime = Time.time + scanInterval;
            found = FindVisibleTarget();
            return found != null;
        }

        private IDraggable FindVisibleTarget()
        {
            scanCandidates.Clear();
            Vector3 forward = Flat(transform.forward);

            IReadOnlyList<IDraggable> all = DraggableRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                IDraggable candidate = all[i];
                if (!IsAlive(candidate) || !candidate.CanBeDragged || IsGrabBlocked(candidate)) continue;

                Vector3 toTarget = candidate.Transform.position - transform.position;
                float distance = toTarget.magnitude;
                if (distance > detectRadius) continue;

                // Touching distance is sensed without looking; everything else must be inside the view cone.
                if (distance > proximityRadius && Vector3.Angle(forward, Flat(toTarget)) > viewAngle * 0.5f) continue;
                if (!HasLineOfSight(candidate)) continue;

                scanCandidates.Add(candidate);
            }

            // Path queries are the expensive step, so run them nearest-first and stop at the first reachable target.
            while (scanCandidates.Count > 0)
            {
                int nearest = 0;
                float nearestSqr = float.MaxValue;
                for (int i = 0; i < scanCandidates.Count; i++)
                {
                    float sqr = (scanCandidates[i].Transform.position - transform.position).sqrMagnitude;
                    if (sqr >= nearestSqr) continue;
                    nearestSqr = sqr;
                    nearest = i;
                }

                IDraggable candidate = scanCandidates[nearest];
                scanCandidates.RemoveAt(nearest);
                if (TryReachable(candidate.Transform.position, out _))
                    return candidate;
            }

            return null;
        }

        private bool HasLineOfSight(IDraggable candidate)
        {
            Vector3 aim = candidate.Transform.position + Vector3.up * targetAimHeight;
            if (!Physics.Linecast(EyePosition, aim, out RaycastHit hit, obstacleMask, QueryTriggerInteraction.Ignore))
                return true;

            // The target's own collider is not an obstacle.
            return hit.transform.IsChildOf(candidate.Transform);
        }

        private bool IsGrabBlocked(IDraggable candidate)
        {
            if (!grabBlockedUntil.TryGetValue(candidate, out float until)) return false;
            if (Time.time < until) return true;

            grabBlockedUntil.Remove(candidate);
            return false;
        }

        #endregion

        #region Approach & Investigate

        private void BeginApproach(IDraggable found)
        {
            target = found;
            lastKnownPosition = found.Transform.position;
            chasingLastKnown = false;
            loseSightTimer = 0f;
            stalledTime = 0f;
            nextRepathTime = 0f;
            SetPhase(Phase.Approach);

            // Still invisible here, so this sound is the only warning.
            PlayOneShot(detectClip, 1f);
        }

        private void TickApproach()
        {
            // Someone else grabbed it, it entered a dialogue, or it was removed.
            if (!IsAlive(target) || !target.CanBeDragged)
            {
                EnterHunt();
                return;
            }

            if (!HasLineOfSight(target))
            {
                // Out of sight: head for where it was last seen, never for where it really is.
                if (!chasingLastKnown)
                {
                    chasingLastKnown = true;
                    agent.SetDestination(lastKnownPosition);
                }

                loseSightTimer += Time.deltaTime;
                if (loseSightTimer >= loseSightTime || HasArrived())
                    EnterInvestigate();
                return;
            }

            chasingLastKnown = false;
            loseSightTimer = 0f;
            lastKnownPosition = target.Transform.position;

            if (Vector3.Distance(transform.position, lastKnownPosition) <= grabRange)
            {
                if (!TryGrab()) EnterHunt();
                return;
            }

            // Seeing the target but standing still out of grab range: it cannot be reached from here.
            stalledTime = agent.velocity.sqrMagnitude > 0.01f ? 0f : stalledTime + Time.deltaTime;
            if (stalledTime >= StalledLimit)
            {
                grabBlockedUntil[target] = Time.time + regrabCooldown;
                EnterHunt();
                return;
            }

            if (Time.time >= nextRepathTime)
            {
                nextRepathTime = Time.time + RepathInterval;
                agent.SetDestination(lastKnownPosition);
            }
        }

        private void EnterInvestigate()
        {
            SetPhase(Phase.Investigate);
            ClearPath();
        }

        private void TickInvestigate()
        {
            if (TryScan(out IDraggable found))
            {
                BeginApproach(found);
                return;
            }

            // One full turn on the spot so the view cone sweeps the surroundings.
            transform.Rotate(0f, 360f / Mathf.Max(lookAroundTime, 0.1f) * Time.deltaTime, 0f);
            if (phaseTime >= lookAroundTime)
                EnterHunt();
        }

        #endregion

        #region Drag

        private bool TryGrab()
        {
            if (!target.BeginDrag(transform)) return false;

            victim = target;
            target = null;

            if (!TryPickDragDestination(out dragDestination))
            {
                // Nowhere to drag to: let go straight away rather than holding the victim in place.
                ReleaseVictim();
                EnterRelocate();
                return true;
            }

            healthAtGrab = healthComponent.CurrentHealth;
            draggedDistance = 0f;
            leashBlockedTime = 0f;
            lastDragPosition = transform.position;

            SetPhase(Phase.Drag);
            agent.SetDestination(dragDestination);
            SetVisible(true);
            SetDragLoop(true);
            return true;
        }

        /// <summary>
        /// Picks a reachable point roughly dragDistance away, as far from the player as possible.
        /// </summary>
        private bool TryPickDragDestination(out Vector3 destination)
        {
            destination = default;
            if (playerTransform == null) LocatePlayer();

            Vector3 away = playerTransform != null
                ? Flat(transform.position - playerTransform.position)
                : Flat(transform.forward);
            if (away.sqrMagnitude < 0.01f) away = Flat(transform.forward);
            away.Normalize();

            // Aim a little past dragDistance so the agent's stopping distance does not cut the drag short.
            float reach = dragDistance + agent.stoppingDistance + 1f;
            float bestScore = float.MinValue;
            bool found = false;

            for (int i = 0; i < DragAngles.Length; i++)
            {
                Vector3 candidate = transform.position + Quaternion.Euler(0f, DragAngles[i], 0f) * away * reach;
                if (!TryReachable(candidate, out Vector3 point)) continue;

                // With a player: farthest from the player wins. Without one: the straightest line wins.
                float score = playerTransform != null
                    ? FlatDistance(point, playerTransform.position)
                    : -Mathf.Abs(DragAngles[i]);
                if (score <= bestScore) continue;

                bestScore = score;
                destination = point;
                found = true;
            }

            return found || TryRandomReachablePoint(transform.position, reach * 0.75f, reach * 1.5f, out destination);
        }

        private void TickDrag()
        {
            // The victim was disabled, destroyed, or freed itself.
            if (!IsAlive(victim) || !victim.IsBeingDragged)
            {
                FinishDrag();
                return;
            }

            Vector3 position = transform.position;
            draggedDistance += FlatDistance(position, lastDragPosition);
            lastDragPosition = position;

            PullVictim(position);

            // Twice the expected time means the enemy is stuck; let go instead of holding the victim forever.
            float expectedTime = dragDistance / Mathf.Max(dragSpeed, 0.1f);
            bool stuck = phaseTime > expectedTime * 2f + 2f;

            if (draggedDistance >= dragDistance || HasArrived() || stuck || leashBlockedTime > LeashBlockedLimit)
                FinishDrag();
        }

        /// <summary>
        /// Moves the victim toward a point leashDistance behind the enemy, keeping it on the NavMesh.
        /// </summary>
        private void PullVictim(Vector3 position)
        {
            Vector3 heading = Flat(agent.desiredVelocity);
            if (heading.sqrMagnitude < 0.01f) heading = Flat(dragDestination - position);
            if (heading.sqrMagnitude < 0.01f) heading = Flat(transform.forward);

            Vector3 leashPoint = position - heading.normalized * leashDistance;

            // The victim catches up faster than the enemy walks, so it does not teleport at the moment of the grab.
            float catchUpSpeed = Mathf.Max(dragSpeed * 3f, 4f);
            Vector3 next = Vector3.MoveTowards(victim.Transform.position, leashPoint, catchUpSpeed * Time.deltaTime);

            if (NavMesh.SamplePosition(next, out NavMeshHit hit, 1f, navFilter))
            {
                victim.DragTo(hit.position);
                leashBlockedTime = 0f;
            }
            else
            {
                leashBlockedTime += Time.deltaTime;
            }
        }

        private void FinishDrag()
        {
            ReleaseVictim();
            EnterRelocate();
        }

        private void ReleaseVictim()
        {
            if (victim == null) return;

            if (IsAlive(victim))
            {
                grabBlockedUntil[victim] = Time.time + regrabCooldown;
                victim.EndDrag();
            }

            victim = null;
            SetDragLoop(false);
            SetVisible(false);
        }

        private void HandleDamageTaken()
        {
            if (phase != Phase.Drag || victim == null) return;
            if (healthAtGrab - healthComponent.CurrentHealth < damageToRelease) return;

            FinishDrag();
        }

        #endregion

        #region Relocate

        private void EnterRelocate()
        {
            SetPhase(Phase.Relocate);
            ClearPath();

            if (TryPickRelocatePoint(out Vector3 point))
                agent.SetDestination(point);
        }

        private void TickRelocate()
        {
            // No scanning here: it really leaves before hunting again.
            // With no reachable point there is no path, so this falls straight through to Hunt.
            if (HasArrived())
                EnterHunt();
        }

        private bool TryPickRelocatePoint(out Vector3 point)
        {
            if (waypoints != null && waypoints.Length > 0)
            {
                int start = Random.Range(0, waypoints.Length);
                for (int i = 0; i < waypoints.Length; i++)
                {
                    int index = (start + i) % waypoints.Length;
                    Transform waypoint = waypoints[index];
                    if (waypoint == null) continue;
                    if (FlatDistance(waypoint.position, transform.position) < minRelocateDistance) continue;
                    if (!TryReachable(waypoint.position, out point)) continue;

                    // Patrol carries on from here.
                    waypointIndex = index;
                    return true;
                }
            }

            float maxDistance = Mathf.Max(minRelocateDistance * 2f, patrolRadius);
            return TryRandomReachablePoint(transform.position, minRelocateDistance, maxDistance, out point);
        }

        #endregion

        #region Stun & Death

        public override void ApplyStun(float duration)
        {
            if (currentState == EnemyState.Dead || healthComponent.IsDead) return;

            // The base class freezes the state machine while stunned, so the victim must be freed here.
            if (phase == Phase.Drag)
                FinishDrag();
            else if (phase == Phase.Approach || phase == Phase.Investigate)
                EnterHunt();

            base.ApplyStun(duration);
        }

        protected override void HandleDeath()
        {
            ReleaseVictim();
            base.HandleDeath();
        }

        #endregion

        #region Navigation helpers

        private bool HasArrived()
        {
            return !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + ArriveTolerance;
        }

        private void ClearPath()
        {
            if (agent.isOnNavMesh) agent.ResetPath();
        }

        /// <summary>
        /// Snaps a world position onto the NavMesh and confirms a complete path to it exists.
        /// </summary>
        private bool TryReachable(Vector3 position, out Vector3 navPoint)
        {
            navPoint = default;
            if (!agent.isOnNavMesh) return false;
            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, NavSampleRadius, navFilter)) return false;
            if (!agent.CalculatePath(hit.position, navPath) || navPath.status != NavMeshPathStatus.PathComplete) return false;

            navPoint = hit.position;
            return true;
        }

        private bool TryRandomReachablePoint(Vector3 center, float minDistance, float maxDistance, out Vector3 point)
        {
            for (int i = 0; i < RandomPointAttempts; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                float distance = Random.Range(minDistance, maxDistance);
                Vector3 candidate = center + new Vector3(direction.x, 0f, direction.y) * distance;
                if (TryReachable(candidate, out point))
                    return true;
            }

            point = default;
            return false;
        }

        private static bool IsAlive(IDraggable draggable)
        {
            // Interface references skip Unity's destroyed-object check, so do it explicitly.
            return draggable is UnityEngine.Object unityObject ? unityObject != null : draggable != null;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            return Flat(a - b).magnitude;
        }

        #endregion

        #region Visibility & Audio

        /// <summary>
        /// Single switch for stealth. Colliders and the agent stay active, so it can still be hit while unseen.
        /// </summary>
        private void SetVisible(bool visible)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].enabled = visible;
            }

            // A world-space health bar would give the position away.
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null) canvases[i].enabled = visible;
            }
        }

        private void PlayOneShot(AudioClip clip, float volume)
        {
            if (audioSource != null && clip != null)
                audioSource.PlayOneShot(clip, volume);
        }

        private void SetDragLoop(bool playing)
        {
            if (audioSource == null || dragLoopClip == null) return;

            if (playing)
            {
                audioSource.clip = dragLoopClip;
                audioSource.loop = true;
                audioSource.Play();
            }
            else if (audioSource.clip == dragLoopClip)
            {
                audioSource.Stop();
                audioSource.clip = null;
            }
        }

        private void UpdateFootsteps()
        {
            if (footstepClips == null || footstepClips.Length == 0) return;

            footstepTravel += agent.velocity.magnitude * Time.deltaTime;
            if (footstepTravel < stepDistance) return;

            footstepTravel = 0f;
            PlayOneShot(footstepClips[Random.Range(0, footstepClips.Length)], footstepVolume);
        }

        #endregion

        private void OnDrawGizmosSelected()
        {
            Vector3 origin = transform.position;

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(origin, detectRadius);
            Gizmos.color = new Color(1f, 0.5f, 0f);
            Gizmos.DrawWireSphere(origin, proximityRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(origin, grabRange);

            Vector3 forward = Flat(transform.forward).normalized;
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(EyePosition, Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * forward * detectRadius);
            Gizmos.DrawRay(EyePosition, Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * forward * detectRadius);
        }
    }
}
