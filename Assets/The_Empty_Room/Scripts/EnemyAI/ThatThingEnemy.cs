using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using TER.EnemyAI.Base;

namespace TER.EnemyAI
{
    [RequireComponent(typeof(AudioSource))]
    public class ThatThingEnemy : EnemyBase
    {
        private enum ThatThingPhase
        {
            Hidden,
            DormantStare,
            Transforming,
            ActiveChase,
            Jumpscaring,
            Respawning
        }

        [Header("Phase 2 (Chase): Spawn & Respawn Settings")]
        [Tooltip("Optional: Specific spawn/respawn point for ThatThing. Leave empty to spawn randomly on NavMesh near player.")]
        public Transform spawnPoint;

        [Tooltip("Time in seconds ThatThing stays despawned after dying before respawning to chase again (120s = 2 minutes).")]
        public float respawnDelay = 120f;

        [Tooltip("Maximum number of times ThatThing can respawn after being killed.")]
        public int maxRespawns = 2;

        /// <summary>
        /// True when ThatThing has died on its final life and will not respawn again.
        /// </summary>
        public bool IsPermanentlyDefeated =>
            (currentState == EnemyState.Dead || (healthComponent != null && healthComponent.IsDead)) &&
            currentRespawnCount >= maxRespawns;

        [Tooltip("Minimum seconds to wait before hiding the body; if the Die animation clip is longer, ThatThing waits for the full clip to finish.")]
        public float deathAnimDespawnDelay = 2.5f;

        [Tooltip("Brief pause (seconds) after the Die animation reaches its final frame before hiding the body.")]
        [Min(0f)] public float deathFinalPoseHoldDuration = 0.15f;

        [Header("Phase 2 (Chase): 2D to 3D Transition")]
        [Tooltip("The GameObject containing the 2D Quad/Sprite (will be disabled after transformation).")]
        public GameObject old2DModel;

        [Tooltip("The GameObject containing the new 3D rigged model (will be enabled after transformation).")]
        public GameObject new3DModel;

        [Tooltip("The Animator component on the new 3D model.")]
        public Animator animator;

        [Tooltip("A Light component placed at the 2D model's eyes to simulate the blinding transformation glow.")]
        public Light blindingEyeLight;
        [Tooltip("Max intensity the light will reach before the crack.")]
        public float maxBlindingIntensity = 100f;

        [Header("Phase 2: Animation State Names")]
        public string runAnimState = "Running";
        public string jumpAttackAnimState = "JumpAttack";
        public string dieAnimState = "Die";

        [Tooltip("The specific bone on the 3D model (e.g., Head or Chest) that the camera will track during the JumpAttack.")]
        public Transform modelTrackingBone;

        [Header("Phase 2: Audio Clips")]
        public AudioClip spawnClip;
        public AudioClip transformationCrackClip;
        public AudioClip runVoiceClip;
        public AudioClip chaseMusicClip;
        public AudioClip screamLoopClip;
        public AudioClip killVoiceClip;
        public AudioClip killDisappearClip;
        public AudioClip deathClip;

        public AudioClip[] knockbackClips;

        [Header("Phase 2: Audio Sources")]
        public AudioSource mainAudioSource;
        public AudioSource chaseMusicSource;
        public AudioSource screamLoopSource;

        [Header("Phase 2: Chase & Speed Override")]
        public float chaseMoveSpeed = 10f;
        public float chaseAcceleration = 25f;

        [Header("Phase 2: Cinematic & Attack Settings")]
        public float zoomFOV = 30f;
        public float zoomSpeed = 2f;
        public float preCrackHoldTime = 1.5f;

        [Tooltip("Duration (seconds) for the camera to smoothly zoom in while the blinding light ramps up.")]
        [Min(0.1f)] public float zoomInDuration = 1.2f;

        [Tooltip("Duration (seconds) for the blinding light to fade out before the camera begins zooming back out.")]
        [Min(0.05f)] public float lightFadeOutDuration = 0.45f;

        [Tooltip("Duration (seconds) for the camera to smoothly return to normal FOV after the light turns off.")]
        [Min(0.1f)] public float zoomOutDuration = 0.65f;

        [Header("Phase 2: Spawn Placement & Stare Detection")]
        [Tooltip("Minimum horizontal distance (meters) from the player when spawning in 2D DormantStare.")]
        [Min(5f)] public float initialSpawnMinDistance = 14f;

        [Tooltip("Maximum horizontal distance (meters) from the player when spawning in 2D DormantStare.")]
        [Min(8f)] public float initialSpawnMaxDistance = 24f;

        [Tooltip("Minimum horizontal cone offset (degrees) from the player's forward look direction.")]
        [Range(0f, 60f)] public float initialSpawnMinAngle = 12f;

        [Tooltip("Maximum horizontal cone offset (degrees) from the player's forward look direction.")]
        [Range(10f, 90f)] public float initialSpawnMaxAngle = 35f;

        [Tooltip("Minimum safe distance from the player when preferring the configured respawn point.")]
        [Min(4f)] public float minRespawnSafeDistance = 12f;

        [Tooltip("Number of NavMesh candidate samples attempted to find a consistent, unobstructed spawn point.")]
        [Range(4, 32)] public int spawnSearchAttempts = 16;

        [Tooltip("Maximum distance (meters) at which looking at the 2D form can trigger transformation.")]
        [Min(5f)] public float maxStareTriggerDistance = 32f;

        [Tooltip("Minimum cosine dot product between camera forward and direction to ThatThing to count as a direct stare.")]
        [Range(0.75f, 0.99f)] public float stareDotThreshold = 0.90f;

        [Tooltip("Fallback delay (seconds) in 2D DormantStare before ThatThing automatically transforms to 3D and chases even if the player never looks at it (0 disables timeout).")]
        [Min(0f)] public float dormantAutoTransformDelay = 10f;

        [Tooltip("Horizontal (XZ) distance to trigger the attack sequence.")]
        public float killDistance = 1.2f;

        [Tooltip("Distance in front of player to place the monster during the JumpAttack animation.")]
        public float jumpscarePlacementDistance = 1.4f;

        [Tooltip("Brief cooldown after hitting the player before it can trigger an attack again.")]
        public float attackCooldown = 1.5f;

        [Tooltip("Delay (seconds) from starting the attack animation until melee damage is evaluated at the strike apex.")]
        [Min(0.05f)] public float attackImpactDelay = 0.45f;

        [Tooltip("Extra horizontal reach tolerance (meters) added to killDistance at strike impact for fair melee hits without camera lock.")]
        [Min(0f)] public float attackReachGrace = 0.9f;

        [Tooltip("Horizontal rotation speed while facing the player during a melee attack swing.")]
        [Min(1f)] public float attackTurnSpeed = 12f;

        [Header("OOP Integrations")]
        public DamageDealer damageDealer;
        public MonoBehaviour cameraShaker;
        public string shakeMethodName = "StartShake";

        [Header("Phase 2: Object Knockback")]
        public string knockbackTag = "Things";
        public float knockbackRadius = 3.5f;
        public float knockbackForce = 22f;
        public float knockbackUpwardModifier = 2.5f;

        [Header("Phase 2: Player Knockback")]
        [Tooltip("When enabled, landing a Phase 2 melee strike launches the player backward without requiring any extra script on the player.")]
        public bool enablePlayerKnockback = true;

        [Tooltip("Initial horizontal launch speed (m/s) applied to the player on a Phase 2 melee hit.")]
        [Min(0f)] public float playerKnockbackSpeed = 18f;

        [Tooltip("Brief upward lift speed (m/s) at the start of the player knockback arc.")]
        [Min(0f)] public float playerKnockbackUpwardSpeed = 3.5f;

        [Tooltip("Duration (seconds) over which the player knockback smoothly decays to zero.")]
        [Min(0.05f)] public float playerKnockbackDuration = 0.35f;

        [Header("Map Interaction")]
        public LayerMask obstacleMask;
        public LayerMask lightLayer;
        public float lightFlickerSpeed = 10f;

        private ThatThingPhase currentPhase = ThatThingPhase.Hidden;
        private Camera mainCam;
        private float originalFOV;
        private float dormantGraceTimer = 0f;
        private float dormantStareElapsed = 0f;
        private float attackCooldownTimer = 0f;
        private int currentRespawnCount = 0;
        private bool isHandlingDeath = false;
        private float initialMainAudioVolume = 1f;
        private float nextChaseRepathTime = 0f;
        private float nextKnockbackScanTime = 0f;
        private float chaseStallTimer = 0f;
        private bool hasLoggedChaseStall = false;
        private NavMeshPath chaseNavPath;
        private readonly Collider[] knockbackOverlapBuffer = new Collider[24];

        private Coroutine activeTransformationCoroutine;
        private Coroutine activeAttackCoroutine;
        private Coroutine activeTrackingCoroutine;
        private Coroutine activePlayerKnockbackCoroutine;
        private NavMeshPath spawnValidationPath;
        private List<Component> activeDisabledPlayerComponents;
        private Transform activeCamPivot;
        private Quaternion activeOriginalPivotLocalRot;
        private Quaternion activeLockedPlayerRot;
        private bool hasActiveJumpscarePose;

        private Dictionary<int, float> knockedObjectsCooldown = new Dictionary<int, float>();
        private float knockbackSFXTimer = 0f;

        private Light[] allMapLights;
        private Dictionary<Light, float> originalLightIntensities = new Dictionary<Light, float>();
        private Dictionary<Renderer, Color> originalEmissions = new Dictionary<Renderer, Color>();
        private MaterialPropertyBlock propBlock;

        private static readonly int ThatThingAnimAttackHash = Animator.StringToHash("Attack");
        private static readonly int ThatThingAnimGotHitHash = Animator.StringToHash("GotHit");
        private static readonly int ThatThingAnimIsStunnedHash = Animator.StringToHash("IsStunned");
        private static readonly int ThatThingAnimDieHash = Animator.StringToHash("Die");
        private static readonly int ThatThingAnimIsDeadHash = Animator.StringToHash("IsDead");

        /// <summary>
        /// Allows GotHit flinch feedback only when the 3D form is actively chasing or stunned (never mid-attack or hidden).
        /// </summary>
        protected override bool CanPlayHitReaction =>
            currentState != EnemyState.Dead &&
            !isHandlingDeath &&
            (currentPhase == ThatThingPhase.ActiveChase || currentState == EnemyState.Stun);

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            if (mainCam != null) originalFOV = mainCam.fieldOfView;

            if (animator != null)
            {
                enemyAnimator = animator;
            }

            if (mainAudioSource == null) mainAudioSource = GetComponent<AudioSource>();
            if (mainAudioSource != null) initialMainAudioVolume = Mathf.Clamp01(mainAudioSource.volume);
            AudioManager.RegisterManagedSource(mainAudioSource, AudioType.SFX);
            AudioManager.RegisterManagedSource(chaseMusicSource, AudioType.BGM);
            AudioManager.RegisterManagedSource(screamLoopSource, AudioType.SFX);

            if (damageDealer == null) damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer == null) damageDealer = GetComponentInParent<DamageDealer>();

            propBlock = new MaterialPropertyBlock();
            spawnValidationPath = new NavMeshPath();
            chaseNavPath = new NavMeshPath();

            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(false);
            if (blindingEyeLight != null)
            {
                blindingEyeLight.intensity = 0f;
                blindingEyeLight.gameObject.SetActive(false);
            }
        }

        protected override void Start()
        {
            base.Start();
            ApplySpeedOverride();
        }

        protected override void HandleStateMachine()
        {
            if (playerTransform == null || currentState == EnemyState.Dead || currentState == EnemyState.Stun) return;
            if (IsPlayerUntargetable()) return;

            if (attackCooldownTimer > 0f)
            {
                attackCooldownTimer -= Time.deltaTime;
            }

            switch (currentPhase)
            {
                case ThatThingPhase.DormantStare:
                    ProcessDormantStare();
                    break;
                case ThatThingPhase.ActiveChase:
                    ProcessActiveChase();
                    break;
                case ThatThingPhase.Jumpscaring:
                    RotateTowardsPlayerHorizontally(attackTurnSpeed);
                    break;
                case ThatThingPhase.Transforming:
                case ThatThingPhase.Respawning:
                    break;
            }
        }

        public void InitiateFinalPhase()
        {
            if (playerTransform == null) LocatePlayer();
            if (mainCam == null) mainCam = Camera.main;

            if (currentState == EnemyState.Dead || playerTransform == null) return;

            if (TryGetSpawnPosition(false, out Vector3 spawnPos))
            {
                if (agent != null) agent.enabled = false;
                transform.position = spawnPos;

                Vector3 lookDir = playerTransform.position - transform.position;
                lookDir.y = 0;
                if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

                SetAllCollidersEnabled(true);

                Set2DModelVisible(true);
                if (new3DModel != null) new3DModel.SetActive(false);

                PlayOneShotSFX(spawnClip);

                dormantGraceTimer = 1.0f;
                dormantStareElapsed = 0f;
                TransitionToPhase(ThatThingPhase.DormantStare);
                Debug.Log("[ThatThing] Chase Phase Initiated. 2D Dormant Stare active.");
            }
        }

        /// <summary>
        /// Stops all Phase 2/3 combat, audio, light flicker, and camera effects and resets ThatThing to its hidden initial state.
        /// </summary>
        public void ResetPhaseToHidden()
        {
            StopAllCoroutines();
            ClearActiveStun();
            activeTransformationCoroutine = null;
            activeAttackCoroutine = null;
            activeTrackingCoroutine = null;
            activePlayerKnockbackCoroutine = null;
            activeCamPivot = null;
            hasActiveJumpscarePose = false;

            if (activeDisabledPlayerComponents != null)
            {
                RestorePlayerComponents(activeDisabledPlayerComponents);
                activeDisabledPlayerComponents = null;
            }

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.RestoreCameraToPlayer();
            }

            if (mainCam != null && originalFOV > 1f)
            {
                mainCam.fieldOfView = originalFOV;
                mainCam.transform.localRotation = Quaternion.identity;
            }

            IgnorePlayerCollision(false);
            StopChaseAudio();
            if (mainAudioSource != null && mainAudioSource.isPlaying)
                mainAudioSource.Stop();
            RestoreMapLights();

            if (agent != null)
            {
                if (agent.isActiveAndEnabled && agent.isOnNavMesh)
                    agent.isStopped = true;
                agent.enabled = false;
            }

            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(false);
            if (blindingEyeLight != null)
            {
                blindingEyeLight.intensity = 0f;
                blindingEyeLight.gameObject.SetActive(false);
            }

            SetAllCollidersEnabled(false);
            ReviveHealthComponent();

            currentRespawnCount = 0;
            isHandlingDeath = false;
            attackCooldownTimer = 0f;
            dormantGraceTimer = 0f;
            dormantStareElapsed = 0f;
            nextChaseRepathTime = 0f;
            nextKnockbackScanTime = 0f;
            ResetSmartPatrolState();
            knockedObjectsCooldown.Clear();

            ChangeState(EnemyState.Idle);
            TransitionToPhase(ThatThingPhase.Hidden);
        }

        #region Phase Behaviors

        private void ProcessDormantStare()
        {
            FacePlayerHorizontally();
            dormantStareElapsed += Time.deltaTime;

            if (dormantGraceTimer > 0f)
            {
                dormantGraceTimer -= Time.deltaTime;
                return;
            }

            if (CheckDirectCrosshairStare())
            {
                BeginTransformation(zoomCamera: true);
                return;
            }

            if (HasDormantStareTimeoutElapsed())
            {
                Debug.Log($"[ThatThing] Player did not look within {dormantAutoTransformDelay:F1}s. Auto-transforming to 3D chase.");
                BeginTransformation(zoomCamera: false);
            }
        }

        private bool HasDormantStareTimeoutElapsed()
        {
            return dormantAutoTransformDelay > 0f && dormantStareElapsed >= dormantAutoTransformDelay;
        }

        private void BeginTransformation(bool zoomCamera)
        {
            TransitionToPhase(ThatThingPhase.Transforming);
            activeTransformationCoroutine = StartCoroutine(TransformationSequence(zoomCamera));
        }

        private IEnumerator TransformationSequence(bool zoomCamera)
        {
            Debug.Log($"[ThatThing] Transformation Sequence Started (zoomCamera={zoomCamera}).");

            if (zoomCamera)
            {
                CaptureBaseCameraFovIfNeeded();
            }

            yield return RampUpBlindingLightAndZoomIn(zoomCamera);

            SwapFrom2DTo3DAndStartChasePresentation();

            // Hold zoomed FOV until the blinding light has completely faded out and turned off.
            yield return FadeOutBlindingLightToZero();

            if (zoomCamera)
            {
                yield return RestoreCameraFovSmoothly();
            }

            activeTransformationCoroutine = null;
            EnableNavigationAndBeginActiveChase();
        }

        private void CaptureBaseCameraFovIfNeeded()
        {
            if (mainCam == null) mainCam = Camera.main;
            if (mainCam != null && originalFOV <= 1f)
            {
                originalFOV = mainCam.fieldOfView;
            }
        }

        private IEnumerator RampUpBlindingLightAndZoomIn(bool zoomCamera)
        {
            float lightRampDuration = Mathf.Max(0.1f, preCrackHoldTime);
            float cameraZoomDuration = zoomInDuration > 0.05f
                ? zoomInDuration
                : (zoomSpeed > 0.01f ? 1f / zoomSpeed : 1.0f);
            float totalStageDuration = zoomCamera
                ? Mathf.Max(lightRampDuration, cameraZoomDuration)
                : lightRampDuration;
            float startFov = mainCam != null ? mainCam.fieldOfView : originalFOV;

            if (blindingEyeLight != null)
            {
                blindingEyeLight.gameObject.SetActive(true);
                blindingEyeLight.enabled = true;
                blindingEyeLight.intensity = 0f;
            }

            float elapsed = 0f;
            while (elapsed < totalStageDuration)
            {
                elapsed += Time.deltaTime;
                FacePlayerHorizontally();

                if (zoomCamera && mainCam != null)
                {
                    float zoomProgress = Mathf.Clamp01(elapsed / cameraZoomDuration);
                    float smoothZoom = Mathf.SmoothStep(0f, 1f, zoomProgress);
                    mainCam.fieldOfView = Mathf.Lerp(startFov, zoomFOV, smoothZoom);
                }

                if (blindingEyeLight != null)
                {
                    float lightProgress = Mathf.Clamp01(elapsed / lightRampDuration);
                    blindingEyeLight.intensity = Mathf.Lerp(0f, maxBlindingIntensity, lightProgress);
                }

                yield return null;
            }

            if (zoomCamera && mainCam != null) mainCam.fieldOfView = zoomFOV;
            if (blindingEyeLight != null) blindingEyeLight.intensity = maxBlindingIntensity;
        }

        private void SwapFrom2DTo3DAndStartChasePresentation()
        {
            PlayOneShotSFX(transformationCrackClip);

            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(true);
            SyncAndPrepare3DAnimatorForChase();

            IgnorePlayerCollision(true);
            StartChaseAudio();
            CacheMapLights();
        }

        private IEnumerator FadeOutBlindingLightToZero()
        {
            if (blindingEyeLight == null)
                yield break;

            float fadeDuration = Mathf.Max(0.05f, lightFadeOutDuration);
            float startIntensity = blindingEyeLight.intensity;
            float elapsed = 0f;

            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / fadeDuration);
                blindingEyeLight.intensity = Mathf.Lerp(startIntensity, 0f, progress);
                yield return null;
            }

            TurnOffBlindingLightImmediately();
        }

        private void TurnOffBlindingLightImmediately()
        {
            if (blindingEyeLight == null)
                return;

            blindingEyeLight.intensity = 0f;
            blindingEyeLight.enabled = false;
            blindingEyeLight.gameObject.SetActive(false);
        }

        private IEnumerator RestoreCameraFovSmoothly()
        {
            if (mainCam == null || originalFOV <= 1f)
                yield break;

            float duration = Mathf.Max(0.1f, zoomOutDuration);
            float startFov = mainCam.fieldOfView;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float smoothProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                mainCam.fieldOfView = Mathf.Lerp(startFov, originalFOV, smoothProgress);
                yield return null;
            }

            mainCam.fieldOfView = originalFOV;
        }

        private void EnableNavigationAndBeginActiveChase()
        {
            ReactivateAgentOnNavMesh();
            ResetChaseNavigationState();
            ChangeState(EnemyState.Chasing);
            TransitionToPhase(ThatThingPhase.ActiveChase);
        }

        private void AbortActiveTransformationIfRunning()
        {
            if (activeTransformationCoroutine != null)
            {
                StopCoroutine(activeTransformationCoroutine);
                activeTransformationCoroutine = null;
            }

            TurnOffBlindingLightImmediately();

            if (mainCam != null && originalFOV > 1f)
            {
                mainCam.fieldOfView = originalFOV;
            }
        }

        private void ProcessActiveChase()
        {
            if (agent == null || !agent.isOnNavMesh) return;

            if (currentState != EnemyState.Chasing)
            {
                ChangeState(EnemyState.Chasing);
            }

            UpdateActiveChaseNavigation();
            FlickerMapLights();
            ProcessObjectKnockback();

            if (attackCooldownTimer > 0f) return;

            Vector3 toPlayer = playerTransform.position - transform.position;
            toPlayer.y = 0f;

            if (toPlayer.magnitude <= killDistance)
            {
                // Require unobstructed line of sight across all solid world geometry so ThatThing cannot jumpscare through doors or walls.
                LayerMask losMask = ResolveSolidObstacleMask();
                Vector3 origin = transform.position + Vector3.up * 1.4f;
                Vector3 target = playerTransform.position + Vector3.up * 1.4f;
                if (!HasBidirectionalLineOfSight(origin, target, losMask, transform, playerTransform))
                    return;

                TransitionToPhase(ThatThingPhase.Jumpscaring);
                activeAttackCoroutine = StartCoroutine(KillJumpscareSequence());
            }
        }

        private void UpdateActiveChaseNavigation()
        {
            ApplySpeedOverride();
            if (agent.isStopped) agent.isStopped = false;

            bool needsImmediateRepath =
                !agent.hasPath ||
                agent.pathStatus == NavMeshPathStatus.PathInvalid;

            if (needsImmediateRepath || Time.time >= nextChaseRepathTime)
            {
                nextChaseRepathTime = Time.time + 0.12f;
                ApplyBestChasePathToPlayer();
            }

            MonitorChaseStallForDiagnostics();
        }

        private void ApplyBestChasePathToPlayer()
        {
            if (chaseNavPath == null) chaseNavPath = new NavMeshPath();

            Vector3 primaryTarget = ResolveNavigablePlayerPosition();
            if (TryApplyCompleteOrValidPath(primaryTarget, requireComplete: true))
                return;

            // If the direct sample landed on an unreachable ledge or furniture edge, probe nearby points toward ThatThing.
            Vector3 toBossFlat = transform.position - playerTransform.position;
            toBossFlat.y = 0f;
            if (toBossFlat.sqrMagnitude > 0.01f)
            {
                toBossFlat.Normalize();
                int areaMask = agent != null ? agent.areaMask : NavMesh.AllAreas;
                float[] probeDistances = { 1.2f, 2.4f };

                for (int i = 0; i < probeDistances.Length; i++)
                {
                    Vector3 probe = playerTransform.position + toBossFlat * probeDistances[i];
                    if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.8f, areaMask) &&
                        TryApplyCompleteOrValidPath(hit.position, requireComplete: true))
                    {
                        return;
                    }
                }
            }

            // Fall back to a partial path only if it actually advances ThatThing forward (prevents 0-length rotation jitter).
            TryApplyCompleteOrValidPath(primaryTarget, requireComplete: false);
        }

        private bool TryApplyCompleteOrValidPath(Vector3 targetPosition, bool requireComplete)
        {
            if (!agent.CalculatePath(targetPosition, chaseNavPath))
                return false;

            if (chaseNavPath.status == NavMeshPathStatus.PathInvalid)
                return false;

            if (requireComplete && chaseNavPath.status != NavMeshPathStatus.PathComplete)
                return false;

            if (!requireComplete && chaseNavPath.corners != null && chaseNavPath.corners.Length > 0)
            {
                Vector3 finalCorner = chaseNavPath.corners[chaseNavPath.corners.Length - 1];
                if (GetHorizontalDistance(transform.position, finalCorner) < 0.35f && agent.hasPath)
                {
                    return true;
                }
            }

            agent.SetPath(chaseNavPath);
            return true;
        }

        private void MonitorChaseStallForDiagnostics()
        {
            float distanceToPlayer = GetHorizontalDistance(transform.position, playerTransform.position);
            bool isStalledFarFromPlayer = distanceToPlayer > (killDistance + 0.6f) && agent.velocity.sqrMagnitude < 0.04f;

            if (!isStalledFarFromPlayer)
            {
                chaseStallTimer = 0f;
                hasLoggedChaseStall = false;
                return;
            }

            chaseStallTimer += Time.deltaTime;
            if (chaseStallTimer >= 1.2f && !hasLoggedChaseStall)
            {
                hasLoggedChaseStall = true;
                Debug.LogWarning(
                    $"[ThatThing] Chase stall detected: dist={distanceToPlayer:F2}m, isOnNavMesh={agent.isOnNavMesh}, " +
                    $"hasPath={agent.hasPath}, pathStatus={agent.pathStatus}, remainingDist={agent.remainingDistance:F2}, " +
                    $"agentRadius={agent.radius:F3}, lossyScale={transform.lossyScale}");
            }
        }

        private void ReactivateAgentOnNavMesh()
        {
            if (agent == null)
                return;

            Vector3 currentPos = transform.position;
            if (NavMesh.SamplePosition(currentPos, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
            {
                currentPos = navHit.position;
            }

            agent.enabled = true;
            if (agent.isOnNavMesh)
            {
                agent.Warp(currentPos);
            }
            else
            {
                transform.position = currentPos;
            }

            agent.isStopped = false;
            ApplySpeedOverride();
        }

        private Vector3 ResolveNavigablePlayerPosition()
        {
            Vector3 rawTarget = playerTransform.position;
            int areaMask = agent != null ? agent.areaMask : NavMesh.AllAreas;

            if (NavMesh.SamplePosition(rawTarget, out NavMeshHit closeHit, 2.0f, areaMask))
                return closeHit.position;

            // Wider fallback keeps pursuit moving when the player stands near furniture or door thresholds.
            if (NavMesh.SamplePosition(rawTarget, out NavMeshHit wideHit, 5.0f, areaMask))
                return wideHit.position;

            return rawTarget;
        }

        private void ResetChaseNavigationState()
        {
            nextChaseRepathTime = 0f;
            chaseStallTimer = 0f;
            hasLoggedChaseStall = false;
            ResetSmartPatrolState();
        }

        private void FacePlayerHorizontally()
        {
            if (playerTransform == null)
                return;

            Vector3 lookDirection = playerTransform.position - transform.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(lookDirection);
            }
        }

        private void RotateTowardsPlayerHorizontally(float turnSpeed)
        {
            if (playerTransform == null)
                return;

            Vector3 lookDirection = playerTransform.position - transform.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * turnSpeed);
            }
        }

        /// <summary>
        /// Toggles both GameObject active state and child Renderer visibility on old2DModel
        /// because TheThing.prefab ships with MeshRenderer disabled by default.
        /// </summary>
        private void Set2DModelVisible(bool visible)
        {
            if (old2DModel == null)
                return;

            old2DModel.SetActive(visible);

            Renderer[] renderers = old2DModel.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].enabled = visible;
                }
            }
        }

        private IEnumerator KillJumpscareSequence()
        {
            if (IsPlayerUntargetable() || currentState == EnemyState.Stun || currentState == EnemyState.Dead)
            {
                activeAttackCoroutine = null;
                yield break;
            }

            Debug.Log("[ThatThing] Player in melee range! Performing free-camera melee strike.");

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            FacePlayerHorizontally();
            Sync3DAnimatorReference();

            if (animator != null && animator.isActiveAndEnabled)
            {
                if (HasAnimatorParameter(animator, ThatThingAnimAttackHash, AnimatorControllerParameterType.Trigger))
                {
                    animator.ResetTrigger(ThatThingAnimAttackHash);
                    animator.SetTrigger(ThatThingAnimAttackHash);
                }
                else
                {
                    animator.CrossFadeInFixedTime(jumpAttackAnimState, 0.08f, 0, 0f);
                }
            }

            PlayOneShotSFX(killVoiceClip);

            float animDuration = ResolveMeleeAttackDuration();
            float impactDelay = Mathf.Clamp(attackImpactDelay, 0.05f, animDuration);

            yield return new WaitForSeconds(impactDelay);

            TryDealMeleeStrikeDamage();

            float remainingRecovery = Mathf.Max(0.15f, animDuration - impactDelay);
            yield return new WaitForSeconds(remainingRecovery);

            activeAttackCoroutine = null;

            // If this strike killed the player, halt chase effects cleanly while the Game Over screen is shown.
            if (IsPlayerDead())
            {
                StopChaseAudio();
                RestoreMapLights();
                IgnorePlayerCollision(false);
                TransitionToPhase(ThatThingPhase.Hidden);
                yield break;
            }

            if (IsPlayerSealedInExitElevator)
            {
                IgnorePlayerCollision(false);
                yield break;
            }

            // Resume chasing immediately after the melee swing if not dead or stunned.
            if (currentState != EnemyState.Dead && currentState != EnemyState.Stun && !isHandlingDeath)
            {
                attackCooldownTimer = attackCooldown;

                if (animator != null && animator.isActiveAndEnabled)
                {
                    animator.CrossFadeInFixedTime(runAnimState, 0.12f, 0);
                }

                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    ApplySpeedOverride();
                }
                else
                {
                    ReactivateAgentOnNavMesh();
                }

                IgnorePlayerCollision(true);
                ResetChaseNavigationState();
                ChangeState(EnemyState.Chasing);
                TransitionToPhase(ThatThingPhase.ActiveChase);
            }
        }

        private float ResolveMeleeAttackDuration()
        {
            const float fallbackDuration = 1.15f;
            if (animator == null || animator.runtimeAnimatorController == null)
                return fallbackDuration;

            float effectiveSpeed = Mathf.Max(0.01f, Mathf.Abs(animator.speed));
            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip != null && string.Equals(clip.name, jumpAttackAnimState, StringComparison.OrdinalIgnoreCase))
                {
                    return Mathf.Clamp(clip.length / effectiveSpeed, 0.55f, 1.85f);
                }
            }

            return fallbackDuration;
        }

        private void TryDealMeleeStrikeDamage()
        {
            if (IsPlayerUntargetable() || playerTransform == null)
                return;

            if (currentState == EnemyState.Stun || currentState == EnemyState.Dead || isHandlingDeath)
                return;

            float horizontalDistance = GetHorizontalDistance(transform.position, playerTransform.position);
            if (horizontalDistance > killDistance + attackReachGrace)
                return;

            LayerMask losMask = ResolveSolidObstacleMask();
            Vector3 origin = transform.position + Vector3.up * 1.4f;
            Vector3 target = playerTransform.position + Vector3.up * 1.4f;
            if (!HasBidirectionalLineOfSight(origin, target, losMask, transform, playerTransform))
                return;

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.PlayDamageShake();
            }

            if (damageDealer != null)
            {
                damageDealer.DealDamageTo(playerTransform.gameObject);
            }
            else
            {
                HealthComponent playerHealth = playerTransform.GetComponentInParent<HealthComponent>();
                if (playerHealth != null)
                {
                    playerHealth.TakeDamage(35f, gameObject);
                }
                else
                {
                    playerTransform.SendMessage("TakeDamage", 35f, SendMessageOptions.DontRequireReceiver);
                }
            }

            if (!IsPlayerDead() && !IsPlayerUntargetable())
            {
                ApplyPlayerKnockback();
            }
        }

        private void ApplyPlayerKnockback()
        {
            if (!enablePlayerKnockback || playerKnockbackSpeed <= 0f || playerTransform == null)
                return;

            Vector3 knockbackDirection = ResolvePlayerKnockbackDirection();

            CharacterController playerController =
                playerTransform.GetComponent<CharacterController>() ??
                playerTransform.GetComponentInParent<CharacterController>();

            if (playerController != null && playerController.enabled)
            {
                StopActivePlayerKnockback();
                activePlayerKnockbackCoroutine = StartCoroutine(
                    DrivePlayerCharacterControllerKnockback(playerController, knockbackDirection));
                return;
            }

            Rigidbody playerBody =
                playerTransform.GetComponent<Rigidbody>() ??
                playerTransform.GetComponentInParent<Rigidbody>();

            if (playerBody != null && !playerBody.isKinematic)
            {
                Vector3 impulse = (knockbackDirection * playerKnockbackSpeed) + (Vector3.up * playerKnockbackUpwardSpeed);
                playerBody.AddForce(impulse, ForceMode.Impulse);
            }
        }

        private Vector3 ResolvePlayerKnockbackDirection()
        {
            Vector3 awayFromBoss = playerTransform.position - transform.position;
            awayFromBoss.y = 0f;
            if (awayFromBoss.sqrMagnitude > 0.0001f)
                return awayFromBoss.normalized;

            Vector3 bossForward = transform.forward;
            bossForward.y = 0f;
            return bossForward.sqrMagnitude > 0.0001f ? bossForward.normalized : Vector3.forward;
        }

        private IEnumerator DrivePlayerCharacterControllerKnockback(
            CharacterController playerController,
            Vector3 horizontalDirection)
        {
            float duration = Mathf.Max(0.05f, playerKnockbackDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (playerController == null || !playerController.enabled || IsPlayerDead() || IsPlayerUntargetable())
                    break;

                float progress = Mathf.Clamp01(elapsed / duration);
                float horizontalDecay = (1f - progress) * (1f - progress);
                Vector3 velocity = horizontalDirection * (playerKnockbackSpeed * horizontalDecay);

                // Apply a short upward hop during the first half of the arc; PlayerMovementController gravity pulls the player back down.
                if (playerKnockbackUpwardSpeed > 0f && progress < 0.5f)
                {
                    float liftDecay = 1f - (progress * 2f);
                    velocity.y = playerKnockbackUpwardSpeed * liftDecay;
                }

                playerController.Move(velocity * Time.deltaTime);

                elapsed += Time.deltaTime;
                yield return null;
            }

            activePlayerKnockbackCoroutine = null;
        }

        private void StopActivePlayerKnockback()
        {
            if (activePlayerKnockbackCoroutine != null)
            {
                StopCoroutine(activePlayerKnockbackCoroutine);
                activePlayerKnockbackCoroutine = null;
            }
        }

        private void ReleaseJumpscareControl()
        {
            if (activeTrackingCoroutine != null)
            {
                StopCoroutine(activeTrackingCoroutine);
                activeTrackingCoroutine = null;
            }

            if (hasActiveJumpscarePose)
            {
                if (TER.PlayerSystems.CameraShakeController.Instance != null)
                {
                    TER.PlayerSystems.CameraShakeController.Instance.RestoreCameraToPlayer();
                }

                if (mainCam != null)
                {
                    mainCam.transform.localRotation = Quaternion.identity;
                }
                if (activeCamPivot != null)
                {
                    Vector3 pivotEuler = activeOriginalPivotLocalRot.eulerAngles;
                    activeCamPivot.localRotation = Quaternion.Euler(pivotEuler.x, pivotEuler.y, 0f);
                }
                if (playerTransform != null)
                {
                    playerTransform.rotation = Quaternion.Euler(0f, activeLockedPlayerRot.eulerAngles.y, 0f);
                }
                activeCamPivot = null;
                hasActiveJumpscarePose = false;
            }

            if (activeDisabledPlayerComponents != null)
            {
                RestorePlayerComponents(activeDisabledPlayerComponents);
                activeDisabledPlayerComponents = null;
            }
        }

        private void AbortActiveJumpscare()
        {
            if (activeAttackCoroutine != null)
            {
                StopCoroutine(activeAttackCoroutine);
                activeAttackCoroutine = null;
            }

            ReleaseJumpscareControl();
        }

        private IEnumerator DeathAndRespawnRoutine()
        {
            yield return WaitForDeathAnimationToComplete();

            HideAllModelsAndColliders();

            if (currentRespawnCount < maxRespawns)
            {
                TransitionToPhase(ThatThingPhase.Respawning);
                Debug.Log($"[ThatThing] Despawned. Respawning in {respawnDelay}s (Respawn {currentRespawnCount + 1}/{maxRespawns}).");

                yield return new WaitForSeconds(respawnDelay);

                currentRespawnCount++;
                RespawnAndResumeChase();
            }
            else
            {
                Debug.Log("[ThatThing] Max respawns reached. Permanently defeated.");
                TransitionToPhase(ThatThingPhase.Hidden);
                base.HandleDeath();
                gameObject.SetActive(false);
            }
        }

        private IEnumerator WaitForDeathAnimationToComplete()
        {
            float minimumDelay = Mathf.Max(0.1f, deathAnimDespawnDelay);

            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                yield return new WaitForSeconds(minimumDelay);
                yield break;
            }

            // Allow one frame for the Animator to evaluate the Die state after model activation.
            yield return null;

            float resolvedClipDuration = ResolveDeathAnimationClipDuration();
            float requiredFallbackDuration = Mathf.Max(minimumDelay, resolvedClipDuration);
            float safetyTimeout = requiredFallbackDuration + 1.5f;
            float elapsed = 0f;

            while (elapsed < safetyTimeout)
            {
                if (animator == null || !animator.isActiveAndEnabled)
                    break;

                AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                bool isPlayingDeathState = stateInfo.IsName(dieAnimState);

                if (isPlayingDeathState && !stateInfo.loop)
                {
                    if (stateInfo.normalizedTime >= 0.99f && elapsed >= minimumDelay)
                        break;
                }
                else if (elapsed >= requiredFallbackDuration)
                {
                    break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (deathFinalPoseHoldDuration > 0f)
            {
                yield return new WaitForSeconds(deathFinalPoseHoldDuration);
            }
        }

        private float ResolveDeathAnimationClipDuration()
        {
            if (animator == null)
                return 0f;

            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
            float effectiveAnimatorSpeed = Mathf.Max(0.01f, Mathf.Abs(animator.speed));

            if (stateInfo.IsName(dieAnimState) && stateInfo.length > 0f)
            {
                float effectiveStateSpeed = Mathf.Max(0.01f, Mathf.Abs(stateInfo.speed));
                return stateInfo.length / (effectiveAnimatorSpeed * effectiveStateSpeed);
            }

            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller == null)
                return 0f;

            AnimationClip[] clips = controller.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip != null && string.Equals(clip.name, dieAnimState, StringComparison.OrdinalIgnoreCase))
                {
                    return clip.length / effectiveAnimatorSpeed;
                }
            }

            return 0f;
        }

        private void Show3DModelForDeathSequence()
        {
            if (blindingEyeLight != null)
            {
                blindingEyeLight.intensity = 0f;
                blindingEyeLight.gameObject.SetActive(false);
            }

            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(true);
        }

        private void StartDeathAnimationFromBeginning()
        {
            if (animator == null)
                return;

            Sync3DAnimatorReference();
            animator.enabled = true;
            if (Mathf.Approximately(animator.speed, 0f))
            {
                animator.speed = 1f;
            }

            SetAnimatorBoolIfPresent(animator, ThatThingAnimIsStunnedHash, false);
            SetAnimatorBoolIfPresent(animator, ThatThingAnimIsDeadHash, true);
            ResetAnimatorTriggerIfPresent(animator, ThatThingAnimGotHitHash);
            ResetAnimatorTriggerIfPresent(animator, ThatThingAnimAttackHash);

            animator.Play(dieAnimState, 0, 0f);
            animator.Update(0f);
        }

        private void Sync3DAnimatorReference()
        {
            if (animator == null && new3DModel != null)
            {
                animator = new3DModel.GetComponentInChildren<Animator>(true);
            }

            if (animator != null)
            {
                enemyAnimator = animator;
                CacheAnimator();
            }
        }

        private void SyncAndPrepare3DAnimatorForChase()
        {
            Sync3DAnimatorReference();
            if (animator == null || !animator.isActiveAndEnabled)
                return;

            SetAnimatorBoolIfPresent(animator, ThatThingAnimIsDeadHash, false);
            SetAnimatorBoolIfPresent(animator, ThatThingAnimIsStunnedHash, false);
            ResetAnimatorTriggerIfPresent(animator, ThatThingAnimDieHash);
            ResetAnimatorTriggerIfPresent(animator, ThatThingAnimGotHitHash);
            ResetAnimatorTriggerIfPresent(animator, ThatThingAnimAttackHash);
            animator.Play(runAnimState, 0, 0f);
        }

        private static bool HasAnimatorParameter(Animator targetAnimator, int nameHash, AnimatorControllerParameterType type)
        {
            if (targetAnimator == null || !targetAnimator.isActiveAndEnabled || targetAnimator.runtimeAnimatorController == null)
                return false;

            AnimatorControllerParameter[] parameters = targetAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == nameHash && parameters[i].type == type)
                    return true;
            }
            return false;
        }

        private static void SetAnimatorBoolIfPresent(Animator targetAnimator, int nameHash, bool value)
        {
            if (HasAnimatorParameter(targetAnimator, nameHash, AnimatorControllerParameterType.Bool))
            {
                targetAnimator.SetBool(nameHash, value);
            }
        }

        private static void ResetAnimatorTriggerIfPresent(Animator targetAnimator, int nameHash)
        {
            if (HasAnimatorParameter(targetAnimator, nameHash, AnimatorControllerParameterType.Trigger))
            {
                targetAnimator.ResetTrigger(nameHash);
            }
        }

        private void HideAllModelsAndColliders()
        {
            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(false);
            SetAllCollidersEnabled(false);
        }

        private void RespawnAndResumeChase()
        {
            if (playerTransform == null) LocatePlayer();
            if (mainCam == null) mainCam = Camera.main;

            // Reset health, clear any leftover stun VFX/state, and prepare AI for chase
            ClearActiveStun();
            ReviveHealthComponent();
            isHandlingDeath = false;

            if (TryGetSpawnPosition(true, out Vector3 spawnPos))
            {
                if (agent != null) agent.enabled = false;
                transform.position = spawnPos;
            }

            if (playerTransform != null)
            {
                Vector3 lookDir = playerTransform.position - transform.position;
                lookDir.y = 0f;
                if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);
            }

            // Re-enable 3D model, colliders, audio, and NavMeshAgent to chase immediately
            SetAllCollidersEnabled(true);
            IgnorePlayerCollision(true);

            Set2DModelVisible(false);
            if (new3DModel != null) new3DModel.SetActive(true);
            SyncAndPrepare3DAnimatorForChase();

            StartChaseAudio();
            CacheMapLights();

            ReactivateAgentOnNavMesh();

            attackCooldownTimer = 0.5f;
            ResetChaseNavigationState();
            ChangeState(EnemyState.Chasing);
            TransitionToPhase(ThatThingPhase.ActiveChase);

            Debug.Log($"[ThatThing] Respawned ({currentRespawnCount}/{maxRespawns}) and resumed chase!");
        }

        #endregion

        #region Mechanics & Utilities

        private bool TryGetSpawnPosition(bool preferSpawnPoint, out Vector3 result)
        {
            if (preferSpawnPoint && TryUseSafeConfiguredSpawnPoint(out result))
                return true;

            if (playerTransform != null)
            {
                // Pass 1: Prefer a consistent distance ahead in clear corridor line of sight so the player actually sees the 2D form.
                if (TrySampleConsistentNavMeshSpot(requireLineOfSight: true, initialSpawnMinAngle, initialSpawnMaxAngle, out result))
                    return true;

                // Pass 2: If the player is facing a dead-end wall, fall back to a wider forward cone while preserving safe distance bounds.
                if (TrySampleConsistentNavMeshSpot(requireLineOfSight: false, 15f, 75f, out result))
                    return true;

                // Pass 3: Full 360-degree distance-validated fallback for tight rooms.
                if (TrySampleConsistentNavMeshSpot(requireLineOfSight: false, 0f, 180f, out result))
                    return true;
            }

            if (spawnPoint != null)
            {
                result = NavMesh.SamplePosition(spawnPoint.position, out NavMeshHit fallbackHit, 4f, NavMesh.AllAreas)
                    ? fallbackHit.position
                    : spawnPoint.position;
                return true;
            }

            result = transform.position;
            return false;
        }

        private bool TryUseSafeConfiguredSpawnPoint(out Vector3 resolvedPoint)
        {
            resolvedPoint = default;
            if (spawnPoint == null)
                return false;

            Vector3 candidate = NavMesh.SamplePosition(spawnPoint.position, out NavMeshHit hit, 4f, NavMesh.AllAreas)
                ? hit.position
                : spawnPoint.position;

            if (playerTransform != null)
            {
                float horizontalDistance = GetHorizontalDistance(playerTransform.position, candidate);
                if (horizontalDistance < minRespawnSafeDistance)
                    return false;
            }

            resolvedPoint = candidate;
            return true;
        }

        private bool TrySampleConsistentNavMeshSpot(
            bool requireLineOfSight,
            float minConeAngle,
            float maxConeAngle,
            out Vector3 resolvedPoint)
        {
            resolvedPoint = default;
            float minDist = Mathf.Min(initialSpawnMinDistance, initialSpawnMaxDistance);
            float maxDist = Mathf.Max(initialSpawnMinDistance, initialSpawnMaxDistance);
            Vector3 playerForwardFlat = playerTransform.forward;
            playerForwardFlat.y = 0f;
            if (playerForwardFlat.sqrMagnitude < 0.001f) playerForwardFlat = Vector3.forward;
            playerForwardFlat.Normalize();

            LayerMask solidMask = ResolveSolidObstacleMask();
            Vector3 playerEyeOrigin = mainCam != null
                ? mainCam.transform.position
                : playerTransform.position + Vector3.up * 1.5f;

            for (int attempt = 0; attempt < spawnSearchAttempts; attempt++)
            {
                float signedAngle = UnityEngine.Random.Range(minConeAngle, maxConeAngle);
                if (UnityEngine.Random.value > 0.5f) signedAngle = -signedAngle;

                float desiredDistance = UnityEngine.Random.Range(minDist, maxDist);
                Vector3 candidateDir = Quaternion.Euler(0f, signedAngle, 0f) * playerForwardFlat;
                Vector3 rawCandidate = playerTransform.position + candidateDir * desiredDistance;

                // Use a tight NavMesh sample radius (3.5m) so sampling never snaps right into the player's face or across rooms.
                if (!NavMesh.SamplePosition(rawCandidate, out NavMeshHit navHit, 3.5f, NavMesh.AllAreas))
                    continue;

                if (!IsSpawnCandidateWithinValidBounds(navHit.position, minDist, maxDist))
                    continue;

                if (!IsReachableFromPlayer(navHit.position))
                    continue;

                if (requireLineOfSight)
                {
                    Vector3 entitySightPoint = navHit.position + Vector3.up * 1.4f;
                    if (!HasBidirectionalLineOfSight(playerEyeOrigin, entitySightPoint, solidMask, transform, playerTransform))
                        continue;
                }

                resolvedPoint = navHit.position;
                return true;
            }

            return false;
        }

        private bool IsSpawnCandidateWithinValidBounds(Vector3 candidatePos, float minDist, float maxDist)
        {
            float horizontalDist = GetHorizontalDistance(playerTransform.position, candidatePos);
            if (horizontalDist < minDist || horizontalDist > maxDist)
                return false;

            float verticalDelta = Mathf.Abs(candidatePos.y - playerTransform.position.y);
            return verticalDelta <= 2.5f;
        }

        private bool IsReachableFromPlayer(Vector3 candidatePos)
        {
            if (spawnValidationPath == null) spawnValidationPath = new NavMeshPath();

            Vector3 startOnNavMesh = NavMesh.SamplePosition(playerTransform.position, out NavMeshHit playerNavHit, 3f, NavMesh.AllAreas)
                ? playerNavHit.position
                : playerTransform.position;

            return NavMesh.CalculatePath(startOnNavMesh, candidatePos, NavMesh.AllAreas, spawnValidationPath) &&
                   spawnValidationPath.status == NavMeshPathStatus.PathComplete;
        }

        private static float GetHorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void ReviveHealthComponent()
        {
            HealthComponent health = GetComponent<HealthComponent>();
            if (health == null) health = GetComponentInChildren<HealthComponent>(true);
            if (health == null) return;

            Type type = health.GetType();
            MethodInfo resetMethod = type.GetMethod("ResetHealth") ?? type.GetMethod("Revive") ?? type.GetMethod("RestoreFullHealth");
            if (resetMethod != null && resetMethod.GetParameters().Length == 0)
            {
                resetMethod.Invoke(health, null);
                return;
            }

            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            float maxHp = 100f;
            FieldInfo maxHpField = type.GetField("maxHealth", flags) ?? type.GetField("_maxHealth", flags) ?? type.GetField("MaxHealth", flags);
            if (maxHpField != null && maxHpField.FieldType == typeof(float))
            {
                maxHp = (float)maxHpField.GetValue(health);
            }

            FieldInfo curHpField = type.GetField("currentHealth", flags) ?? type.GetField("_currentHealth", flags) ?? type.GetField("<CurrentHealth>k__BackingField", flags);
            if (curHpField != null && curHpField.FieldType == typeof(float))
            {
                curHpField.SetValue(health, maxHp);
            }

            FieldInfo isDeadField = type.GetField("isDead", flags) ?? type.GetField("_isDead", flags) ?? type.GetField("<IsDead>k__BackingField", flags);
            if (isDeadField != null && isDeadField.FieldType == typeof(bool))
            {
                isDeadField.SetValue(health, false);
            }
        }

        private void SetAllCollidersEnabled(bool enabledState)
        {
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
            {
                if (col != null) col.enabled = enabledState;
            }
        }

        private void StartChaseAudio()
        {
            PlayOneShotSFX(runVoiceClip);
            if (chaseMusicSource != null && chaseMusicClip != null)
            {
                chaseMusicSource.clip = chaseMusicClip;
                chaseMusicSource.loop = true;
                chaseMusicSource.Play();
            }

            if (screamLoopSource != null && screamLoopClip != null)
            {
                screamLoopSource.clip = screamLoopClip;
                screamLoopSource.loop = true;
                screamLoopSource.Play();
            }
        }

        private void ApplySpeedOverride()
        {
            moveSpeed = chaseMoveSpeed;
            acceleration = chaseAcceleration;
            if (agent != null)
            {
                agent.speed = chaseMoveSpeed;
                agent.acceleration = chaseAcceleration;
                agent.stoppingDistance = 0f;
                agent.autoBraking = false;
                ApplyAgentScaleCompensation();
            }
        }

        /// <summary>
        /// Compensates NavMeshAgent radius and height for ThatThing's non-uniform root Transform scale
        /// (e.g., 3.88 on X) so Detour crowd avoidance never inflates its world radius to ~2m and wedge it in corridors.
        /// </summary>
        private void ApplyAgentScaleCompensation()
        {
            Vector3 worldScale = transform.lossyScale;
            float maxHorizontalScale = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(worldScale.x), Mathf.Abs(worldScale.z)));
            float verticalScale = Mathf.Max(0.01f, Mathf.Abs(worldScale.y));

            agent.radius = 0.35f / maxHorizontalScale;
            agent.height = 1.8f / verticalScale;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        }

        private void IgnorePlayerCollision(bool ignore)
        {
            if (playerTransform == null) return;

            Collider[] enemyColliders = GetComponentsInChildren<Collider>(true);
            Collider[] playerColliders = playerTransform.GetComponentsInChildren<Collider>(true);

            foreach (Collider eCol in enemyColliders)
            {
                if (eCol == null || eCol.isTrigger) continue;
                foreach (Collider pCol in playerColliders)
                {
                    if (pCol == null || pCol.isTrigger) continue;
                    Physics.IgnoreCollision(eCol, pCol, ignore);
                }
            }
        }

        private List<Component> FreezePlayerCompletely()
        {
            List<Component> toggledList = new List<Component>();
            if (playerTransform == null) return toggledList;

            Rigidbody playerRb = playerTransform.GetComponent<Rigidbody>();
            if (playerRb != null && !playerRb.isKinematic)
            {
                playerRb.linearVelocity = Vector3.zero;
                playerRb.angularVelocity = Vector3.zero;
            }

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null && cc.enabled)
            {
                cc.enabled = false;
                toggledList.Add(cc);
            }

            MonoBehaviour[] scripts = playerTransform.GetComponentsInChildren<MonoBehaviour>();
            foreach (MonoBehaviour mb in scripts)
            {
                if (mb == null || !mb.enabled) continue;

                string typeName = mb.GetType().Name;
                if (typeName.Contains("Health") || typeName.Contains("CameraShake") || typeName.Contains("HUD") || typeName.Contains("UI") || typeName.Contains("Inventory"))
                    continue;

                if (typeName.Contains("Move") || typeName.Contains("Controller") || typeName.Contains("Player") || typeName.Contains("Look") || typeName.Contains("Cam") || typeName.Contains("Input") || typeName.Contains("Footstep"))
                {
                    mb.enabled = false;
                    toggledList.Add(mb);
                }
            }

            return toggledList;
        }

        private void RestorePlayerComponents(List<Component> disabledList)
        {
            if (disabledList == null) return;
            foreach (Component c in disabledList)
            {
                if (c == null) continue;
                if (c is Behaviour b) b.enabled = true;
                else if (c is Collider col) col.enabled = true;
            }
        }

        private Transform FindTaggedTargetInHierarchy(Transform current, string targetTag)
        {
            Transform t = current;
            while (t != null)
            {
                if (t.CompareTag(targetTag)) return t;
                t = t.parent;
            }
            return null;
        }

        private void ProcessObjectKnockback()
        {
            if (knockbackSFXTimer > 0f) knockbackSFXTimer -= Time.deltaTime;
            if (Time.time < nextKnockbackScanTime) return;
            nextKnockbackScanTime = Time.time + 0.08f;

            int hitCount = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up * 0.8f,
                knockbackRadius,
                knockbackOverlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);
            bool hitAnyObject = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = knockbackOverlapBuffer[i];
                if (col == null) continue;

                Transform taggedTarget = FindTaggedTargetInHierarchy(col.transform, knockbackTag);
                if (taggedTarget == null) continue;

                Rigidbody existingRb = col.attachedRigidbody != null ? col.attachedRigidbody : taggedTarget.GetComponent<Rigidbody>();
                if (existingRb != null && existingRb.GetComponent("ThrownItemImpact") != null && existingRb.linearVelocity.sqrMagnitude > 0.25f)
                {
                    continue;
                }

                int id = taggedTarget.gameObject.GetInstanceID();
                if (knockedObjectsCooldown.TryGetValue(id, out float lastHitTime) && Time.time - lastHitTime < 1.0f)
                {
                    continue;
                }

                foreach (MeshCollider mc in taggedTarget.GetComponentsInChildren<MeshCollider>())
                {
                    if (!mc.convex) mc.convex = true;
                }

                Rigidbody rb = existingRb;
                if (rb == null)
                {
                    rb = taggedTarget.gameObject.AddComponent<Rigidbody>();
                    rb.mass = 1.5f;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;
                }
                else if (rb.isKinematic)
                {
                    rb.isKinematic = false;
                }

                knockedObjectsCooldown[id] = Time.time;
                taggedTarget.gameObject.isStatic = false;

                Vector3 flingDir = (taggedTarget.position - transform.position);
                flingDir.y = 0f;
                if (flingDir.sqrMagnitude < 0.01f) flingDir = transform.forward;
                flingDir.Normalize();

                Vector3 finalForce = (flingDir * knockbackForce) + (Vector3.up * knockbackUpwardModifier);
                rb.AddForce(finalForce, ForceMode.Impulse);
                rb.AddTorque(UnityEngine.Random.insideUnitSphere * knockbackForce, ForceMode.Impulse);

                hitAnyObject = true;
            }

            if (hitAnyObject && knockbackSFXTimer <= 0f && knockbackClips != null && knockbackClips.Length > 0)
            {
                AudioClip randomClip = knockbackClips[UnityEngine.Random.Range(0, knockbackClips.Length)];
                PlayOneShotSFX(randomClip);
                knockbackSFXTimer = 0.25f;
            }
        }

        private IEnumerator TrackBoneWithCamera(Transform targetBone, Vector3 pinnedPlayerPos, float trackingSpeed)
        {
            if (mainCam == null || playerTransform == null) yield break;

            while (true)
            {
                playerTransform.position = pinnedPlayerPos;

                Vector3 directionToFace = (targetBone.position - mainCam.transform.position).normalized;
                if (directionToFace != Vector3.zero)
                {
                    Quaternion targetRot = Quaternion.LookRotation(directionToFace, Vector3.up);
                    Quaternion slerped = Quaternion.Slerp(mainCam.transform.rotation, targetRot, Time.deltaTime * trackingSpeed);

                    Vector3 euler = slerped.eulerAngles;
                    mainCam.transform.rotation = Quaternion.Euler(euler.x, euler.y, 0f);
                }

                yield return null;
            }
        }

        private bool CheckDirectCrosshairStare()
        {
            if (mainCam == null) mainCam = Camera.main;
            if (mainCam == null) return false;

            Vector3 bodyTargetPos = ResolveEntityVisualCenter();
            Vector3 cameraPos = mainCam.transform.position;

            if (!IsWithinStareTriggerRange(cameraPos, bodyTargetPos))
                return false;

            if (!IsTargetCenteredInPlayerView(cameraPos, bodyTargetPos))
                return false;

            return HasClearSightToEntityBodyAndLight(cameraPos, bodyTargetPos);
        }

        private Vector3 ResolveEntityVisualCenter()
        {
            Collider col = old2DModel != null
                ? old2DModel.GetComponentInChildren<Collider>()
                : GetComponentInChildren<Collider>();
            return col != null ? col.bounds.center : transform.position + Vector3.up * 1.2f;
        }

        private bool IsWithinStareTriggerRange(Vector3 cameraPos, Vector3 targetPos)
        {
            float maxDist = Mathf.Max(5f, maxStareTriggerDistance);
            return (targetPos - cameraPos).sqrMagnitude <= maxDist * maxDist;
        }

        private bool IsTargetCenteredInPlayerView(Vector3 cameraPos, Vector3 targetPos)
        {
            Vector3 viewportPoint = mainCam.WorldToViewportPoint(targetPos);
            if (viewportPoint.z <= 0f ||
                viewportPoint.x < 0f || viewportPoint.x > 1f ||
                viewportPoint.y < 0f || viewportPoint.y > 1f)
            {
                return false;
            }

            Vector3 dirToEntity = (targetPos - cameraPos).normalized;
            return Vector3.Dot(mainCam.transform.forward, dirToEntity) >= stareDotThreshold;
        }

        private bool HasClearSightToEntityBodyAndLight(Vector3 cameraPos, Vector3 bodyTargetPos)
        {
            LayerMask solidObstacleMask = ResolveSolidObstacleMask();
            Transform playerRoot = playerTransform != null ? playerTransform : mainCam.transform;

            if (!HasBidirectionalLineOfSight(cameraPos, bodyTargetPos, solidObstacleMask, transform, playerRoot))
                return false;

            if (blindingEyeLight != null)
            {
                Vector3 lightPos = blindingEyeLight.transform.position;
                if (!HasBidirectionalLineOfSight(cameraPos, lightPos, solidObstacleMask, transform, playerRoot))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Builds a complete solid-geometry LayerMask so walls, pillars, doors, wardrobes, and environment
        /// meshes on Default/Environment/Ground always block line of sight even when obstacleMask is left empty.
        /// </summary>
        private LayerMask ResolveSolidObstacleMask()
        {
            int defaultSolidLayers = LayerMask.GetMask("Default", "Wall", "Environment", "Ground", "Door", "Wardrobes");
            return obstacleMask.value | defaultSolidLayers;
        }

        private void PlayOneShotSFX(AudioClip clip)
        {
            if (clip != null && mainAudioSource != null)
            {
                mainAudioSource.PlayOneShot(clip);
            }
        }

        /// <summary>
        /// Plays the death clip on an independent temporary AudioSource cloned from mainAudioSource
        /// so disabling or despawning ThatThing on permanent defeat never cuts off the audio mid-clip.
        /// </summary>
        private void PlayDetachedDeathAudio(AudioClip clip)
        {
            if (clip == null)
                return;

            GameObject detachedAudioObject = new GameObject("DetachedDeathAudio_" + clip.name);
            detachedAudioObject.transform.position = transform.position;

            AudioSource detachedSource = detachedAudioObject.AddComponent<AudioSource>();
            CopyAudioSourceSettings(mainAudioSource, detachedSource);
            detachedSource.playOnAwake = false;
            detachedSource.loop = false;
            detachedSource.clip = clip;

            AudioManager.RegisterManagedSource(detachedSource, AudioType.SFX, initialMainAudioVolume);
            detachedSource.Play();

            float pitchScale = Mathf.Max(0.01f, Mathf.Abs(detachedSource.pitch));
            float playbackDuration = (clip.length / pitchScale) + 0.15f;
            Destroy(detachedAudioObject, playbackDuration);
        }

        private static void CopyAudioSourceSettings(AudioSource templateSource, AudioSource targetSource)
        {
            if (templateSource == null || targetSource == null)
                return;

            targetSource.outputAudioMixerGroup = templateSource.outputAudioMixerGroup;
            targetSource.priority = templateSource.priority;
            targetSource.pitch = templateSource.pitch;
            targetSource.panStereo = templateSource.panStereo;
            targetSource.spatialBlend = templateSource.spatialBlend;
            targetSource.reverbZoneMix = templateSource.reverbZoneMix;
            targetSource.dopplerLevel = templateSource.dopplerLevel;
            targetSource.spread = templateSource.spread;
            targetSource.rolloffMode = templateSource.rolloffMode;
            targetSource.minDistance = templateSource.minDistance;
            targetSource.maxDistance = templateSource.maxDistance;
        }

        private void StopChaseAudio()
        {
            if (chaseMusicSource != null) chaseMusicSource.Stop();
            if (screamLoopSource != null) screamLoopSource.Stop();
        }

        private void TransitionToPhase(ThatThingPhase newPhase)
        {
            currentPhase = newPhase;
        }

        #endregion

        #region Lighting Effects (Flicker)

        private void CacheMapLights()
        {
            allMapLights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            originalLightIntensities.Clear();
            originalEmissions.Clear();

            foreach (Light l in allMapLights)
            {
                if (((1 << l.gameObject.layer) & lightLayer) != 0)
                {
                    originalLightIntensities[l] = l.intensity;

                    Renderer[] renderers = l.GetComponentsInParent<Renderer>();
                    foreach (Renderer r in renderers)
                    {
                        if (!originalEmissions.ContainsKey(r))
                        {
                            if (r.material.HasProperty("_EmissiveColor"))
                                originalEmissions[r] = r.material.GetColor("_EmissiveColor");
                            else
                                originalEmissions[r] = Color.black;
                        }
                    }
                }
            }
        }

        private void FlickerMapLights()
        {
            if (allMapLights == null) return;

            float noise = Mathf.PerlinNoise(Time.time * lightFlickerSpeed, 0f);
            float multiplier = Mathf.Lerp(0.1f, 1.0f, noise);

            foreach (var kvp in originalLightIntensities)
            {
                Light l = kvp.Key;
                if (l != null) l.intensity = kvp.Value * multiplier;
            }

            foreach (var kvp in originalEmissions)
            {
                Renderer r = kvp.Key;
                if (r != null)
                {
                    r.GetPropertyBlock(propBlock);
                    propBlock.SetColor("_EmissiveColor", kvp.Value * multiplier);
                    r.SetPropertyBlock(propBlock);
                }
            }
        }

        private void RestoreMapLights()
        {
            foreach (var kvp in originalLightIntensities)
            {
                if (kvp.Key != null) kvp.Key.intensity = kvp.Value;
            }

            foreach (var kvp in originalEmissions)
            {
                Renderer r = kvp.Key;
                if (r != null)
                {
                    r.GetPropertyBlock(propBlock);
                    propBlock.SetColor("_EmissiveColor", kvp.Value);
                    r.SetPropertyBlock(propBlock);
                }
            }
        }

        #endregion

        #region EnemyBase Overrides

        /// <summary>
        /// Applies stun only while the 3D form is active (chasing or mid-attack),
        /// aborting any in-progress melee swing cleanly and triggering both Stunned animation and stun stars VFX.
        /// </summary>
        public override void ApplyStun(float duration)
        {
            if (!IsServerOrOffline) return;
            if (isHandlingDeath || currentState == EnemyState.Dead || (healthComponent != null && healthComponent.IsDead))
                return;

            bool canBeStunnedInCurrentPhase =
                currentPhase == ThatThingPhase.ActiveChase ||
                currentPhase == ThatThingPhase.Jumpscaring;

            if (!canBeStunnedInCurrentPhase)
                return;

            if (currentPhase == ThatThingPhase.Jumpscaring || activeAttackCoroutine != null)
            {
                AbortActiveJumpscare();
                TransitionToPhase(ThatThingPhase.ActiveChase);
            }

            Sync3DAnimatorReference();
            base.ApplyStun(duration);
        }

        protected override void OnPlayerSealedInExitElevator()
        {
            base.OnPlayerSealedInExitElevator();

            bool wasJumpscaring = currentPhase == ThatThingPhase.Jumpscaring || activeAttackCoroutine != null;
            AbortActiveJumpscare();
            StopActivePlayerKnockback();
            IgnorePlayerCollision(false);

            if (wasJumpscaring)
            {
                TransitionToPhase(ThatThingPhase.ActiveChase);
            }
        }

        protected override void HandleDeath()
        {
            if (isHandlingDeath || currentState == EnemyState.Dead) return;
            isHandlingDeath = true;

            Debug.Log($"[ThatThing] Defeated! Executing Death Logic (Respawns used: {currentRespawnCount}/{maxRespawns}).");

            // Cancel any active stun routine/VFX, transformation zoom, or jumpscare before entering Dead state
            ClearActiveStun();
            AbortActiveTransformationIfRunning();
            AbortActiveJumpscare();

            IgnorePlayerCollision(false);
            SetAllCollidersEnabled(false);

            if (agent != null)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }

            StopChaseAudio();
            RestoreMapLights();

            // Activate the 3D model before starting the Die state so the Animator is enabled on frame 0.
            Show3DModelForDeathSequence();
            StartDeathAnimationFromBeginning();
            PlayDetachedDeathAudio(deathClip);

            ChangeState(EnemyState.Dead);
            StartCoroutine(DeathAndRespawnRoutine());
        }

        #endregion
    }
}