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

        [Tooltip("Seconds to wait for the Die animation to play before hiding the body and colliders.")]
        public float deathAnimDespawnDelay = 2.5f;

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

        [Tooltip("Horizontal (XZ) distance to trigger the attack sequence.")]
        public float killDistance = 1.2f;

        [Tooltip("Distance in front of player to place the monster during the JumpAttack animation.")]
        public float jumpscarePlacementDistance = 1.4f;

        [Tooltip("Brief cooldown after hitting the player before it can trigger JumpAttack again.")]
        public float attackCooldown = 1.5f;

        [Header("OOP Integrations")]
        public DamageDealer damageDealer;
        public MonoBehaviour cameraShaker;
        public string shakeMethodName = "StartShake";

        [Header("Phase 2: Object Knockback")]
        public string knockbackTag = "Things";
        public float knockbackRadius = 3.5f;
        public float knockbackForce = 22f;
        public float knockbackUpwardModifier = 2.5f;

        [Header("Map Interaction")]
        public LayerMask obstacleMask;
        public LayerMask lightLayer;
        public float lightFlickerSpeed = 10f;

        private ThatThingPhase currentPhase = ThatThingPhase.Hidden;
        private Camera mainCam;
        private float originalFOV;
        private float dormantGraceTimer = 0f;
        private float attackCooldownTimer = 0f;
        private int currentRespawnCount = 0;
        private bool isHandlingDeath = false;

        private Coroutine activeAttackCoroutine;
        private Coroutine activeTrackingCoroutine;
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

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
            if (mainCam != null) originalFOV = mainCam.fieldOfView;

            if (mainAudioSource == null) mainAudioSource = GetComponent<AudioSource>();
            AudioManager.RegisterManagedSource(mainAudioSource, AudioType.SFX);
            AudioManager.RegisterManagedSource(chaseMusicSource, AudioType.BGM);
            AudioManager.RegisterManagedSource(screamLoopSource, AudioType.SFX);

            if (damageDealer == null) damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer == null) damageDealer = GetComponentInParent<DamageDealer>();

            propBlock = new MaterialPropertyBlock();

            if (old2DModel != null) old2DModel.SetActive(false);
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
                case ThatThingPhase.Transforming:
                case ThatThingPhase.Jumpscaring:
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

                if (old2DModel != null) old2DModel.SetActive(true);
                if (new3DModel != null) new3DModel.SetActive(false);

                PlayOneShotSFX(spawnClip);

                dormantGraceTimer = 1.0f;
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
            activeAttackCoroutine = null;
            activeTrackingCoroutine = null;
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

            if (old2DModel != null) old2DModel.SetActive(false);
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
            knockedObjectsCooldown.Clear();

            ChangeState(EnemyState.Idle);
            TransitionToPhase(ThatThingPhase.Hidden);
        }

        #region Phase Behaviors

        private void ProcessDormantStare()
        {
            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            if (dormantGraceTimer > 0f)
            {
                dormantGraceTimer -= Time.deltaTime;
                return;
            }

            if (CheckDirectCrosshairStare())
            {
                TransitionToPhase(ThatThingPhase.Transforming);
                StartCoroutine(TransformationSequence());
            }
        }

        private IEnumerator TransformationSequence()
        {
            Debug.Log("[ThatThing] Transformation Sequence Started.");

            Coroutine zoomRoutine = StartCoroutine(ZoomCamera(zoomFOV, zoomSpeed));

            if (blindingEyeLight != null)
            {
                blindingEyeLight.gameObject.SetActive(true);
                float t = 0f;
                while (t < preCrackHoldTime)
                {
                    t += Time.deltaTime;
                    blindingEyeLight.intensity = Mathf.Lerp(0f, maxBlindingIntensity, t / preCrackHoldTime);
                    yield return null;
                }
                blindingEyeLight.intensity = maxBlindingIntensity;
            }
            else
            {
                yield return new WaitForSeconds(preCrackHoldTime);
            }

            PlayOneShotSFX(transformationCrackClip);

            if (old2DModel != null) old2DModel.SetActive(false);
            if (blindingEyeLight != null) blindingEyeLight.gameObject.SetActive(false);

            if (new3DModel != null) new3DModel.SetActive(true);
            if (animator != null) animator.Play(runAnimState);

            IgnorePlayerCollision(true);
            StartChaseAudio();
            CacheMapLights();

            if (zoomRoutine != null) StopCoroutine(zoomRoutine);
            yield return StartCoroutine(ZoomCamera(originalFOV, zoomSpeed * 2f));

            if (agent != null)
            {
                agent.enabled = true;
                agent.isStopped = false;
                ApplySpeedOverride();
            }

            ChangeState(EnemyState.Chasing);
            TransitionToPhase(ThatThingPhase.ActiveChase);
        }

        private void ProcessActiveChase()
        {
            if (agent == null || !agent.isOnNavMesh) return;

            agent.speed = chaseMoveSpeed;
            agent.acceleration = chaseAcceleration;
            agent.stoppingDistance = 0f;

            agent.SetDestination(playerTransform.position);
            FlickerMapLights();
            ProcessObjectKnockback();

            if (attackCooldownTimer > 0f) return;

            Vector3 toPlayer = playerTransform.position - transform.position;
            toPlayer.y = 0f;

            if (toPlayer.magnitude <= killDistance)
            {
                // Require unobstructed line of sight so ThatThing cannot jumpscare through closed elevator doors or walls.
                LayerMask losMask = obstacleMask.value != 0
                    ? obstacleMask
                    : LayerMask.GetMask("Wall", "Door", "Wardrobes");
                Vector3 origin = transform.position + Vector3.up * 1.4f;
                Vector3 target = playerTransform.position + Vector3.up * 1.4f;
                if (!HasBidirectionalLineOfSight(origin, target, losMask, transform, playerTransform))
                    return;

                TransitionToPhase(ThatThingPhase.Jumpscaring);
                activeAttackCoroutine = StartCoroutine(KillJumpscareSequence());
            }
        }

        private IEnumerator KillJumpscareSequence()
        {
            if (IsPlayerUntargetable())
            {
                activeAttackCoroutine = null;
                yield break;
            }

            Debug.Log("[ThatThing] Player caught! Initiating 3D JumpAttack (no zoom, continues chasing after).");

            if (agent != null)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }

            Vector3 lockedPlayerPos = playerTransform.position;
            Quaternion lockedPlayerRot = playerTransform.rotation;
            Transform camPivot = mainCam != null ? mainCam.transform.parent : null;
            Quaternion originalPivotLocalRot = camPivot != null ? camPivot.localRotation : Quaternion.identity;

            activeCamPivot = camPivot;
            activeOriginalPivotLocalRot = originalPivotLocalRot;
            activeLockedPlayerRot = lockedPlayerRot;
            hasActiveJumpscarePose = true;

            activeDisabledPlayerComponents = FreezePlayerCompletely();

            Vector3 flatForward = mainCam != null ? mainCam.transform.forward : playerTransform.forward;
            flatForward.y = 0f;
            if (flatForward == Vector3.zero) flatForward = playerTransform.forward;
            flatForward.Normalize();

            Vector3 inFrontPos = lockedPlayerPos + flatForward * jumpscarePlacementDistance;
            if (NavMesh.SamplePosition(inFrontPos, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                transform.position = new Vector3(inFrontPos.x, hit.position.y, inFrontPos.z);
            }
            else
            {
                transform.position = inFrontPos;
            }

            Vector3 lookAtPlayer = lockedPlayerPos - transform.position;
            lookAtPlayer.y = 0;
            if (lookAtPlayer != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookAtPlayer);

            if (animator != null)
            {
                animator.Play(jumpAttackAnimState);
            }

            // Track bone without changing camera FOV (no zoom)
            Transform targetTrackingBone = modelTrackingBone != null ? modelTrackingBone : new3DModel.transform;
            activeTrackingCoroutine = StartCoroutine(TrackBoneWithCamera(targetTrackingBone, lockedPlayerPos, zoomSpeed * 4f));

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.PlayDamageShake();
            }

            PlayOneShotSFX(killVoiceClip);

            float animDuration = 1.5f;
            if (animator != null)
            {
                AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                if (stateInfo.IsName(jumpAttackAnimState) || animator.GetNextAnimatorStateInfo(0).IsName(jumpAttackAnimState))
                {
                    float length = animator.GetCurrentAnimatorClipInfo(0).Length > 0 ? animator.GetCurrentAnimatorClipInfo(0)[0].clip.length : 1.5f;
                    animDuration = length;
                }
            }

            yield return new WaitForSeconds(animDuration);

            // Deal damage only if the player is still targetable (e.g. did not seal an exit elevator).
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

            ReleaseJumpscareControl();
            activeAttackCoroutine = null;

            // If this strike killed the player, halt chase effects cleanly while the Game Over screen is shown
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

            // Do NOT disappear: immediately resume chasing & attacking the player
            if (currentState != EnemyState.Dead && !isHandlingDeath)
            {
                attackCooldownTimer = attackCooldown;

                if (animator != null) animator.Play(runAnimState);
                if (agent != null)
                {
                    agent.enabled = true;
                    agent.isStopped = false;
                    ApplySpeedOverride();
                }

                IgnorePlayerCollision(true);
                ChangeState(EnemyState.Chasing);
                TransitionToPhase(ThatThingPhase.ActiveChase);
            }
        }

        private void ReleaseJumpscareControl()
        {
            if (activeTrackingCoroutine != null)
            {
                StopCoroutine(activeTrackingCoroutine);
                activeTrackingCoroutine = null;
            }

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.RestoreCameraToPlayer();
            }

            if (hasActiveJumpscarePose)
            {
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
            // Let the Die animation play out before despawning
            yield return new WaitForSeconds(deathAnimDespawnDelay);

            // Despawn completely: hide all models and disable all colliders so no junk colliders remain
            if (old2DModel != null) old2DModel.SetActive(false);
            if (new3DModel != null) new3DModel.SetActive(false);
            SetAllCollidersEnabled(false);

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

        private void RespawnAndResumeChase()
        {
            if (playerTransform == null) LocatePlayer();
            if (mainCam == null) mainCam = Camera.main;

            // Reset health and AI state so ThatThing can be damaged and killed again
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

            if (old2DModel != null) old2DModel.SetActive(false);
            if (new3DModel != null) new3DModel.SetActive(true);
            if (animator != null) animator.Play(runAnimState);

            StartChaseAudio();
            CacheMapLights();

            if (agent != null)
            {
                agent.enabled = true;
                agent.isStopped = false;
                ApplySpeedOverride();
            }

            attackCooldownTimer = 0.5f;
            ChangeState(EnemyState.Chasing);
            TransitionToPhase(ThatThingPhase.ActiveChase);

            Debug.Log($"[ThatThing] Respawned ({currentRespawnCount}/{maxRespawns}) and resumed chase!");
        }

        #endregion

        #region Mechanics & Utilities

        private bool TryGetSpawnPosition(bool preferSpawnPoint, out Vector3 result)
        {
            // Chỉ ưu tiên dùng spawnPoint khi hồi sinh sau khi chết
            if (preferSpawnPoint && spawnPoint != null)
            {
                if (NavMesh.SamplePosition(spawnPoint.position, out NavMeshHit spHit, 5f, NavMesh.AllAreas))
                {
                    result = spHit.position;
                }
                else
                {
                    result = spawnPoint.position;
                }
                return true;
            }

            // Mới sang Phase 2 (hoặc chưa gán spawnPoint) -> spawn xéo 15-35 độ trước mặt Player
            if (playerTransform != null)
            {
                float randomAngle = UnityEngine.Random.Range(15f, 35f);
                if (UnityEngine.Random.value > 0.5f) randomAngle = -randomAngle;

                Vector3 spawnDirection = Quaternion.Euler(0, randomAngle, 0) * playerTransform.forward;
                Vector3 targetPos = playerTransform.position + spawnDirection.normalized * UnityEngine.Random.Range(20f, 30f);

                if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 15f, NavMesh.AllAreas))
                {
                    result = hit.position;
                    return true;
                }
            }

            // Fallback nếu không tìm được điểm NavMesh trước mặt
            if (spawnPoint != null)
            {
                result = spawnPoint.position;
                return true;
            }

            result = transform.position;
            return false;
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
            }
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

            Collider[] colliders = Physics.OverlapSphere(transform.position + Vector3.up * 0.8f, knockbackRadius, ~0, QueryTriggerInteraction.Ignore);
            bool hitAnyObject = false;

            foreach (Collider col in colliders)
            {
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
            if (mainCam == null) return false;

            Collider col = old2DModel != null ? old2DModel.GetComponentInChildren<Collider>() : GetComponentInChildren<Collider>();
            Vector3 targetPos = col != null ? col.bounds.center : transform.position + Vector3.up * 1.0f;

            Vector3 dirToEntity = (targetPos - mainCam.transform.position).normalized;
            float dotProduct = Vector3.Dot(mainCam.transform.forward, dirToEntity);

            if (dotProduct > 0.90f)
            {
                LayerMask effectiveMask = obstacleMask.value != 0
                    ? obstacleMask
                    : LayerMask.GetMask("Wall", "Door", "Wardrobes");
                return HasBidirectionalLineOfSight(mainCam.transform.position, targetPos, effectiveMask, transform, mainCam.transform);
            }
            return false;
        }

        private IEnumerator ZoomCamera(float targetFOV, float speed)
        {
            if (mainCam == null) yield break;

            float startFOV = mainCam.fieldOfView;
            float t = 0f;

            while (t < 1f)
            {
                t += Time.deltaTime * speed;
                mainCam.fieldOfView = Mathf.Lerp(startFOV, targetFOV, t);
                yield return null;
            }

            mainCam.fieldOfView = targetFOV;
        }

        private void PlayOneShotSFX(AudioClip clip)
        {
            if (clip != null && mainAudioSource != null)
            {
                mainAudioSource.PlayOneShot(clip);
            }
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

        protected override void OnPlayerSealedInExitElevator()
        {
            base.OnPlayerSealedInExitElevator();

            bool wasJumpscaring = currentPhase == ThatThingPhase.Jumpscaring || activeAttackCoroutine != null;
            AbortActiveJumpscare();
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

            // Safely release player if enemy happened to die mid-attack
            AbortActiveJumpscare();

            IgnorePlayerCollision(false);

            if (agent != null)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }

            if (animator != null) animator.Play(dieAnimState);

            PlayOneShotSFX(deathClip);
            StopChaseAudio();
            RestoreMapLights();

            if (old2DModel != null) old2DModel.SetActive(false);
            if (new3DModel != null) new3DModel.SetActive(true);

            ChangeState(EnemyState.Dead);
            StartCoroutine(DeathAndRespawnRoutine());
        }

        #endregion
    }
}