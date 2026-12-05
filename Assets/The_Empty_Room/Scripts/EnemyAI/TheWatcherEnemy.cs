using System;
using System.Collections;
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
            WaitingToSpawn,
            Staring,
            VanishBeforeKill,
            JumpscareKilling,
            Transitioned
        }

        [Header("Phase Management")]
        [Tooltip("Reference to the parent manager orchestrating the transition to Phase 2 (ThatThing).")]
        public ObungaPhaseManager phaseManager;

        [Tooltip("Total duration of Phase 1 in seconds before switching to ThatThing chase (90s = 1.5 minutes).")]
        public float phase1Duration = 90f;

        [Tooltip("Initial delay before TheThing first appears.")]
        public float initialSpawnDelay = 5f;

        [Header("Phase 1: Spawn & Relocate Settings")]
        public Vector2 scaleRange = new Vector2(1.2f, 2.5f);

        [Tooltip("Distance in front of the player when spawning/relocating.")]
        public Vector2 frontSpawnDistanceRange = new Vector2(8f, 12f);

        [Tooltip("Distance to the left/right of the player if a Wall blocks the front.")]
        public Vector2 sideSpawnDistanceRange = new Vector2(5f, 8f);

        [Tooltip("If the player gets closer than this, TheThing vanishes then jumpscares and kills them.")]
        public float approachTriggerDistance = 3.5f;

        [Tooltip("If the player walks farther than this, TheThing teleports in front/beside them again.")]
        public float relocateAwayDistance = 16f;

        [Header("Phase 1: Vanish & Kill Jumpscare")]
        [Tooltip("Random seconds to stay vanished after the player approaches, before the lethal jumpscare.")]
        public Vector2 vanishBeforeKillDelayRange = new Vector2(2f, 4f);

        public float jumpscareDuration = 0.8f;

        [Tooltip("DamageDealer used to kill the player on jumpscare.")]
        public DamageDealer damageDealer;

        [Header("Audio Settings")]
        public AudioClip combinedAudioClip;

        [Tooltip("Audio clip played during the lethal jumpscare.")]
        public AudioClip jumpscareClip;

        public Vector2 distantStareAudio = new Vector2(0f, 5f);
        public Vector2 laughAudio = new Vector2(10.5f, 11.5f);

        [Header("References & Layers")]
        public AudioSource audioSource;
        public LayerMask obstacleMask;

        [Tooltip("Layer mask for walls to decide whether to spawn in front or beside the player.")]
        public LayerMask wallLayer;

        private WatcherPhase currentPhase = WatcherPhase.WaitingToSpawn;
        private Camera mainCam;

        private float totalSurvivalTime = 0f;
        private float spawnTimer = 0f;
        private bool hasPlayedStareAudio = false;
        private Coroutine activeAudioCoroutine;
        private Coroutine activeKillCoroutine;

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource != null)
            {
                audioSource.clip = combinedAudioClip;
                audioSource.playOnAwake = false;
            }

            if (damageDealer == null) damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer == null) damageDealer = GetComponentInParent<DamageDealer>();

            // Default wallLayer to "Wall" if left unassigned in Inspector
            if (wallLayer == 0)
            {
                int wallLayerIndex = LayerMask.NameToLayer("Wall");
                if (wallLayerIndex != -1) wallLayer = 1 << wallLayerIndex;
            }

            MonoBehaviour facePlayerScript = GetComponent("FacePlayer") as MonoBehaviour;
            if (facePlayerScript != null)
            {
                facePlayerScript.enabled = false;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ResetPhaseToInitial();
        }

        /// <summary>
        /// Stops any in-flight jumpscare/audio routines and resets Phase 1 back to its initial waiting state.
        /// </summary>
        public void ResetPhaseToInitial()
        {
            StopAllCoroutines();
            activeAudioCoroutine = null;
            activeKillCoroutine = null;

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            VanishEntity();
            totalSurvivalTime = 0f;
            spawnTimer = initialSpawnDelay;
            hasPlayedStareAudio = false;
            TransitionToPhase(WatcherPhase.WaitingToSpawn);
        }

        protected override void OnPlayerSealedInExitElevator()
        {
            base.OnPlayerSealedInExitElevator();

            if (activeKillCoroutine != null)
            {
                StopCoroutine(activeKillCoroutine);
                activeKillCoroutine = null;
            }

            if (activeAudioCoroutine != null)
            {
                StopCoroutine(activeAudioCoroutine);
                activeAudioCoroutine = null;
            }

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            VanishEntity();

            if (currentPhase == WatcherPhase.VanishBeforeKill || currentPhase == WatcherPhase.JumpscareKilling)
                TransitionToPhase(WatcherPhase.WaitingToSpawn);
        }

        protected override void HandleStateMachine()
        {
            if (playerTransform == null) return;
            if (currentPhase == WatcherPhase.Transitioned) return;
            if (IsPlayerUntargetable()) return;

            // Count Phase 1 timer while not mid-kill
            if (currentPhase != WatcherPhase.VanishBeforeKill && currentPhase != WatcherPhase.JumpscareKilling)
            {
                totalSurvivalTime += Time.deltaTime;
                if (totalSurvivalTime >= phase1Duration)
                {
                    TriggerTransitionToPhase2();
                    return;
                }
            }

            switch (currentPhase)
            {
                case WatcherPhase.WaitingToSpawn:
                    spawnTimer -= Time.deltaTime;
                    if (spawnTimer <= 0f)
                    {
                        if (!TrySpawnNearPlayer())
                        {
                            spawnTimer = 0.5f; // Retry shortly if no valid NavMesh spot found
                        }
                    }
                    break;

                case WatcherPhase.Staring:
                    ProcessStaring();
                    break;

                case WatcherPhase.VanishBeforeKill:
                case WatcherPhase.JumpscareKilling:
                    break;
            }
        }

        private void ProcessStaring()
        {
            // Always face the player
            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0f;
            if (lookDir != Vector3.zero)
            {
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 8f);
            }

            // Play the exact same cut audio clip when spotted
            if (!hasPlayedStareAudio && CheckDirectStare())
            {
                hasPlayedStareAudio = true;
                PlayAudioSprite(distantStareAudio.x, distantStareAudio.y);
            }

            float horizontalDist = GetHorizontalDistance(transform.position, playerTransform.position);

            // 1. Player walked close -> vanish for a few seconds, then jumpscare & kill
            if (horizontalDist <= approachTriggerDistance)
            {
                TransitionToPhase(WatcherPhase.VanishBeforeKill);
                activeKillCoroutine = StartCoroutine(VanishAndKillRoutine());
                return;
            }

            // 2. Player walked away -> relocate in front (or beside if blocked by a Wall)
            if (horizontalDist >= relocateAwayDistance)
            {
                Debug.Log("[TheWatcher] Player moved away. Relocating near player...");
                if (!TrySpawnNearPlayer())
                {
                    VanishEntity();
                    spawnTimer = 0.5f;
                    TransitionToPhase(WatcherPhase.WaitingToSpawn);
                }
            }
        }

        private bool TrySpawnNearPlayer()
        {
            if (mainCam == null) mainCam = Camera.main;

            Vector3 flatForward = mainCam != null ? mainCam.transform.forward : playerTransform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = playerTransform.forward;
            flatForward.Normalize();

            Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;
            Vector3 playerEye = playerTransform.position + Vector3.up * 1.5f;

            Vector3 chosenPos;
            bool foundSpot = false;

            // 1. Check if a Wall blocks the front of the player
            float desiredFrontDist = UnityEngine.Random.Range(frontSpawnDistanceRange.x, frontSpawnDistanceRange.y);
            bool wallInFront = Physics.Raycast(playerEye, flatForward, desiredFrontDist, wallLayer, QueryTriggerInteraction.Ignore);

            if (!wallInFront)
            {
                // Slight angle variation in front (-20 to +20 degrees)
                Vector3 frontDir = Quaternion.Euler(0f, UnityEngine.Random.Range(-20f, 20f), 0f) * flatForward;
                Vector3 targetFrontPos = playerTransform.position + frontDir * desiredFrontDist;
                foundSpot = TryValidateNavMeshSpot(targetFrontPos, playerEye, out chosenPos);
            }
            else
            {
                chosenPos = Vector3.zero;
            }

            // 2. If a Wall is in front (or front NavMesh failed), spawn beside the player (Left or Right)
            if (!foundSpot)
            {
                float sideSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
                Vector3[] sideDirs = new Vector3[]
                {
                    (flatRight * sideSign + flatForward * 0.25f).normalized,
                    (-flatRight * sideSign + flatForward * 0.25f).normalized
                };

                foreach (Vector3 dir in sideDirs)
                {
                    float desiredSideDist = UnityEngine.Random.Range(sideSpawnDistanceRange.x, sideSpawnDistanceRange.y);

                    // Clamp distance if a wall is closer on the side
                    if (Physics.Raycast(playerEye, dir, out RaycastHit sideWallHit, desiredSideDist, wallLayer, QueryTriggerInteraction.Ignore))
                    {
                        desiredSideDist = Mathf.Max(approachTriggerDistance + 1.0f, sideWallHit.distance - 1.0f);
                    }

                    Vector3 targetSidePos = playerTransform.position + dir * desiredSideDist;
                    if (TryValidateNavMeshSpot(targetSidePos, playerEye, out chosenPos))
                    {
                        foundSpot = true;
                        break;
                    }
                }
            }

            if (!foundSpot) return false;

            if (agent != null) agent.enabled = false;
            transform.position = chosenPos;
            transform.up = Vector3.up;

            float randomScale = UnityEngine.Random.Range(scaleRange.x, scaleRange.y);
            transform.localScale = Vector3.one * randomScale;

            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0f;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            hasPlayedStareAudio = false;
            ToggleVisibility(true);
            TransitionToPhase(WatcherPhase.Staring);
            return true;
        }

        private bool TryValidateNavMeshSpot(Vector3 candidatePos, Vector3 playerEye, out Vector3 validPos)
        {
            validPos = Vector3.zero;
            if (!NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                return false;

            // Avoid spawning already inside the instant-approach trigger radius
            float dist = GetHorizontalDistance(hit.position, playerTransform.position);
            if (dist <= approachTriggerDistance + 0.5f)
                return false;

            // Make sure there is no wall/obstacle directly between the spot and player
            Vector3 spotEye = hit.position + Vector3.up * 1.5f;
            if (Physics.Linecast(spotEye, playerEye, wallLayer, QueryTriggerInteraction.Ignore))
                return false;

            validPos = hit.position;
            return true;
        }

        private IEnumerator VanishAndKillRoutine()
        {
            Debug.Log("[TheWatcher] Player approached too close! Vanishing before lethal jumpscare.");

            PlayAudioSprite(laughAudio.x, laughAudio.y);
            VanishEntity();

            float delay = UnityEngine.Random.Range(vanishBeforeKillDelayRange.x, vanishBeforeKillDelayRange.y);
            yield return new WaitForSeconds(delay);

            if (IsPlayerUntargetable())
            {
                VanishEntity();
                activeKillCoroutine = null;
                yield break;
            }

            TransitionToPhase(WatcherPhase.JumpscareKilling);

            if (mainCam == null) mainCam = Camera.main;
            Vector3 inFacePos = mainCam != null
                ? mainCam.transform.position + mainCam.transform.forward * 1.2f
                : playerTransform.position + playerTransform.forward * 1.2f;

            inFacePos.y = playerTransform.position.y;
            transform.position = inFacePos;
            transform.localScale = Vector3.one * 4.0f;

            Vector3 lookDir = (mainCam != null ? mainCam.transform.position : playerTransform.position) - transform.position;
            lookDir.y = 0f;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            ToggleVisibility(true);
            PlayJumpscareAudio(jumpscareClip);

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.PlayDamageShake();
            }

            yield return new WaitForSeconds(jumpscareDuration);

            // Kill the player only if still targetable
            if (!IsPlayerUntargetable())
            {
                if (damageDealer != null)
                {
                    damageDealer.DealDamageTo(playerTransform.gameObject);
                }
                else
                {
                    playerTransform.SendMessage("TakeDamage", 9999f, SendMessageOptions.DontRequireReceiver);
                    playerTransform.SendMessage("ApplyDamage", 9999f, SendMessageOptions.DontRequireReceiver);
                }
            }

            VanishEntity();
            activeKillCoroutine = null;
            TransitionToPhase(WatcherPhase.Transitioned);
        }

        private void TriggerTransitionToPhase2()
        {
            Debug.Log("[TheWatcher] 90 seconds survived! Ending Phase 1 and starting Phase 2 (ThatThing Chase).");
            TransitionToPhase(WatcherPhase.Transitioned);

            if (activeAudioCoroutine != null) StopCoroutine(activeAudioCoroutine);
            if (audioSource != null) audioSource.Stop();
            VanishEntity();

            if (phaseManager != null)
            {
                phaseManager.TransitionToFinalPhase();
            }
            else
            {
                Debug.LogWarning("[TheWatcher] Phase Manager not assigned! Cannot transition to ThatThing.");
            }
        }

        #region Utilities & Audio

        private float GetHorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void VanishEntity()
        {
            ToggleVisibility(false);
            transform.position = new Vector3(0, -500f, 0);
        }

        private void ToggleVisibility(bool isVisible)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = isVisible;
            }
        }

        private void PlayAudioSprite(float startTime, float endTime)
        {
            if (audioSource == null || combinedAudioClip == null) return;

            if (activeAudioCoroutine != null) StopCoroutine(activeAudioCoroutine);
            if (audioSource.clip != combinedAudioClip) audioSource.clip = combinedAudioClip;

            audioSource.Stop();
            audioSource.time = startTime;
            audioSource.Play();

            float duration = Mathf.Max(0.1f, endTime - startTime);
            activeAudioCoroutine = StartCoroutine(StopAudioRoutine(duration));
        }

        private void PlayJumpscareAudio(AudioClip clipToPlay)
        {
            if (audioSource == null || clipToPlay == null) return;

            if (activeAudioCoroutine != null) StopCoroutine(activeAudioCoroutine);
            audioSource.Stop();
            audioSource.clip = clipToPlay;
            audioSource.time = 0f;
            audioSource.Play();
        }

        private IEnumerator StopAudioRoutine(float duration)
        {
            yield return new WaitForSeconds(duration);
            if (audioSource != null) audioSource.Stop();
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

        private void TransitionToPhase(WatcherPhase newPhase)
        {
            currentPhase = newPhase;
        }

        #endregion

        #region Unkillable & Unstunnable Overrides

        public override void ApplyStun(float duration)
        {
            Debug.Log("[TheWatcher] Tried to stun, but this entity is immune in Phase 1.");
        }

        protected override void HandleDeath()
        {
            Debug.Log("[TheWatcher] Cannot be killed in Phase 1.");
        }

        #endregion
    }
}