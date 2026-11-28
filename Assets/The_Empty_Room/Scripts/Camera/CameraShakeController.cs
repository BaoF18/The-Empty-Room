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

        private Transform camTransform;
        private Vector3 originalLocalPos;
        private Quaternion originalLocalRot;

        // [FIX] Lưu lại Scale của Camera để chống giãn hình
        private Vector3 originalLocalScale;

        private Transform originalParent;
        private float defaultFOV = 60f;

        private Coroutine activeCinematicShake;

        private void Awake()
        {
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

        #region Damage Shake (One-Shot)

        /// <summary>
        /// Shake the camera when receiving damage.
        /// This is suitable for dragging and dropping into the UnityEvent OnTakeDamage in the Inspector.
        /// </summary>
        public void PlayDamageShake()
        {
            StartCoroutine(DamageShakeRoutine(0.2f, 0.15f));
        }

        private IEnumerator DamageShakeRoutine(float duration, float intensity)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (camTransform != null)
                {
                    camTransform.localPosition = originalLocalPos + Random.insideUnitSphere * intensity;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (camTransform != null)
            {
                camTransform.localPosition = originalLocalPos;
            }
        }

        #endregion
    }
}