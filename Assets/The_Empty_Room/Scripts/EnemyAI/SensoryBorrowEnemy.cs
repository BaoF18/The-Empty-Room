using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using TER.EnemyAI.Base;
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

        public AudioSource buildUpSource;
        public AudioSource screamSource;
        public AudioSource musicSource;

        public bool isObservedByDevice = false;
        public float DangerPercentage => currentAnger / maxToleranceTime;

        private float currentAnger = 0f;
        private bool isSuperChasing = false;
        private Camera mainCam;
        private float stareGraceTimer = 0f;

        [Header("AoE Damage Settings")]
        [Tooltip("Time interval (in seconds) between each damage tick.")]
        public float aoeDamageTickRate = 1.0f;
        private float nextAoEDamageTime = 0f;
        private DamageDealer damageDealer;

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            damageDealer = GetComponent<DamageDealer>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            AllEnemies.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            AllEnemies.Remove(this);
        }

        protected override void HandleStateMachine()
        {
            if (isSuperChasing)
            {
                if (playerTransform != null)
                {
                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                    {
                        agent.SetDestination(playerTransform.position);
                        agent.isStopped = false;
                    }

                    if (Time.time >= lastAttackTime + attackCooldown &&
                        Vector3.Distance(transform.position, playerTransform.position) <= attackRange)
                    {
                        PerformAttack();
                    }
                }
                return;
            }

            bool isStaredDirectly = CheckDirectStare();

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
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0)
            {
                isWandering = !isWandering;
                wanderTimer = isWandering ? wanderTime : idleWaitTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + UnityEngine.Random.insideUnitSphere * wanderRadius;
                    if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }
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

        private void TriggerSuperChase()
        {
            isSuperChasing = true;
            agent.speed *= 2f;

            if (buildUpSource != null) buildUpSource.Stop();

            if (screamSource != null && crackClip != null)
            {
                screamSource.PlayOneShot(crackClip);
            }

            StartCoroutine(PlayChaseAudioRoutine());
            OnSuperChaseTriggered?.Invoke(true);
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

            if (musicSource != null && musicClip != null)
            {
                musicSource.clip = musicClip;
                musicSource.loop = true;
                musicSource.volume = 1f;
                musicSource.Play();
            }
        }

        /// <summary>
        /// Handles continuous Area of Effect (AoE) damage using the standard OOP DamageDealer pipeline.
        /// Requires a SphereCollider with 'Is Trigger' enabled on the enemy.
        /// </summary>
        private void OnTriggerStay(Collider other)
        {
            if (currentState == EnemyState.Dead || currentState == EnemyState.Stun ||
                (healthComponent != null && healthComponent.IsDead)) return;

            // Enforce damage tick rate (cooldown)
            if (Time.time >= nextAoEDamageTime)
            {
                if (other.transform.root == playerTransform)
                {
                    if (damageDealer != null)
                    {
                        // Delegate the actual damage calculation and execution to the OOP DamageDealer
                        damageDealer.DealDamageTo(other.gameObject);
                        Debug.Log("[SensoryBorrowEnemy] AoE Aura ticked via DamageDealer!");
                    }

                    nextAoEDamageTime = Time.time + aoeDamageTickRate;
                }
            }
        }

        /// <summary>
        /// Overrides the base death handler to halt audio emissions and reset sensory variables.
        /// Ensures that the scream and music sources are stopped when the enemy is neutralized.
        /// </summary>
        protected override void HandleDeath()
        {
            base.HandleDeath();

            StopAllCoroutines();

            if (buildUpSource != null) buildUpSource.Stop();
            if (screamSource != null) screamSource.Stop();
            if (musicSource != null) musicSource.Stop();

            // Release the camera sensory lock
            isObservedByDevice = false;
            currentAnger = 0f;

            if (isSuperChasing)
            {
                isSuperChasing = false;
                OnSuperChaseTriggered?.Invoke(false);
            }

            Debug.Log("[SensoryBorrowEnemy] Died. All activations muted.");
        }

        /// <summary>
        /// Overrides the base stun handler to safely abort sensory buildups and reset pursuit mechanics.
        /// Reverts the enemy to a pacified state while processing the standard stun duration.
        /// </summary>
        public override void ApplyStun(float duration)
        {
            StopAllCoroutines();

            if (buildUpSource != null) buildUpSource.Stop();
            if (screamSource != null) screamSource.Stop();
            if (musicSource != null) musicSource.Stop();

            base.ApplyStun(duration);

            currentAnger = 0f;

            if (isSuperChasing)
            {
                isSuperChasing = false;
                OnSuperChaseTriggered?.Invoke(false);
            }

            Debug.Log("[SensoryBorrowEnemy] Stunned! Anger reset, audio muted, and penalties cleared.");
        }
    }
}
