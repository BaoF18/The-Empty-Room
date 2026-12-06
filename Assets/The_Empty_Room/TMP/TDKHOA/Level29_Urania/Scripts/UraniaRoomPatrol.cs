using TER.Player.Core;
using TER.TDKHOA.NPC;
using UnityEngine;
using UnityEngine.AI;

namespace TER.TDKHOA.Level29_Urania
{
    public enum PatrolOrder
    {
        Sequential,
        Random
    }

    [System.Serializable]
    public class PatrolTargetItem
    {
        [Tooltip("Object or waypoint Urania will visit.")]
        public Transform target;

        [Tooltip("Duration in seconds to wait at this target.")]
        [Min(0.5f)]
        public float waitTime = 3f;

        [Tooltip("Optional Animator state names to pick from randomly while waiting.")]
        public string[] animationStates;
    }

    /// <summary>
    /// Coordinates Urania's room patrol between configured targets, delegating NavMesh movement to NPCMovement
    /// and pausing automatically while the player is interacting with her.
    /// </summary>
    public class UraniaRoomPatrol : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int BaseLayerIdleHash = Animator.StringToHash("Base Layer.Idle");
        private static readonly int IdleHash = Animator.StringToHash("Idle");

        [Header("Targets")]
        public PatrolTargetItem[] targets;

        [Header("Settings")]
        public PatrolOrder patrolOrder = PatrolOrder.Sequential;
        [Range(0.5f, 5f)]
        public float interactDistance = 1.5f;
        public bool faceTarget = true;

        [Header("Patrol Flow")]
        public bool autoStartOnPlay = false;

        [Header("Core NPC Components")]
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;

        // Backward-compatible property aliases.
        public PatrolTargetItem[] patrolTargets { get => targets; set => targets = value; }
        public PatrolOrder patrolMode { get => patrolOrder; set => patrolOrder = value; }

        public bool IsPatrolling => isPatrolling;
        public bool IsPatrolLocked => isPatrolLocked;

        private NavMeshAgent agent;
        private Transform playerTransform;
        private Transform currentTarget;
        private int currentIndex = -1;
        private float waitTimer;
        private float currentWaitDuration = 3f;
        private float moveStartTime;
        private bool isWaiting;
        private bool isPatrolling;
        private bool isPatrolLocked;
        private bool wasInteracting;

        private int currentStateFullHash;
        private int currentStateShortHash;
        private bool hasCustomAnimation;
        private bool hasReturnedToIdle;

        private void Awake()
        {
            if (movement == null) movement = GetComponent<NPCMovement>() ?? GetComponentInParent<NPCMovement>();
            if (stateAnimation == null) stateAnimation = GetComponent<NPCStateAnimation>() ?? GetComponentInChildren<NPCStateAnimation>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
            agent = GetComponent<NavMeshAgent>() ?? GetComponentInParent<NavMeshAgent>();
        }

        private void Start()
        {
            if (autoStartOnPlay)
                StartPatrol();
            else
                PlayIdle();
        }

        private void Update()
        {
            if (HandlePlayerInteractionPause())
                return;

            if (!isPatrolling || !HasAnyValidTarget())
                return;

            if (!isWaiting)
            {
                if (Time.time - moveStartTime < 0.35f)
                    return;

                if (HasArrived())
                    OnArrivedAtTarget();

                return;
            }

            UpdateWaitingState();
        }

        private bool HandlePlayerInteractionPause()
        {
            if (IsInteractingWithPlayer())
            {
                if (!wasInteracting)
                {
                    wasInteracting = true;
                    StopAgentImmediately();
                    if (movement != null)
                        movement.StopMoving();
                    PlayIdle();
                }

                return true;
            }

            if (wasInteracting)
            {
                wasInteracting = false;
                if (isPatrolling)
                {
                    ResumePatrol();
                    return true;
                }
            }

            return false;
        }

        private void UpdateWaitingState()
        {
            if (faceTarget && currentTarget != null)
            {
                Vector3 lookDir = currentTarget.position - transform.position;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.Slerp(
                        transform.rotation,
                        Quaternion.LookRotation(lookDir),
                        Time.deltaTime * 5f);
                }
            }

            // Return smoothly to Idle once a non-looping custom animation completes.
            if (hasCustomAnimation && !hasReturnedToIdle && animator != null && !animator.IsInTransition(0))
            {
                AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                bool isPlayingCurrent = stateInfo.fullPathHash == currentStateFullHash ||
                                        stateInfo.shortNameHash == currentStateShortHash;

                if (isPlayingCurrent && !stateInfo.loop && stateInfo.normalizedTime >= 1f)
                {
                    hasReturnedToIdle = true;
                    PlayIdle();
                }
            }

            waitTimer += Time.deltaTime;
            if (waitTimer >= currentWaitDuration)
            {
                waitTimer = 0f;
                isWaiting = false;
                hasCustomAnimation = false;
                hasReturnedToIdle = false;
                GoToNextTarget();
            }
        }

        private void OnArrivedAtTarget()
        {
            isWaiting = true;
            waitTimer = 0f;
            hasReturnedToIdle = false;
            hasCustomAnimation = false;

            // Clear NPCMovement's stopping state so it does not crossfade back to Idle over the patrol animation.
            if (movement != null)
                movement.StopMoving();
            StopAgentImmediately();

            PatrolTargetItem item = GetTargetItem(currentIndex);
            currentWaitDuration = item != null && item.waitTime > 0f ? item.waitTime : 3f;

            string chosenAnim = PickRandomAnimationState(item?.animationStates);
            if (chosenAnim != null)
                PlayCustomAnimation(chosenAnim);
            else
                PlayIdle();
        }

        private static string PickRandomAnimationState(string[] states)
        {
            if (states == null || states.Length == 0)
                return null;

            int validCount = 0;
            for (int i = 0; i < states.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(states[i]))
                    validCount++;
            }

            if (validCount == 0)
                return null;

            int pick = Random.Range(0, validCount);
            for (int i = 0; i < states.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(states[i]))
                    continue;

                if (pick == 0)
                    return states[i].Trim();

                pick--;
            }

            return null;
        }

        private void PlayCustomAnimation(string stateName)
        {
            if (string.IsNullOrWhiteSpace(stateName) || animator == null)
                return;

            string clean = stateName.Trim();
            int fullHash = Animator.StringToHash("Base Layer." + clean);
            int shortHash = Animator.StringToHash(clean);
            int targetHash = animator.HasState(0, fullHash) ? fullHash
                : animator.HasState(0, shortHash) ? shortHash
                : 0;

            if (targetHash != 0)
            {
                animator.SetFloat(SpeedHash, 0f);
                animator.CrossFadeInFixedTime(targetHash, 0.2f, 0, 0f);
                currentStateFullHash = fullHash;
                currentStateShortHash = shortHash;
                hasCustomAnimation = true;
                hasReturnedToIdle = false;
            }
            else
            {
                Debug.LogWarning($"[UraniaRoomPatrol] Animation state '{clean}' not found in Animator. Falling back to Idle.");
                PlayIdle();
            }
        }

        private void PlayIdle()
        {
            currentStateFullHash = 0;
            currentStateShortHash = 0;
            hasCustomAnimation = false;
            hasReturnedToIdle = true;

            if (stateAnimation != null)
            {
                stateAnimation.ReturnToIdle();
            }
            else if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
                int idleHash = animator.HasState(0, BaseLayerIdleHash) ? BaseLayerIdleHash : IdleHash;
                animator.CrossFadeInFixedTime(idleHash, 0.2f, 0);
            }
        }

        private bool HasArrived()
        {
            if (!isPatrolling || currentTarget == null || IsInteractingWithPlayer())
                return false;

            if (agent == null || !agent.isOnNavMesh)
                return true;

            if (interactDistance > 0.05f)
            {
                Vector3 diff = transform.position - currentTarget.position;
                diff.y = 0f;
                float arrivalRadius = interactDistance + 0.25f;
                if (diff.sqrMagnitude <= arrivalRadius * arrivalRadius)
                    return true;
            }

            if (agent.isStopped && !agent.hasPath)
                return false;

            return !agent.pathPending &&
                   (agent.isStopped || !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.25f);
        }

        public void GoToNextTarget()
        {
            int nextIndex = PickNextTargetIndex();
            if (nextIndex < 0)
                return;

            currentIndex = nextIndex;
            currentTarget = targets[currentIndex].target;
            isWaiting = false;
            hasCustomAnimation = false;
            hasReturnedToIdle = false;
            moveStartTime = Time.time;

            Vector3 destination = GetApproachPosition(currentTarget, interactDistance);
            if (movement != null)
            {
                movement.MoveTo(destination);
            }
            else if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.SetDestination(destination);
            }
        }

        private int PickNextTargetIndex()
        {
            if (targets == null || targets.Length == 0)
                return -1;

            int total = targets.Length;
            if (patrolOrder == PatrolOrder.Random)
            {
                int otherValidCount = 0;
                int anyValidIndex = -1;

                for (int i = 0; i < total; i++)
                {
                    if (targets[i] == null || targets[i].target == null)
                        continue;

                    anyValidIndex = i;
                    if (i != currentIndex)
                        otherValidCount++;
                }

                if (otherValidCount == 0)
                    return anyValidIndex;

                int pick = Random.Range(0, otherValidCount);
                for (int i = 0; i < total; i++)
                {
                    if (i == currentIndex || targets[i] == null || targets[i].target == null)
                        continue;

                    if (pick == 0)
                        return i;

                    pick--;
                }
            }

            for (int step = 1; step <= total; step++)
            {
                int idx = (currentIndex + step) % total;
                if (targets[idx] != null && targets[idx].target != null)
                    return idx;
            }

            return -1;
        }

        private bool HasAnyValidTarget()
        {
            if (targets == null)
                return false;

            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null && targets[i].target != null)
                    return true;
            }

            return false;
        }

        private PatrolTargetItem GetTargetItem(int index)
        {
            return targets != null && index >= 0 && index < targets.Length ? targets[index] : null;
        }

        private Vector3 GetApproachPosition(Transform target, float distance)
        {
            if (target == null)
                return transform.position;

            Vector3 targetPos = target.position;
            if (distance <= 0.05f)
                return targetPos;

            Vector3 dir = transform.position - targetPos;
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.001f)
            {
                dir = -target.forward;
                dir.y = 0f;
            }

            dir.Normalize();
            Vector3 desiredPos = targetPos + dir * distance;

            if (NavMesh.SamplePosition(desiredPos, out NavMeshHit hit, distance + 1f, NavMesh.AllAreas))
                return hit.position;

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit targetHit, distance + 2f, NavMesh.AllAreas))
                return targetHit.position;

            return desiredPos;
        }

        public void StartPatrol()
        {
            // Prevent onConversationEnded from restarting patrol while locked at the door or already patrolling.
            if (isPatrolLocked || isPatrolling || !HasAnyValidTarget())
                return;

            isPatrolling = true;
            enabled = true;
            isWaiting = false;
            GoToNextTarget();
        }

        public void LockPatrol() => isPatrolLocked = true;
        public void UnlockPatrol() => isPatrolLocked = false;
        public void StopPatrol() => StopPatrol(false);

        public void StopPatrol(bool lockPatrol)
        {
            if (lockPatrol)
                isPatrolLocked = true;

            isPatrolling = false;
            enabled = false;
            isWaiting = false;

            if (movement != null)
                movement.StopMoving();
            else
                StopAgentImmediately();

            PlayIdle();
        }

        public void ResumePatrol()
        {
            if (isPatrolLocked || !HasAnyValidTarget())
                return;

            isPatrolling = true;
            enabled = true;
            isWaiting = false;
            hasCustomAnimation = false;
            hasReturnedToIdle = false;
            GoToNextTarget();
        }

        private void StopAgentImmediately()
        {
            if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
                agent.velocity = Vector3.zero;
            }
        }

        private bool IsInteractingWithPlayer()
        {
            if (movement != null && !movement.enabled)
                return true;

            return PlayerInteractionLock.IsBusy && IsPlayerNearby(4f);
        }

        private bool IsPlayerNearby(float distance)
        {
            if (playerTransform == null)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player != null)
                    playerTransform = player.transform;
            }

            return playerTransform != null &&
                   (transform.position - playerTransform.position).sqrMagnitude <= distance * distance;
        }

        private void OnDrawGizmosSelected()
        {
            if (targets == null || targets.Length == 0)
                return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < targets.Length; i++)
            {
                Transform t = targets[i]?.target;
                if (t == null)
                    continue;

                Gizmos.DrawWireSphere(t.position, 0.3f);
                if (interactDistance > 0.05f)
                {
                    Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);
                    Gizmos.DrawWireSphere(t.position, interactDistance);
                    Gizmos.color = Color.cyan;
                }
            }

            if (currentTarget != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(transform.position, currentTarget.position);
            }
        }
    }
}
