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

        [Header("Debug")]
        public bool forceHuntingMode = false;
        [Header("Hunting & LoS Settings")]
        public float stopAutoTrackDistance = 15f; // Khoảng cách bắt đầu dùng mắt tìm
        private bool isTrackingLKP = false; // LKP = Last Known Position (Vị trí lần cuối)
        private Vector3 lastKnownPosition;


        [Header("Shadow Diver Settings")]
        public float vanishRadius = 2.5f;
        public float reachRadius = 6f;
        public LayerMask lightLayer;
        public LayerMask obstacleLayer;

        [Header("Sanity & Glitch")]
        public float glitchTriggerRadius = 15f;

        [Header("Stalking Jumpscare (Punishment)")]
        [Tooltip("Keep this AudioSource in 2D (Spatial Blend = 0) for Jumpscare effects")]
        public AudioSource audioSource;
        public AudioClip[] jumpscareClips;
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
        [Tooltip("Dedicated audio source for looping chase music. Prevents overriding SFX.")]
        public AudioSource chaseAudioSource;
        public AudioClip chaseMusicClip;
        public AudioClip spotScreamClip;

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
        // -------------------------

        [Header("Integration Hooks")]

        public ParticleSystem reachParticles;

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
        private DamageDealer damageDealer;
        protected override void Awake()
        {
            base.Awake();

            // Cache the DamageDealer from the child component (Because the collider of the parent is being used to toggle lights as its extreme large)
            damageDealer = GetComponentInChildren<DamageDealer>();
        }
        private void OnEnable()
        {
            base.OnEnable();
            activeDivers.Add(this);
            propBlock = new MaterialPropertyBlock();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            if (ambientSource == null)
            {
                ambientSource = gameObject.AddComponent<AudioSource>();
                ambientSource.spatialBlend = 1f;
                ambientSource.rolloffMode = AudioRolloffMode.Linear;
                ambientSource.minDistance = 3f;
                ambientSource.maxDistance = 25f;
            }

            if (globalAmbientNextTime == 0f)
            {
                globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);
            }

            // Cache the original agent speed to restore after fleeing
            if (agent != null) defaultSpeed = agent.speed;

            DecideBehavior();
        }

        public override void SetGddSpeed(float speed)
        {
            base.SetGddSpeed(speed);
            defaultSpeed = moveSpeed;
        }

        private void OnDisable()
        {
            base.OnDisable();
            activeDivers.Remove(this);
        }

        private void DecideBehavior()
        {
            EndChaseState();
            isHuntingMode = forceHuntingMode || (Random.value > 0.7f);
            isReaching = false;
            isJumpscaring = false;
            isFleeing = false;
            isTrackingLKP = false; // Reset lại trạng thái tìm kiếm
            ChangeState(isHuntingMode ? EnemyState.Chasing : EnemyState.Idle);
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
                    // Fleeing finished, restore normal speed and resume AI behavior
                    isFleeing = false;
                    agent.speed = defaultSpeed;
                    DecideBehavior();
                }
                else if (agent.remainingDistance < 2f)
                {
                    // If it reaches the flee destination too quickly, assign a new point further away
                    AssignFleeDestination();
                }
                return; // Suspend hunting/stalking logic while fleeing
            }
            // -------------------------------

            PlayAmbientSounds();

            if (playerTransform == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) playerTransform = player.transform;
            }

            if (playerTransform != null && (cachedStalkJumpscareUI == null || cachedKillJumpscareUI == null || cameraGlitch == null))
            {
                Transform[] allChildren = playerTransform.GetComponentsInChildren<Transform>(true);
                foreach (Transform child in allChildren)
                {
                    if (child.name == "Jumpscare_Screen") cachedStalkJumpscareUI = child.gameObject;
                    if (child.name == "KillJumpscare_Screen") cachedKillJumpscareUI = child.gameObject;
                }

                if (cameraGlitch == null) cameraGlitch = playerTransform.GetComponentInChildren<CameraGlitchEffect>(true);
            }

            if (playerTransform == null) return;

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
            if (ambientClips == null || ambientClips.Length == 0 || ambientSource == null) return;

            if (Time.time >= globalAmbientNextTime)
            {
                AudioClip clip = ambientClips[Random.Range(0, ambientClips.Length)];
                ambientSource.PlayOneShot(clip, 1f);
                globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);
            }
        }

        private void ProcessStalking(float distance)
        {
            if (distance <= vanishRadius && HasLineOfSight())
            {
                StartCoroutine(StalkingJumpscareRoutine());
                return;
            }

            stalkTimer -= Time.deltaTime;
            if (stalkTimer <= 0)
            {
                isWandering = !isWandering;
                stalkTimer = isWandering ? wanderTime : stareTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + Random.insideUnitSphere * wanderRadius;
                    if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }

            if (!isWandering)
            {
                Vector3 lookPos = playerTransform.position;
                lookPos.y = transform.position.y;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookPos - transform.position), Time.deltaTime * 5f);
            }
        }

        private IEnumerator StalkingJumpscareRoutine()
        {
            isJumpscaring = true;
            agent.isStopped = true;

            if (audioSource != null)
            {
                if (jumpscareClips.Length > 0)
                {
                    AudioClip scareClip = jumpscareClips[Random.Range(0, jumpscareClips.Length)];
                    for (int i = 0; i < jumpscareVolumeBoost; i++) audioSource.PlayOneShot(scareClip, 1f);
                }
                if (caveSoundClips.Length > 0)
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

            agent.isStopped = false;

            bool canSeePlayer = HasLineOfSight();
            bool inSensoryRange = distance <= stopAutoTrackDistance; // Giới hạn cảm nhận 15m

            // 1. NẾU NHÌN THẤY VÀ TRONG PHẠM VI 15M (Đang săn mồi trực tiếp)
            if (inSensoryRange && canSeePlayer)
            {
                agent.SetDestination(playerTransform.position);
                lastKnownPosition = playerTransform.position; // Liên tục cập nhật LKP
                isTrackingLKP = false; // Không cần dò LKP nữa vì đang nhìn thấy

                TriggerChaseState(); // Đảm bảo nhạc luôn bật
            }
            // 2. NẾU KHUẤT TẦM NHÌN (SAU TƯỜNG) HOẶC CHẠY RA KHỎI 15M (Mất dấu)
            else
            {
                if (!isTrackingLKP)
                {
                    // Vừa mới mất dấu: Chốt lại vị trí cuối cùng và đi tới đó để kiểm tra
                    isTrackingLKP = true;
                    lastKnownPosition = playerTransform.position;
                    agent.SetDestination(lastKnownPosition);
                }
                else
                {
                    // Đang trên đường đi kiểm tra vị trí LKP
                    if (agent.remainingDistance <= 1.5f)
                    {
                        // Tới nơi mà không thấy ai -> Cắt đuôi thành công
                        isTrackingLKP = false;
                        isHuntingMode = false;

                        EndChaseState(); // Tắt nhạc rượt

                        ChangeState(EnemyState.Idle); // Trở về tuần tra
                        return;
                    }
                }
            }

            // 3. JUMPSCARE (Chỉ nhảy ra khi đủ gần và nhìn thấy)
            if (distance <= reachRadius && canSeePlayer)
            {
                EndChaseState();
                StartCoroutine(ShadowReachRoutine());
            }
        }


        private IEnumerator ShadowReachRoutine()
        {
            isReaching = true;
            isJumpscaring = true;
            agent.isStopped = true;

            if (reachParticles != null) reachParticles.Play();
            var playerMovement = playerTransform.GetComponent<PlayerMovementController>();
            if (playerMovement != null) playerMovement.enabled = false;

            if (cameraGlitch != null) cameraGlitch.StartCinematicGlitch();

            if (audioSource != null && corruptionClip != null)
                audioSource.PlayOneShot(corruptionClip, 1f);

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
                timer += Time.deltaTime;
                yield return null;
            }
            if (audioSource != null && approachingClip != null)
                audioSource.PlayOneShot(approachingClip, 1f);

            while (timer < 6f)
            {
                if (agent.isOnNavMesh) agent.SetDestination(playerTransform.position);
                timer += Time.deltaTime;
                yield return null;
            }

            agent.isStopped = true;
            if (audioSource != null && attackJumpscareClips.Length > 0)
            {
                AudioClip scareClip = attackJumpscareClips[Random.Range(0, attackJumpscareClips.Length)];
                for (int i = 0; i < jumpscareVolumeBoost; i++) audioSource.PlayOneShot(scareClip, 1f);
            }

            if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(true);

            yield return new WaitForSeconds(2f);

            if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(false);
            if (reachParticles != null) reachParticles.Stop();

            if (cameraGlitch != null) cameraGlitch.StopCinematicGlitch();
            if (playerTransform != null && damageDealer != null)
            {
                // Deal damage without collider interaction
                damageDealer.DealDamageTo(playerTransform.gameObject);
                Debug.Log("[ShadowDiverEnemy] Jumpscare finished. Insta-Kill triggered via OOP DamageDealer!");
            }

            ResetAgentState(originalSpeed, originalStoppingDist, playerMovement);
            VanishAndRelocate();
        }
        /// <summary>
        /// Encapsulates the logic for initiating the active chase state, including audio cues.
        /// Prevents redundant audio triggers if the enemy is already chasing.
        /// </summary>
        private void TriggerChaseState()
        {
            if (isActivelyChasing) return;

            isActivelyChasing = true;

            // Play the initial spotting scream/roar (OneShot so it overlaps nicely with music)
            if (audioSource != null && spotScreamClip != null)
            {
                audioSource.PlayOneShot(spotScreamClip, 1f);
            }

            // Start the looping chase music
            if (chaseAudioSource != null && chaseMusicClip != null)
            {
                chaseAudioSource.clip = chaseMusicClip;
                chaseAudioSource.loop = true;
                chaseAudioSource.Play();
            }

            Debug.Log("[ShadowDiverEnemy] Chase State TRIGGERED. Playing scream and chase music.");
        }

        /// <summary>
        /// Cleans up the chase state, halting chase music and resetting tracking flags.
        /// </summary>
        private void EndChaseState()
        {
            if (!isActivelyChasing) return;

            isActivelyChasing = false;

            if (chaseAudioSource != null && chaseAudioSource.isPlaying)
            {
                chaseAudioSource.Stop();
            }

            Debug.Log("[ShadowDiverEnemy] Chase State ENDED. Stopping chase music.");
        }

        /// <summary>
        /// Overloaded method to reset the agent state, including restoring player movement.
        /// and cancelling any ongoing cinematic glitch effects if get killed.
        /// </summary>
        protected override void HandleDeath()
        {
            base.HandleDeath(); // Chạy quy trình chết chuẩn của EnemyBase

            if (isReaching || isJumpscaring)
            {
                CancelCinematicAttack(); // Hủy Coroutine và nhả Camera về cho người chơi
                Debug.Log("[ShadowDiverEnemy] Killed mid-jumpscare! Attack canceled.");
            }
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
            if (playerMovement != null) playerMovement.enabled = true;
        }

        private bool HasLineOfSight()
        {
            Vector3 origin = transform.position + Vector3.up;
            Vector3 target = playerTransform.position + Vector3.up;

            if (Physics.Linecast(origin, target, out RaycastHit hit, obstacleLayer, QueryTriggerInteraction.Ignore))
                return false;
            return true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (((1 << other.gameObject.layer) & lightLayer) != 0) ToggleLight(other, false);
        }

        private void OnTriggerExit(Collider other)
        {
            if (((1 << other.gameObject.layer) & lightLayer) != 0)
            {
                bool isCoveredByAnother = false;
                foreach (ShadowDiverEnemy diver in activeDivers)
                {
                    if (diver != this && diver.gameObject.activeInHierarchy)
                    {
                        if (Vector3.Distance(diver.transform.position, other.transform.position) <= 12f)
                        {
                            isCoveredByAnother = true;
                            break;
                        }
                    }
                }
                if (!isCoveredByAnother) ToggleLight(other, true);
            }
        }

        private void ToggleLight(Collider c, bool turnOn)
        {
            Light[] lights = c.GetComponentsInChildren<Light>();
            foreach (Light l in lights) l.enabled = turnOn;

            Renderer[] renderers = c.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers)
            {
                if (!originalEmissions.ContainsKey(r))
                {
                    if (r.material.HasProperty("_EmissiveColor"))
                        originalEmissions[r] = r.material.GetColor("_EmissiveColor");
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

            if (reachParticles != null) reachParticles.Stop();
            if (cameraGlitch != null) cameraGlitch.StopCinematicGlitch();
            if (cachedKillJumpscareUI != null) cachedKillJumpscareUI.SetActive(false);
            if (cachedStalkJumpscareUI != null) cachedStalkJumpscareUI.SetActive(false);

            if (playerTransform != null)
            {
                var playerMovement = playerTransform.GetComponent<PlayerMovementController>();
                if (playerMovement != null) playerMovement.enabled = true;
            }

            // QUAN TRỌNG: Phục hồi lại tốc độ và khoảng cách dừng sau khi bị Stun ngắt ngang
            if (agent != null && agent.isOnNavMesh)
            {
                agent.speed = defaultSpeed;
                agent.stoppingDistance = 0f; // Trả về mặc định để có thể tiếp tục rượt đuổi
            }
        }

        private void VanishAndRelocate()
        {
            Vector3 randomPoint = playerTransform.position + Random.insideUnitSphere * 40f;
            if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, 40f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                DecideBehavior();
            }
        }

        private void CheckFlashlightExposure()
        {
            if (Time.time < lightCheckTimer) return;
            lightCheckTimer = Time.time + lightCheckInterval;

            if (FlashlightController.Local != null && FlashlightController.Local.IsOn)
            {
                Vector3 targetPoint = transform.position + Vector3.up * 1.5f;
                LayerMask obstacleMask = LayerMask.GetMask("Default", "Wall", "Obstacle");

                bool isHitByLight = FlashlightController.Local.IsIlluminating(targetPoint, this.transform, obstacleMask);

                if (isHitByLight)
                {
                    Debug.Log("Shadow Diver exposed to flashlight! Initiating flee protocol.");

                    if (vanishClip != null)
                    {
                        AudioSource.PlayClipAtPoint(vanishClip, transform.position);
                    }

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
        /// Forces the entity into a panicked state, running directly away from the player.
        /// </summary>
        private void InitiateFleeSequence()
        {
            isFleeing = true;
            fleeTimer = fleeDuration;

            if (agent.isOnNavMesh)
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
            if (playerTransform == null || !agent.isOnNavMesh) return;

            // Determine the base direction strictly away from the player
            Vector3 baseFleeDirection = (transform.position - playerTransform.position).normalized;

            Vector3 bestFleePoint = transform.position;
            float maxDistanceFromPlayer = -1f;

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

                float distToPlayer = Vector3.Distance(validPoint, playerTransform.position);

                // Select the evaluated point that keeps the entity furthest from the player
                if (distToPlayer > maxDistanceFromPlayer)
                {
                    maxDistanceFromPlayer = distToPlayer;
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

            // 2. Halt the active chase state and its associated audio
            if (isActivelyChasing)
            {
                EndChaseState();
                Debug.Log("[ShadowDiverEnemy] Chase state aborted due to STUN.");
            }

            // 3. Force stop all local coroutines (failsafe against ongoing reaching delays)
            StopAllCoroutines();

            // 4. Execute base stun logic (stops agent, plays stun animation, etc.)
            base.ApplyStun(duration);
        }

    }
}