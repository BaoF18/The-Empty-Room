using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TER.EnemyAI.Base;

namespace TER.EnemyAI
{
    [RequireComponent(typeof(AudioSource))]
    public class TheWatcherEnemy : EnemyBase
    {
        private enum WatcherPhase
        {
            Hidden,             // Waiting to spawn in the map
            DistantStare,       // PHASE 1: Spawned far away, waiting for player to approach
            StalkingBehind,     // PHASE 1: Teleported behind the player, waiting for them to turn around
            Jumpscaring,        // Actively scaring the player before vanishing
            Cooldown,           // Disappeared, waiting for the next cycle

            // --- PHASE 2 STATES ---
            Phase2_Approaching, // Spawns silently, teleports closer step-by-step, turns off lights
            Phase2_VanishWait,  // Reaches player, vanishes, restores lights, waits 10 seconds
            Phase2_FinalScare   // Teleports huge in front of the player's face
        }
        [Header("Phase Management")]
        [Tooltip("Reference to the parent manager orchestrating the phase transitions.")]
        public ObungaPhaseManager phaseManager;
        [Header("Phase 1: Watcher Specifics")]
        public Vector2 scaleRange = new Vector2(1f, 4f);
        public float ceilingSpawnChance = 0.3f;
        public float stalkBehindChance = 0.5f;
        public float stalkDistance = 1.2f;
        public float jumpscareDuration = 0.8f;

        [Header("Phase 2: Shadow Stalker Settings")]
        [Tooltip("Time in seconds before Phase 2 logic is allowed to trigger.")]
        public float phase2UnlockTime = 90f;

        [Tooltip("Time in seconds between each teleport step towards the player.")]
        public float phase2StepInterval = 1.0f;

        [Tooltip("Distance in meters the entity teleports forward per step.")]
        public float phase2StepDistance = 2.5f;

        [Tooltip("Radius around the entity where lights are temporarily disabled.")]
        public float lightDisableRadius = 6.0f;

        [Header("Audio Settings")]
        public AudioClip combinedAudioClip;

        [Tooltip("Audio clip used exclusively for the Phase 1 turnaround jumpscare.")]
        public AudioClip jumpscareClip;

        [Tooltip("Audio clip used exclusively for the Phase 2 massive in-face jumpscare.")]
        public AudioClip phase2JumpscareClip;

        public Vector2 distantStareAudio = new Vector2(0f, 5f);
        public Vector2 laughAudio = new Vector2(10.5f, 11.5f);

        [Header("References & Layers")]
        public AudioSource audioSource;
        public LayerMask obstacleMask;

        [Tooltip("Layer mask specifically for ceiling lights to properly disable their emissive materials.")]
        public LayerMask lightLayer;

        private WatcherPhase currentPhase = WatcherPhase.Hidden;
        private Camera mainCam;
        private float initialDistanceToPlayer;
        private bool isFirstEncounter = true;

        // --- PHASE 1 TIMERS & TRACKING ---
        private float cooldownTimer = 0f;
        private float stalkingTimeout = 0f;
        private bool hasPlayedDistantAudio = false;
        private bool isSpawnedOnCeiling = false;
        private Vector3 lastPlayerPosition;
        private Coroutine activeAudioCoroutine;

        // --- PHASE 2 TIMERS & TRACKING ---
        private float totalSurvivalTime = 0f;
        private float phase2StepTimer = 0f;
        private float phase2VanishTimer = 0f;

        // --- EMISSION & LIGHT TRACKING (Mirrored from ShadowDiver) ---
        private MaterialPropertyBlock propBlock;
        private Dictionary<Renderer, Color> originalEmissions = new Dictionary<Renderer, Color>();
        private List<Collider> currentlyDisabledLightColliders = new List<Collider>();

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            audioSource.clip = combinedAudioClip;
            audioSource.playOnAwake = false;

            propBlock = new MaterialPropertyBlock();

            // Disable conflicting look-at scripts if they exist on the prefab
            MonoBehaviour facePlayerScript = GetComponent("FacePlayer") as MonoBehaviour;
            if (facePlayerScript != null)
            {
                facePlayerScript.enabled = false;
                Debug.Log("[TheWatcher] Disabled conflicting 'FacePlayer' script to manage rotation natively.");
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            TransitionToPhase(WatcherPhase.Cooldown);
            cooldownTimer = 10f;
            totalSurvivalTime = 0f;
        }

        protected override void HandleStateMachine()
        {
            if (playerTransform == null) return;

            // Accumulate survival time to unlock Phase 2
            totalSurvivalTime += Time.deltaTime;

            switch (currentPhase)
            {
                case WatcherPhase.Cooldown:
                    ProcessCooldown();
                    break;
                case WatcherPhase.DistantStare:
                    ProcessDistantStare();
                    break;
                case WatcherPhase.StalkingBehind:
                    ProcessStalkingBehind();
                    break;
                case WatcherPhase.Jumpscaring:
                    break; // Ignore logic while Coroutine is running

                // --- PHASE 2 ---
                case WatcherPhase.Phase2_Approaching:
                    ProcessPhase2Approaching();
                    break;
                case WatcherPhase.Phase2_VanishWait:
                    ProcessPhase2VanishWait();
                    break;
            }
        }

        private void LateUpdate()
        {
            // Delta Translation is ONLY used during Phase 1 StalkingBehind
            if (currentPhase == WatcherPhase.StalkingBehind && playerTransform != null)
            {
                Vector3 playerPosDelta = playerTransform.position - lastPlayerPosition;
                transform.position += playerPosDelta;
                lastPlayerPosition = playerTransform.position;

                Vector3 lookDir = playerTransform.position - transform.position;
                lookDir.y = 0;
                if (lookDir != Vector3.zero)
                {
                    transform.rotation = Quaternion.LookRotation(lookDir);
                }
            }
        }

        #region Phase 1 Logic

        private void ProcessCooldown()
        {
            cooldownTimer -= Time.deltaTime;
            if (cooldownTimer <= 0f)
            {
                // Decide which phase to execute based on survival time
                if (totalSurvivalTime >= phase2UnlockTime)
                {
                    AttemptSpawnPhase2();
                }
                else
                {
                    AttemptSpawnDistant();
                }
            }
        }

        private void ProcessDistantStare()
        {
            float currentDistance = Vector3.Distance(transform.position, playerTransform.position);

            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero)
            {
                Vector3 upDirection = isSpawnedOnCeiling ? Vector3.down : Vector3.up;
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.LookRotation(lookDir, upDirection), Time.deltaTime * 5f);
            }

            if (!hasPlayedDistantAudio && CheckDirectStare())
            {
                hasPlayedDistantAudio = true;
                PlayAudioSprite(distantStareAudio.x, distantStareAudio.y);
            }

            if (currentDistance <= initialDistanceToPlayer * 0.5f)
            {
                PlayAudioSprite(laughAudio.x, laughAudio.y);

                bool shouldStalk = isFirstEncounter || (UnityEngine.Random.value <= stalkBehindChance);

                if (shouldStalk)
                {
                    TeleportBehindPlayer();
                    TransitionToPhase(WatcherPhase.StalkingBehind);
                }
                else
                {
                    VanishEntity();
                    cooldownTimer = UnityEngine.Random.Range(15f, 30f);
                    TransitionToPhase(WatcherPhase.Cooldown);
                }
            }
        }

        private void ProcessStalkingBehind()
        {
            if (CheckPlayerLookBack())
            {
                TransitionToPhase(WatcherPhase.Jumpscaring);
                StartCoroutine(JumpscareRoutine());
                return;
            }

            stalkingTimeout -= Time.deltaTime;
            if (stalkingTimeout <= 0f)
            {
                Debug.Log("[TheWatcher] Player ignored the entity. Vanishing gracefully.");
                VanishEntity();
                cooldownTimer = UnityEngine.Random.Range(15f, 30f);
                TransitionToPhase(WatcherPhase.Cooldown);
            }
        }

        #endregion

        #region Phase 2 Logic (Shadow Stalker)

        private void AttemptSpawnPhase2()
        {
            // Spawn far away silently in the player's general direction
            Vector3 randomDirection = playerTransform.forward + UnityEngine.Random.insideUnitSphere * 0.3f;
            Vector3 targetPos = playerTransform.position + randomDirection.normalized * UnityEngine.Random.Range(20f, 30f);

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 15f, NavMesh.AllAreas))
            {
                Vector3 rayOrigin = hit.position + Vector3.up * 1.5f;
                Vector3 playerEye = playerTransform.position + Vector3.up * 1.5f;

                if (!Physics.Linecast(rayOrigin, playerEye, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    agent.enabled = false;

                    // Reset orientation and scale for standard ground approach
                    transform.localScale = Vector3.one * 1.5f;
                    transform.position = hit.position;
                    transform.up = Vector3.up;
                    isSpawnedOnCeiling = false;

                    ToggleVisibility(true);

                    // Initial area light disable
                    DisableNearbyLightsAndEmissions(transform.position);

                    phase2StepTimer = phase2StepInterval;
                    TransitionToPhase(WatcherPhase.Phase2_Approaching);

                    Debug.Log("[TheWatcher] Phase 2 Triggered. Approaching silently...");
                }
            }
        }

        private void ProcessPhase2Approaching()
        {
            // Always stare directly at the player
            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            // Check if it reached the player
            float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);
            if (distanceToPlayer <= 1.5f)
            {
                Debug.Log("[TheWatcher] Phase 2: Reached the player. Vanishing to prepare final scare.");
                VanishEntity();
                RestoreAllEmissionsAndLights();

                phase2VanishTimer = 10f; // Exact 10 seconds wait as requested
                TransitionToPhase(WatcherPhase.Phase2_VanishWait);
                return;
            }

            // Step-by-step teleportation approach
            phase2StepTimer -= Time.deltaTime;
            if (phase2StepTimer <= 0f)
            {
                Vector3 moveDir = (playerTransform.position - transform.position).normalized;
                Vector3 nextPos = transform.position + (moveDir * phase2StepDistance);

                // Snap to NavMesh to avoid clipping through walls
                if (NavMesh.SamplePosition(nextPos, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                {
                    transform.position = hit.position;
                    DisableNearbyLightsAndEmissions(transform.position);
                }

                phase2StepTimer = phase2StepInterval; // Reset timer for the next step
            }
        }

        private void ProcessPhase2VanishWait()
        {
            phase2VanishTimer -= Time.deltaTime;
            if (phase2VanishTimer <= 0f)
            {
                TransitionToPhase(WatcherPhase.Jumpscaring);
                StartCoroutine(Phase2FinalScareRoutine());
            }
        }

        private IEnumerator Phase2FinalScareRoutine()
        {
            Debug.Log("[TheWatcher] Phase 2: FINAL JUMPSCARE!");

            // Teleport HUGE right into the player's face
            Vector3 inFacePos = mainCam.transform.position + mainCam.transform.forward * 1.5f;

            if (NavMesh.SamplePosition(inFacePos, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                transform.position = hit.position;
            }
            else
            {
                inFacePos.y = playerTransform.position.y;
                transform.position = inFacePos;
            }

            // Force massive scale
            transform.localScale = Vector3.one * 5.0f;

            // Stare directly back at the camera
            Vector3 lookDir = mainCam.transform.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            ToggleVisibility(true);

            PlayJumpscareAudio(phase2JumpscareClip);

            yield return new WaitForSeconds(jumpscareDuration + 0.5f);

            // --- CHANGED LOGIC HERE ---
            VanishEntity();

            if (phaseManager != null)
            {
                // Delegate the transition logic to the parent manager
                phaseManager.TransitionToFinalPhase();
            }
            else
            {
                Debug.LogWarning("[TheWatcher] Phase Manager not assigned. Resetting to Cooldown as a fallback.");
                totalSurvivalTime = 0f;
                cooldownTimer = UnityEngine.Random.Range(20f, 40f);
                TransitionToPhase(WatcherPhase.Cooldown);
            }
        }

        // --- NEW EMISSION LOGIC FOR PHASE 2 ---

        /// <summary>
        /// Scans for objects in the lightLayer within a specific radius and completely darkens them
        /// (both Light components and Material Emission).
        /// </summary>
        private void DisableNearbyLightsAndEmissions(Vector3 center)
        {
            Collider[] hitColliders = Physics.OverlapSphere(center, lightDisableRadius, lightLayer);

            foreach (Collider c in hitColliders)
            {
                if (!currentlyDisabledLightColliders.Contains(c))
                {
                    ToggleLight(c, false);
                    currentlyDisabledLightColliders.Add(c);
                }
            }
        }

        /// <summary>
        /// Restores all Light components and Emissive Materials that were disabled during Phase 2.
        /// </summary>
        private void RestoreAllEmissionsAndLights()
        {
            foreach (Collider c in currentlyDisabledLightColliders)
            {
                if (c != null)
                {
                    ToggleLight(c, true);
                }
            }
            currentlyDisabledLightColliders.Clear();
        }

        /// <summary>
        /// Mirrored from ShadowDiverEnemy to manipulate MaterialPropertyBlocks efficiently.
        /// </summary>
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

        // --------------------------------------

        #endregion

        #region Standard Teleportation & Utilities

        private void AttemptSpawnDistant()
        {
            Vector3 randomDirection = playerTransform.forward + UnityEngine.Random.insideUnitSphere * 0.5f;
            Vector3 targetPos = playerTransform.position + randomDirection.normalized * UnityEngine.Random.Range(20f, 35f);

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 15f, NavMesh.AllAreas))
            {
                Vector3 rayOrigin = hit.position + Vector3.up * 1.5f;
                Vector3 playerEye = playerTransform.position + Vector3.up * 1.5f;

                if (!Physics.Linecast(rayOrigin, playerEye, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    agent.enabled = false;
                    hasPlayedDistantAudio = false;

                    float randomScale = UnityEngine.Random.Range(scaleRange.x, scaleRange.y);
                    transform.localScale = Vector3.one * randomScale;

                    if (UnityEngine.Random.value <= ceilingSpawnChance && FindCeilingPosition(hit.position, out Vector3 ceilingPos))
                    {
                        transform.position = ceilingPos;
                        transform.up = Vector3.down;
                        isSpawnedOnCeiling = true;
                    }
                    else
                    {
                        transform.position = hit.position;
                        transform.up = Vector3.up;
                        isSpawnedOnCeiling = false;
                    }

                    ToggleVisibility(true);

                    initialDistanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);
                    TransitionToPhase(WatcherPhase.DistantStare);
                }
            }
        }

        private void TeleportBehindPlayer()
        {
            ToggleVisibility(false);

            float randomScale = UnityEngine.Random.Range(scaleRange.x, scaleRange.y);
            transform.localScale = Vector3.one * randomScale;
            transform.up = Vector3.up;
            isSpawnedOnCeiling = false;

            Vector3 bodyForward = playerTransform.forward;
            Vector3 behindDirection = -bodyForward;
            behindDirection.y = 0;
            behindDirection.Normalize();

            Vector3 startPos = playerTransform.position + (behindDirection * stalkDistance);
            startPos.y = playerTransform.position.y;
            transform.position = startPos;

            lastPlayerPosition = playerTransform.position;
            stalkingTimeout = 7f;
            ToggleVisibility(true);
        }

        private void VanishEntity()
        {
            ToggleVisibility(false);
            transform.position = new Vector3(0, -500f, 0);
            isSpawnedOnCeiling = false;
        }

        private bool FindCeilingPosition(Vector3 groundPos, out Vector3 ceilingPos)
        {
            ceilingPos = Vector3.zero;
            if (Physics.Raycast(groundPos, Vector3.up, out RaycastHit hit, 30f, obstacleMask))
            {
                ceilingPos = hit.point;
                return true;
            }
            return false;
        }

        private void ToggleVisibility(bool isVisible)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                r.enabled = isVisible;
            }
        }

        #endregion

        #region Mechanics & Audio

        private IEnumerator JumpscareRoutine()
        {
            // Pass the Phase 1 dedicated clip
            PlayJumpscareAudio(jumpscareClip);
            isFirstEncounter = false;

            yield return new WaitForSeconds(jumpscareDuration);

            VanishEntity();
            cooldownTimer = UnityEngine.Random.Range(20f, 40f);
            TransitionToPhase(WatcherPhase.Cooldown);
        }

        private void PlayAudioSprite(float startTime, float endTime)
        {
            if (activeAudioCoroutine != null) StopCoroutine(activeAudioCoroutine);
            if (audioSource.clip != combinedAudioClip) audioSource.clip = combinedAudioClip;

            audioSource.Stop();
            audioSource.time = startTime;
            audioSource.Play();

            float duration = endTime - startTime;
            activeAudioCoroutine = StartCoroutine(StopAudioRoutine(duration));
        }

        /// <summary>
        /// Plays a dedicated jumpscare audio clip dynamically based on the current phase.
        /// </summary>
        private void PlayJumpscareAudio(AudioClip clipToPlay)
        {
            if (activeAudioCoroutine != null) StopCoroutine(activeAudioCoroutine);
            if (clipToPlay != null)
            {
                audioSource.Stop();
                audioSource.clip = clipToPlay;
                audioSource.time = 0f;
                audioSource.Play();
            }
        }

        private IEnumerator StopAudioRoutine(float duration)
        {
            yield return new WaitForSeconds(duration);
            audioSource.Stop();
        }

        private bool CheckDirectStare()
        {
            if (mainCam == null) return false;

            Renderer myRenderer = GetComponentInChildren<Renderer>();
            Vector3 targetPos = myRenderer != null ? myRenderer.bounds.center : transform.position + Vector3.up * 1.5f;

            Vector3 startPos = mainCam.transform.position;
            Vector3 vp = mainCam.WorldToViewportPoint(targetPos);

            if (vp.z > 0 && vp.x >= 0 && vp.x <= 1 && vp.y >= 0 && vp.y <= 1)
            {
                float dist = Vector3.Distance(startPos, targetPos);
                Vector3 dir = (targetPos - startPos).normalized;

                if (Physics.Raycast(startPos, dir, out RaycastHit hit, dist, obstacleMask))
                {
                    if (hit.collider.transform.IsChildOf(this.transform) || hit.collider.gameObject == this.gameObject) return true;
                    if (hit.collider.transform.root == mainCam.transform.root) return true;
                    return false;
                }
                return true;
            }
            return false;
        }

        private bool CheckPlayerLookBack()
        {
            if (mainCam == null) return false;

            Vector3 dirToEntity = (transform.position - mainCam.transform.position).normalized;
            float lookDotProduct = Vector3.Dot(mainCam.transform.forward, dirToEntity);
            return lookDotProduct > 0.5f;
        }

        private void TransitionToPhase(WatcherPhase newPhase)
        {
            currentPhase = newPhase;
        }

        #endregion

        #region Unkillable & Unstunnable Overrides

        public override void ApplyStun(float duration)
        {
            Debug.Log("[TheWatcher] Tried to stun, but this entity is immune to physical interactions.");
        }

        protected override void HandleDeath()
        {
            Debug.Log("[TheWatcher] Cannot be killed. Transcending physical death.");
            RestoreAllEmissionsAndLights(); // Clean up lights if destroyed abruptly
        }

        #endregion
    }
}