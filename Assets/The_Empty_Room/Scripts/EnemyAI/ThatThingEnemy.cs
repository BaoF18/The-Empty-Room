using System;
using System.Collections;
using System.Collections.Generic;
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
            Jumpscaring
        }

        [Header("Phase 3: 2D to 3D Transition")]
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

        [Header("Phase 3: Animation State Names")]
        public string runAnimState = "Running";
        public string jumpAttackAnimState = "JumpAttack";
        public string dieAnimState = "Die";

        [Tooltip("The specific bone on the 3D model (e.g., Head or Chest) that the camera will track during the JumpAttack.")]
        public Transform modelTrackingBone;

        [Header("Phase 3: Audio Clips")]
        public AudioClip spawnClip;
        public AudioClip transformationCrackClip;
        public AudioClip runVoiceClip;
        public AudioClip chaseMusicClip;
        public AudioClip screamLoopClip;
        public AudioClip killVoiceClip;
        public AudioClip killDisappearClip;
        public AudioClip deathClip;

        public AudioClip[] knockbackClips;

        [Header("Phase 3: Audio Sources")]
        public AudioSource mainAudioSource;
        public AudioSource chaseMusicSource;
        public AudioSource screamLoopSource;

        [Header("Phase 3: Chase & Speed Override")]
        public float chaseMoveSpeed = 10f;
        public float chaseAcceleration = 25f;

        [Header("Phase 3: Cinematic Settings")]
        public float zoomFOV = 30f;
        public float zoomSpeed = 2f;
        public float preCrackHoldTime = 1.5f;
        public float killDistance = 2.0f;

        [Header("OOP Integrations")]
        public DamageDealer damageDealer;
        public MonoBehaviour cameraShaker;
        public string shakeMethodName = "StartShake";

        [Header("Phase 3: Object Knockback")]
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

            if (damageDealer == null) damageDealer = GetComponentInChildren<DamageDealer>(true);
            if (damageDealer == null) damageDealer = GetComponentInParent<DamageDealer>();

            propBlock = new MaterialPropertyBlock();

            // Ensure correct starting state for models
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
                    break;
            }
        }

        public void InitiateFinalPhase()
        {
            if (playerTransform == null) LocatePlayer();
            if (mainCam == null) mainCam = Camera.main;

            if (currentState == EnemyState.Dead || playerTransform == null) return;

            float randomAngle = UnityEngine.Random.Range(15f, 35f);
            if (UnityEngine.Random.value > 0.5f) randomAngle = -randomAngle;

            Vector3 spawnDirection = Quaternion.Euler(0, randomAngle, 0) * playerTransform.forward;
            Vector3 targetPos = playerTransform.position + spawnDirection.normalized * UnityEngine.Random.Range(20f, 30f);

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 15f, NavMesh.AllAreas))
            {
                if (agent != null) agent.enabled = false;
                transform.position = hit.position;

                Vector3 lookDir = playerTransform.position - transform.position;
                lookDir.y = 0;
                if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

                // Enable 2D Model first
                if (old2DModel != null) old2DModel.SetActive(true);
                if (new3DModel != null) new3DModel.SetActive(false);

                PlayOneShotSFX(spawnClip);

                dormantGraceTimer = 1.0f;
                TransitionToPhase(ThatThingPhase.DormantStare);
                Debug.Log("[ThatThing] Final Phase Initiated. 2D Dormant Stare active.");
            }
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

            // 1. Zoom Camera In
            Coroutine zoomRoutine = StartCoroutine(ZoomCamera(zoomFOV, zoomSpeed));

            // 2. Start Blinding Eye Light Effect on the 2D model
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

            // 3. Play Crack Sound & Swap Models (2D -> 3D)
            PlayOneShotSFX(transformationCrackClip);

            if (old2DModel != null) old2DModel.SetActive(false);
            if (blindingEyeLight != null) blindingEyeLight.gameObject.SetActive(false);

            if (new3DModel != null) new3DModel.SetActive(true);
            if (animator != null) animator.Play(runAnimState);

            // 4. Play voice and start looping chase audio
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

            CacheMapLights();

            // 5. Restore FOV (no holding)
            if (zoomRoutine != null) StopCoroutine(zoomRoutine);
            yield return StartCoroutine(ZoomCamera(originalFOV, zoomSpeed * 2f));

            // 6. Release the 3D entity to begin active chase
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

            agent.SetDestination(playerTransform.position);
            FlickerMapLights();
            ProcessObjectKnockback();

            if (Vector3.Distance(transform.position, playerTransform.position) <= killDistance)
            {
                TransitionToPhase(ThatThingPhase.Jumpscaring);
                StartCoroutine(KillJumpscareSequence());
            }
        }

        private IEnumerator KillJumpscareSequence()
        {
            Debug.Log("[ThatThing] Player caught! Initiating 3D JumpAttack Kill.");

            if (agent != null)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }

            // 1. Freeze player
            Vector3 lockedPlayerPos = playerTransform.position;
            Quaternion lockedPlayerRot = playerTransform.rotation;
            Quaternion originalCamLocalRot = mainCam != null ? mainCam.transform.localRotation : Quaternion.identity;
            Transform camPivot = mainCam != null ? mainCam.transform.parent : null;
            Quaternion originalPivotLocalRot = camPivot != null ? camPivot.localRotation : Quaternion.identity;

            List<Component> disabledComponents = FreezePlayerCompletely();

            // 2. Position monster in front and look at player
            Vector3 flatForward = mainCam != null ? mainCam.transform.forward : playerTransform.forward;
            flatForward.y = 0f;
            if (flatForward == Vector3.zero) flatForward = playerTransform.forward;
            flatForward.Normalize();

            Vector3 inFrontPos = lockedPlayerPos + flatForward * (killDistance * 0.8f);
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

            // 3. Play JumpAttack Animation
            if (animator != null)
            {
                animator.Play(jumpAttackAnimState);
            }

            // 4. Track the monster's specific bone (e.g., Head) during the animation leap
            Transform targetTrackingBone = modelTrackingBone != null ? modelTrackingBone : new3DModel.transform;
            Coroutine trackingCoroutine = StartCoroutine(TrackBoneWithCamera(targetTrackingBone, lockedPlayerPos, zoomSpeed * 4f));

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.PlayDamageShake();
            }

            PlayOneShotSFX(killVoiceClip);

            // Wait for the exact duration of the JumpAttack animation clip
            float animDuration = 1.5f;
            if (animator != null)
            {
                AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
                if (stateInfo.IsName(jumpAttackAnimState) || animator.GetNextAnimatorStateInfo(0).IsName(jumpAttackAnimState))
                {
                    // Fallback to 1.5 if length is somehow 0, otherwise use clip length
                    float length = animator.GetCurrentAnimatorClipInfo(0).Length > 0 ? animator.GetCurrentAnimatorClipInfo(0)[0].clip.length : 1.5f;
                    animDuration = length;
                }
            }

            yield return new WaitForSeconds(animDuration);

            PlayOneShotSFX(killDisappearClip);

            if (damageDealer != null)
            {
                damageDealer.DealDamageTo(playerTransform.gameObject);
            }
            else
            {
                playerTransform.SendMessage("TakeDamage", 9999f, SendMessageOptions.DontRequireReceiver);
                playerTransform.SendMessage("ApplyDamage", 9999f, SendMessageOptions.DontRequireReceiver);
            }

            if (trackingCoroutine != null) StopCoroutine(trackingCoroutine);

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.RestoreCameraToPlayer();
            }
            if (mainCam != null)
            {
                mainCam.transform.localRotation = Quaternion.identity;
                mainCam.fieldOfView = originalFOV;
            }
            if (camPivot != null)
            {
                Vector3 pivotEuler = originalPivotLocalRot.eulerAngles;
                camPivot.localRotation = Quaternion.Euler(pivotEuler.x, pivotEuler.y, 0f);
            }
            playerTransform.rotation = Quaternion.Euler(0f, lockedPlayerRot.eulerAngles.y, 0f);

            RestorePlayerComponents(disabledComponents);

            // Cleanup
            if (old2DModel != null) old2DModel.SetActive(false);
            if (new3DModel != null) new3DModel.SetActive(false);
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
            }

            StopChaseAudio();
            RestoreMapLights();
            TransitionToPhase(ThatThingPhase.Hidden);

            // Chờ phát hết tiếng biến mất để audio không bị ngắt đột ngột
            if (killDisappearClip != null)
            {
                yield return new WaitForSeconds(killDisappearClip.length);
            }

            gameObject.SetActive(false);
            Destroy(transform.root.gameObject);
        }

        #endregion

        #region Mechanics & Utilities

        private void ApplySpeedOverride()
        {
            moveSpeed = chaseMoveSpeed;
            acceleration = chaseAcceleration;
            if (agent != null)
            {
                agent.speed = chaseMoveSpeed;
                agent.acceleration = chaseAcceleration;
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

                int id = taggedTarget.gameObject.GetInstanceID();
                if (knockedObjectsCooldown.TryGetValue(id, out float lastHitTime) && Time.time - lastHitTime < 1.0f)
                {
                    continue;
                }

                foreach (MeshCollider mc in taggedTarget.GetComponentsInChildren<MeshCollider>())
                {
                    if (!mc.convex) mc.convex = true;
                }

                Rigidbody rb = col.attachedRigidbody != null ? col.attachedRigidbody : taggedTarget.GetComponent<Rigidbody>();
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

        /// <summary>
        /// Continuously updates the camera rotation to look at the moving animation bone during JumpAttack,
        /// while keeping the player pinned. Zeroes out Z-roll to prevent tilted camera issues.
        /// </summary>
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

                    // Slerp for smooth tracking, allowing it to follow the jump arc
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

            // Target the active model (2D Quad during stare phase)
            Collider col = old2DModel != null ? old2DModel.GetComponentInChildren<Collider>() : GetComponentInChildren<Collider>();
            Vector3 targetPos = col != null ? col.bounds.center : transform.position + Vector3.up * 1.0f;

            Vector3 dirToEntity = (targetPos - mainCam.transform.position).normalized;
            float dotProduct = Vector3.Dot(mainCam.transform.forward, dirToEntity);

            if (dotProduct > 0.90f)
            {
                float dist = Vector3.Distance(mainCam.transform.position, targetPos);
                if (Physics.Raycast(mainCam.transform.position, dirToEntity, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform.root == this.transform.root) return true;
                    if (hit.collider.transform.root == mainCam.transform.root) return true;
                    return false;
                }
                return true;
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

        protected override void HandleDeath()
        {
            if (currentState == EnemyState.Dead) return;

            Debug.Log("[ThatThing] Defeated! Executing Death Logic.");

            if (animator != null) animator.Play(dieAnimState);

            PlayOneShotSFX(deathClip);
            StopChaseAudio();
            RestoreMapLights();

            // Keep the 3D body visible so the death animation can play out
            if (old2DModel != null) old2DModel.SetActive(false);
            if (new3DModel != null) new3DModel.SetActive(true);

            StartCoroutine(ZoomCamera(originalFOV, zoomSpeed));

            base.HandleDeath();
        }

        #endregion
    }
}