using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace TER.PlayerSystems
{
    /// <summary>
    /// Centralized feedback controller responsible for camera manipulation and post-processing volumes.
    /// This adheres to the Single Responsibility Principle, separating visual juice from gameplay logic.
    /// </summary>
    public class CameraShakeController : MonoBehaviour
    {
        public static CameraShakeController Instance { get; private set; }

        [Header("Camera References")]
        [Tooltip("The main camera driven by this controller.")]
        public Camera mainCamera;

        [Header("Explosion & Impulse Shake (Trauma/Perlin)")]
        [Tooltip("Minimum distance (meters) at which an explosion still shakes the camera.")]
        [SerializeField, Min(1f)] private float explosionMinFalloffRadius = 20f;
        [Tooltip("Multiplier applied to bomb damageRadius to derive explosion shake reach.")]
        [SerializeField, Min(1f)] private float explosionRadiusMultiplier = 3.5f;
        [Tooltip("Maximum positional shake offset (meters) at full trauma.")]
        [SerializeField, Min(0f)] private float maxTraumaPosOffset = 0.26f;
        [Tooltip("Maximum rotational shake angle (degrees) at full trauma.")]
        [SerializeField, Min(0f)] private float maxTraumaRotAngle = 3.8f;
        [Tooltip("Perlin noise sampling frequency for smooth organic shake.")]
        [SerializeField, Min(1f)] private float traumaNoiseFrequency = 24f;
        [Tooltip("Default trauma decay rate per second.")]
        [SerializeField, Min(0.1f)] private float defaultTraumaDecay = 1.65f;

        private Transform camTransform;
        private Vector3 originalLocalPos;
        private Quaternion originalLocalRot;

        // [FIX] Lưu lại Scale của Camera để chống giãn hình
        private Vector3 originalLocalScale;

        private Transform originalParent;
        private float defaultFOV = 60f;

        private Coroutine activeCinematicShake;

        private float currentTrauma;
        private float activeTraumaDecay = 1.65f;
        private float traumaNoiseTime;
        private float traumaSeedX;
        private float traumaSeedY;
        private float traumaSeedZ;
        private bool wasApplyingTrauma;

        private void Awake()
        {
            traumaSeedX = Random.Range(0f, 100f);
            traumaSeedY = Random.Range(100f, 200f);
            traumaSeedZ = Random.Range(200f, 300f);
            activeTraumaDecay = defaultTraumaDecay;

            if (mainCamera != null)
            {
                camTransform = mainCamera.transform;
                originalLocalPos = camTransform.localPosition;
                originalLocalRot = camTransform.localRotation;

                // [FIX] Lưu Scale gốc khi vừa khởi động
                originalLocalScale = camTransform.localScale;

                originalParent = camTransform.parent;
                defaultFOV = mainCamera.fieldOfView;
            }

            // In single-player (offline), bind Instance immediately; in multiplayer, Start() binds only the local owner.
            bool isMultiplayer = Unity.Netcode.NetworkManager.Singleton != null
                                 && Unity.Netcode.NetworkManager.Singleton.IsListening;
            if (!isMultiplayer && Instance == null)
            {
                Instance = this;
            }
        }

        private void Start()
        {
            bool isMultiplayer = Unity.Netcode.NetworkManager.Singleton != null
                                 && Unity.Netcode.NetworkManager.Singleton.IsListening;
            if (isMultiplayer)
            {
                var netObj = GetComponentInParent<Unity.Netcode.NetworkObject>();
                if (netObj != null && !netObj.IsOwner)
                {
                    // Never hijack Instance or destroy child GameObjects on remote player clones.
                    enabled = false;
                    return;
                }
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        #region Camera Positioning & Borrowing

        public void AttachCameraToPoint(Transform targetTransform, Vector3 offset)
        {
            if (camTransform == null || targetTransform == null) return;

            camTransform.SetParent(null);

            // [FIX] Reset Scale về 1 đồng đều để mắt nhìn qua quái vật không bị dẹt/giãn
            camTransform.localScale = Vector3.one;

            camTransform.position = targetTransform.position + offset;
            camTransform.rotation = targetTransform.rotation;
        }

        public void RestoreCameraToPlayer()
        {
            if (camTransform == null) return;

            camTransform.SetParent(originalParent);
            camTransform.localPosition = originalLocalPos;
            camTransform.localRotation = originalLocalRot;

            // [FIX] Trả lại Scale gốc cho Player
            camTransform.localScale = originalLocalScale;

            mainCamera.fieldOfView = defaultFOV;
        }

        #endregion

        #region Continuous Shake (e.g., Sensory Danger)

        public void ApplyContinuousShake(float dangerPct, float maxShake, bool isBorrowing, Transform targetTransform = null, Vector3 offset = default)
        {
            if (camTransform == null) return;

            if (dangerPct > 0.1f)
            {
                mainCamera.fieldOfView = Mathf.Lerp(defaultFOV, 35f, dangerPct);
                Vector3 basePos = isBorrowing && targetTransform != null ? targetTransform.position + offset : originalLocalPos;

                if (isBorrowing)
                {
                    // [FIX] Sửa lại lỗi xuống dòng do copy/paste ở đây
                    camTransform.position = basePos + Random.insideUnitSphere * (maxShake * dangerPct);
                }
                else
                {
                    camTransform.localPosition = basePos + Random.insideUnitSphere * (maxShake * dangerPct);
                }
            }
            else
            {
                if (!isBorrowing)
                {
                    mainCamera.fieldOfView = Mathf.Lerp(mainCamera.fieldOfView, defaultFOV, Time.deltaTime * 5f);
                    camTransform.localPosition = Vector3.Lerp(camTransform.localPosition, originalLocalPos, Time.deltaTime * 10f);
                }
            }
        }

        #endregion

        #region Cinematic/Glitch Shake (e.g., Shadow Enemy)

        public void StartCinematicShake(float intensity, float speed, Volume targetVolume)
        {
            StopCinematicShake(targetVolume);

            if (targetVolume != null)
            {
                targetVolume.gameObject.SetActive(true);
            }

            activeCinematicShake = StartCoroutine(CinematicShakeRoutine(intensity, speed, targetVolume));
        }

        public void StopCinematicShake(Volume targetVolume)
        {
            if (activeCinematicShake != null)
            {
                StopCoroutine(activeCinematicShake);
                activeCinematicShake = null;
            }

            if (camTransform != null)
            {
                camTransform.localPosition = originalLocalPos;
            }

            if (targetVolume != null)
            {
                targetVolume.weight = 0f;
                targetVolume.gameObject.SetActive(false);
            }
        }

        private IEnumerator CinematicShakeRoutine(float intensity, float speed, Volume targetVolume)
        {
            while (true)
            {
                if (camTransform != null)
                {
                    camTransform.localPosition = originalLocalPos + Random.insideUnitSphere * intensity;
                }

                if (targetVolume != null)
                {
                    targetVolume.weight = Random.Range(0.6f, 1f);
                }

                yield return new WaitForSeconds(speed);
            }
        }

        #endregion

        #region Volume Control

        public void SetVolumeActive(Volume volume, bool isActive)
        {
            if (volume != null)
            {
                volume.gameObject.SetActive(isActive);
                volume.weight = isActive ? 1f : 0f;
            }
        }

        #endregion

        #region Damage, Explosion & Impulse Shake (Trauma/Perlin)

        private void LateUpdate()
        {
            if (camTransform == null || activeCinematicShake != null || camTransform.parent != originalParent)
                return;

            if (currentTrauma > 0.0001f)
            {
                float shake = currentTrauma * currentTrauma;
                traumaNoiseTime += Time.deltaTime * traumaNoiseFrequency;

                float nx = (Mathf.PerlinNoise(traumaSeedX, traumaNoiseTime) * 2f) - 1f;
                float ny = (Mathf.PerlinNoise(traumaSeedY, traumaNoiseTime) * 2f) - 1f;
                float nz = (Mathf.PerlinNoise(traumaSeedZ, traumaNoiseTime) * 2f) - 1f;

                Vector3 posOffset = new Vector3(nx, ny, nz * 0.35f) * (maxTraumaPosOffset * shake);
                Quaternion rotOffset = Quaternion.Euler(
                    ny * maxTraumaRotAngle * 0.65f * shake,
                    nx * maxTraumaRotAngle * 0.3f * shake,
                    nz * maxTraumaRotAngle * shake);

                camTransform.localPosition = originalLocalPos + posOffset;
                camTransform.localRotation = originalLocalRot * rotOffset;

                currentTrauma = Mathf.Max(0f, currentTrauma - activeTraumaDecay * Time.deltaTime);
                wasApplyingTrauma = true;
            }
            else if (wasApplyingTrauma)
            {
                camTransform.localPosition = originalLocalPos;
                camTransform.localRotation = originalLocalRot;
                wasApplyingTrauma = false;
            }
        }

        /// <summary>
        /// Triggers a distance-attenuated explosion shake scaled by bomb blast radius and damage.
        /// Multiple overlapping explosions stack smoothly via the trauma accumulator.
        /// </summary>
        public void PlayExplosionShake(
            Vector3 explosionPosition,
            float damageRadius = 5f,
            float explosionDamage = 60f,
            float maxShakeRadius = -1f)
        {
            if (camTransform == null)
                return;

            float effectiveRadius = maxShakeRadius > 0f
                ? maxShakeRadius
                : Mathf.Max(explosionMinFalloffRadius, Mathf.Max(1f, damageRadius) * explosionRadiusMultiplier);

            float distance = Vector3.Distance(camTransform.position, explosionPosition);
            if (distance >= effectiveRadius)
                return;

            // Quadratic distance falloff feels punchy up close and fades smoothly at range.
            float normalizedDist = Mathf.Clamp01(1f - (distance / effectiveRadius));
            float distFactor = normalizedDist * normalizedDist;

            // Scale intensity across Normal (~60), Large (~95), and Super (~125) bombs.
            float bombPowerScale = Mathf.Clamp(Mathf.Lerp(0.8f, 1.35f, (explosionDamage - 45f) / 85f), 0.75f, 1.4f);
            float traumaAmount = Mathf.Clamp01(0.92f * distFactor * bombPowerScale);

            // Larger/closer blasts linger slightly longer than distant rumbles.
            float decay = Mathf.Lerp(2.3f, 1.25f, Mathf.Clamp01(traumaAmount));
            AddTrauma(traumaAmount, decay);
        }

        /// <summary>
        /// Plays a brief, snappy camera micro-kick when releasing a full-charge throw.
        /// </summary>
        public void PlayThrowReleaseKick(float intensity = 0.16f)
        {
            if (camTransform == null || intensity <= 0f)
                return;

            AddTrauma(Mathf.Clamp01(intensity), 4.8f);
        }

        /// <summary>
        /// Adds trauma to the Perlin shake accumulator without interrupting ongoing stronger shakes.
        /// </summary>
        public void AddTrauma(float amount, float decayRate = -1f)
        {
            if (amount <= 0f)
                return;

            float targetDecay = decayRate > 0f ? decayRate : defaultTraumaDecay;
            if (currentTrauma <= 0.05f)
            {
                activeTraumaDecay = targetDecay;
            }
            else
            {
                // Preserve the slower decay of a stronger ongoing explosion shake.
                activeTraumaDecay = Mathf.Min(activeTraumaDecay, targetDecay);
            }

            currentTrauma = Mathf.Clamp01(currentTrauma + amount);
        }

        /// <summary>
        /// Shake the camera when receiving damage.
        /// This is suitable for dragging and dropping into the UnityEvent OnTakeDamage in the Inspector.
        /// </summary>
        public void PlayDamageShake()
        {
            AddTrauma(0.45f, 2.6f);
        }

        #endregion
    }
}