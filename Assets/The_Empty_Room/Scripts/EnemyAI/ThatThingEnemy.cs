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

        [Header("Phase 3: Materials & Rendering")]
        [Tooltip("The initial Material before the player stares at it.")]
        public Material dormantMaterial;

        [Tooltip("The aggressive Material used during the chase.")]
        public Material chaseMaterial;

        [Tooltip("The Renderer component to swap materials on.")]
        public Renderer entityRenderer;

        [Header("Phase 3: Dormant Jitter Effect")]
        [Tooltip("How intensely the monster shakes while waiting to be looked at.")]
        public float dormantJitterAmount = 0.05f;
        private Vector3 originalRendererLocalPos;

        [Header("Phase 3: Audio Clips")]
        public AudioClip spawnClip;
        public AudioClip transformationCrackClip;
        public AudioClip runVoiceClip;
        public AudioClip chaseMusicClip;
        public AudioClip screamLoopClip;
        public AudioClip killVoiceClip;
        public AudioClip killDisappearClip;
        public AudioClip deathClip;

        [Tooltip("Array of sound effects played randomly when knocking away objects.")]
        public AudioClip[] knockbackClips;

        [Header("Phase 3: Audio Sources")]
        public AudioSource mainAudioSource;
        public AudioSource chaseMusicSource;
        public AudioSource screamLoopSource;

        [Header("Phase 3: Chase & Speed Override")]
        [Tooltip("Overrides EnemyBase moveSpeed so NavMeshAgent is not locked at 3.5.")]
        public float chaseMoveSpeed = 10f;

        [Tooltip("Overrides EnemyBase acceleration for instant sprinting.")]
        public float chaseAcceleration = 25f;

        [Header("Phase 3: Cinematic Settings")]
        public float zoomFOV = 30f;
        public float zoomSpeed = 2f;

        [Tooltip("How long (seconds) the camera stays locked at max zoom BEFORE the crack.")]
        public float preCrackHoldTime = 1.5f;

        [Tooltip("How long (seconds) the camera stays locked at max zoom AFTER the crack.")]
        public float postCrackHoldTime = 2.5f;

        public float killDistance = 1.5f;

        [Tooltip("Fallback height for the monster's face if Renderer bounds fail.")]
        public float monsterFaceHeight = 1.6f;

        [Header("OOP Integrations")]
        [Tooltip("Drag the DamageDealer component here if it's not found automatically.")]
        public DamageDealer damageDealer;

        [Tooltip("Drag the GameObject containing your custom CameraShaker script here.")]
        public MonoBehaviour cameraShaker;

        [Tooltip("The exact name of the method to call inside your CameraShaker script (e.g., 'StartShake').")]
        public string shakeMethodName = "StartShake";

        [Header("Phase 3: Object Knockback (Tag: Things)")]
        [Tooltip("Tag of the physics objects to fling away during the chase.")]
        public string knockbackTag = "Things";

        [Tooltip("Radius around the entity to detect and fling objects.")]
        public float knockbackRadius = 3.5f;

        [Tooltip("Explosion/impulse force applied to flung objects.")]
        public float knockbackForce = 22f;

        [Tooltip("Upward lift added to the fling force.")]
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

            if (entityRenderer != null) originalRendererLocalPos = entityRenderer.transform.localPosition;

            propBlock = new MaterialPropertyBlock();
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

                SetMaterial(dormantMaterial);
                ToggleVisibility(true);
                PlayOneShotSFX(spawnClip);

                dormantGraceTimer = 1.0f;
                TransitionToPhase(ThatThingPhase.DormantStare);
                Debug.Log("[ThatThing] Final Phase Initiated. Dormant Stare active.");
            }
        }

        #region Phase Behaviors

        private void ProcessDormantStare()
        {
            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);

            if (entityRenderer != null)
            {
                Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * dormantJitterAmount;
                randomOffset.z = 0f;
                entityRenderer.transform.localPosition = originalRendererLocalPos + randomOffset;
            }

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

            if (entityRenderer != null) entityRenderer.transform.localPosition = originalRendererLocalPos;

            yield return StartCoroutine(ZoomCamera(zoomFOV, zoomSpeed));
            yield return StartCoroutine(HoldCameraFOV(zoomFOV, preCrackHoldTime));

            PlayOneShotSFX(transformationCrackClip);
            SetMaterial(chaseMaterial);

            yield return StartCoroutine(HoldCameraFOV(zoomFOV, postCrackHoldTime));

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

            yield return StartCoroutine(ZoomCamera(originalFOV, zoomSpeed * 1.5f));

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
            Debug.Log("[ThatThing] Player caught! Initiating Cinematic Kill.");

            if (agent != null)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }

            Vector3 lockedPlayerPos = playerTransform.position;
            Quaternion lockedPlayerRot = playerTransform.rotation;
            Quaternion originalCamLocalRot = mainCam != null ? mainCam.transform.localRotation : Quaternion.identity;
            Transform camPivot = mainCam != null ? mainCam.transform.parent : null;
            Quaternion originalPivotLocalRot = camPivot != null ? camPivot.localRotation : Quaternion.identity;

            List<Component> disabledComponents = FreezePlayerCompletely();

            Vector3 flatForward = mainCam != null ? mainCam.transform.forward : playerTransform.forward;
            flatForward.y = 0f;
            if (flatForward == Vector3.zero) flatForward = playerTransform.forward;
            flatForward.Normalize();

            Vector3 inFrontPos = lockedPlayerPos + flatForward * 1.2f;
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

            // --- AUTO-TARGET & ANTI-CEILING CLIPPING ---
            Vector3 monsterFacePos;
            float actualFaceHeight;

            if (entityRenderer != null)
            {
                // Tự động tìm đỉnh đầu dựa vào kích thước thật của ảnh (dù Scale bao nhiêu)
                float faceWorldY = entityRenderer.bounds.max.y - (entityRenderer.bounds.size.y * 0.1f);
                actualFaceHeight = faceWorldY - transform.position.y;
                monsterFacePos = new Vector3(transform.position.x, faceWorldY, transform.position.z);
            }
            else
            {
                // Fallback nếu không gắn Renderer
                actualFaceHeight = monsterFaceHeight * transform.lossyScale.y;
                monsterFacePos = transform.position + (Vector3.up * actualFaceHeight);
            }

            // Bắn tia dò trần nhà (quét tất cả các layer, bỏ qua trigger)
            if (Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.up, out RaycastHit ceilingHit, actualFaceHeight, ~0, QueryTriggerInteraction.Ignore))
            {
                // Nếu đụng trần, dời điểm nhìn camera xuống dưới mép trần 0.25m
                monsterFacePos.y = ceilingHit.point.y - 0.25f;
            }
            // -------------------------------------------

            Coroutine lookAtCoroutine = StartCoroutine(ForceCameraLookAtAndPinPlayer(monsterFacePos, lockedPlayerPos, zoomSpeed * 3f));
            Coroutine zoomHoldCoroutine = StartCoroutine(ZoomAndHoldKillFOV(zoomFOV, zoomSpeed * 2.5f));

            if (TER.PlayerSystems.CameraShakeController.Instance != null)
            {
                TER.PlayerSystems.CameraShakeController.Instance.PlayDamageShake();
            }

            PlayOneShotSFX(killVoiceClip);
            float killDuration = killVoiceClip != null ? killVoiceClip.length : 1.5f;
            yield return new WaitForSeconds(killDuration);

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

            if (lookAtCoroutine != null) StopCoroutine(lookAtCoroutine);
            if (zoomHoldCoroutine != null) StopCoroutine(zoomHoldCoroutine);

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

            ToggleVisibility(false);
            StopChaseAudio();
            RestoreMapLights();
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

                if (c is Behaviour b)
                {
                    b.enabled = true;
                }
                else if (c is Collider col)
                {
                    col.enabled = true;
                }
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

        private IEnumerator HoldCameraFOV(float targetFOV, float duration)
        {
            if (mainCam == null) yield break;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                mainCam.fieldOfView = targetFOV;
                yield return null;
            }
        }

        private IEnumerator ZoomAndHoldKillFOV(float targetFOV, float speed)
        {
            yield return StartCoroutine(ZoomCamera(targetFOV, speed));
            while (true)
            {
                if (mainCam != null) mainCam.fieldOfView = targetFOV;
                yield return null;
            }
        }

        private IEnumerator ForceCameraLookAtAndPinPlayer(Vector3 targetPos, Vector3 pinnedPlayerPos, float speed)
        {
            if (mainCam == null || playerTransform == null) yield break;

            Quaternion startCamRot = mainCam.transform.rotation;
            float t = 0f;

            while (true)
            {
                playerTransform.position = pinnedPlayerPos;

                t += Time.deltaTime * speed;

                Vector3 directionToFace = (targetPos - mainCam.transform.position).normalized;
                if (directionToFace != Vector3.zero)
                {
                    Quaternion targetRot = Quaternion.LookRotation(directionToFace, Vector3.up);
                    Quaternion slerped = Quaternion.Slerp(startCamRot, targetRot, Mathf.Min(t, 1f));

                    Vector3 euler = slerped.eulerAngles;
                    mainCam.transform.rotation = Quaternion.Euler(euler.x, euler.y, 0f);
                }

                yield return null;
            }
        }

        private bool CheckDirectCrosshairStare()
        {
            if (mainCam == null) return false;

            Collider col = GetComponentInChildren<Collider>();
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

        private void SetMaterial(Material newMat)
        {
            if (entityRenderer != null && newMat != null)
            {
                entityRenderer.sharedMaterial = newMat;
            }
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

        private void ToggleVisibility(bool isVisible)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (isVisible && !r.gameObject.activeSelf)
                {
                    r.gameObject.SetActive(true);
                }
                r.enabled = isVisible;
            }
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

            PlayOneShotSFX(deathClip);
            StopChaseAudio();
            RestoreMapLights();
            ToggleVisibility(false);

            StartCoroutine(ZoomCamera(originalFOV, zoomSpeed));

            base.HandleDeath();
        }

        #endregion
    }
}