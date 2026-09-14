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

        [Header("Shadow Diver Settings")]
        public float vanishRadius = 2.5f;
        public float reachRadius = 6f;
        public LayerMask lightLayer;
        public LayerMask obstacleLayer;

        [Header("Sanity & Glitch")]
        public float glitchTriggerRadius = 15f;

        [Header("Stalking Jumpscare (Punishment)")]
        [Tooltip("Giữ AudioSource này ở dạng 2D (Spatial Blend = 0) cho Jumpscare")]
        public AudioSource audioSource;
        public AudioClip[] jumpscareClips;
        [Range(1, 5)] public int jumpscareVolumeBoost = 2;
        public AudioClip[] caveSoundClips;
        [Range(0f, 1f)] public float caveSoundVolume = 0.4f;

        [Header("Kill Jumpscare (Hunting Cinematic)")]
        public AudioClip corruptionClip;
        public AudioClip approachingClip;
        public AudioClip[] attackJumpscareClips;

        // --- MODIFIED AUDIO FIELDS ---
        [Header("Ambience & Vanish Audio (3D)")]
        public AudioSource ambientSource; // Dedicated 3D AudioSource
        public AudioClip[] ambientClips;
        public AudioClip vanishClip;
        public float minAmbientInterval = 3f;
        public float maxAmbientInterval = 8f;

        // Use a static timer to share cooldown across all enemy instances
        private static float globalAmbientNextTime = 0f;
        // ------------------------------

        [Header("Integration Hooks")]
        public UnityEvent OnPlayerRooted;
        public UnityEvent OnPlayerReleased;
        public UnityEvent OnPlayerInstaKill;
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

        private void OnEnable()
        {
            activeDivers.Add(this);
            propBlock = new MaterialPropertyBlock();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            // --- AUDIO SETUP ---
            // Auto-create a dedicated 3D AudioSource for ambience if not assigned
            if (ambientSource == null)
            {
                ambientSource = gameObject.AddComponent<AudioSource>();
                ambientSource.spatialBlend = 1f; // Force 100% 3D
                ambientSource.rolloffMode = AudioRolloffMode.Linear; // Linear makes 3D sound much more realistic
                ambientSource.minDistance = 3f; // Full volume within 3m
                ambientSource.maxDistance = 25f; // Fully silent beyond 25m
            }

            // Initialize the global timer once
            if (globalAmbientNextTime == 0f)
            {
                globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);
            }
            // -------------------

            DecideBehavior();
        }

        private void OnDisable()
        {
            activeDivers.Remove(this);
        }

        private void DecideBehavior()
        {
            isHuntingMode = forceHuntingMode || (Random.value > 0.7f);
            isReaching = false;
            isJumpscaring = false;
            ChangeState(isHuntingMode ? EnemyState.Chasing : EnemyState.Idle);
        }

        protected override void HandleStateMachine()
        {
            CheckFlashlightExposure();
            if (isJumpscaring) return;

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

        // --- MODIFIED AMBIENT LOGIC ---
        private void PlayAmbientSounds()
        {
            if (ambientClips == null || ambientClips.Length == 0 || ambientSource == null) return;

            // Only one enemy in the map will pass this check at a time
            if (Time.time >= globalAmbientNextTime)
            {
                AudioClip clip = ambientClips[Random.Range(0, ambientClips.Length)];
                ambientSource.PlayOneShot(clip, 1f);

                // Set cooldown for ALL enemies
                globalAmbientNextTime = Time.time + Random.Range(minAmbientInterval, maxAmbientInterval);
            }
        }
        // ------------------------------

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
            agent.SetDestination(playerTransform.position);

            if (distance <= reachRadius && HasLineOfSight())
            {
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
            OnPlayerRooted?.Invoke();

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
            OnPlayerInstaKill?.Invoke();

            ResetAgentState(originalSpeed, originalStoppingDist, playerMovement);
            VanishAndRelocate();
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

            OnPlayerReleased?.Invoke();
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
                    Debug.Log("Shadow Diver has been flashlighted!");

                    if (vanishClip != null)
                    {
                        AudioSource.PlayClipAtPoint(vanishClip, transform.position);
                    }

                    if (isReaching || isJumpscaring)
                    {
                        CancelCinematicAttack();
                    }

                    VanishAndRelocate();
                }
            }
        }
    }
}
