using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TER.EnemyAI
{
    public class CameraGlitchEffect : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Main Camera của nhân vật này")]
        public Transform cameraTransform;

        [Header("Post-Processing Glitch")]
        public Volume glitchVolume;
        [Tooltip("Tên GameObject Volume trong Scene để tự động tìm khi Spawn qua mạng")]
        public string sceneVolumeObjectName = "SanityGlitchVolume";

        [Header("Camera Shake")]
        public float shakeIntensity = 0.15f;
        public float shakeSpeed = 0.05f;

        private Vector3 originalLocalPos;
        private bool isGlitching = false;
        private Coroutine activeGlitch;
        private NetworkObject netObj;

        private void Awake()
        {
            netObj = GetComponentInParent<NetworkObject>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            StopCinematicGlitch();
        }

        private void Start()
        {
            if (!IsLocalPlayer()) return;

            ResolveReferences();
            if (cameraTransform != null)
            {
                originalLocalPos = cameraTransform.localPosition;
            }
            if (glitchVolume != null)
            {
                glitchVolume.weight = 0f;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsLocalPlayer()) return;
            ResolveReferences();
            if (glitchVolume != null && !isGlitching)
            {
                glitchVolume.weight = 0f;
            }
        }

        private bool IsLocalPlayer()
        {
            // Nếu đang chạy Multiplayer thì chỉ chạy trên máy của chủ sở hữu nhân vật (IsOwner)
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && netObj != null)
            {
                return netObj.IsOwner;
            }
            // Nếu chơi đơn (Offline) thì luôn cho phép
            return true;
        }

        private void ResolveReferences()
        {
            if (cameraTransform == null)
            {
                Camera cam = GetComponentInChildren<Camera>(true);
                if (cam != null) cameraTransform = cam.transform;
                else if (Camera.main != null) cameraTransform = Camera.main.transform;
            }

            // Tự động tìm SanityGlitchVolume trong Scene nếu Prefab Player chưa có tham chiếu
            if (glitchVolume == null && !string.IsNullOrEmpty(sceneVolumeObjectName))
            {
                GameObject volObj = GameObject.Find(sceneVolumeObjectName);
                if (volObj != null)
                {
                    glitchVolume = volObj.GetComponent<Volume>();
                }
            }
        }

        public void StartCinematicGlitch()
        {
            if (!IsLocalPlayer()) return;

            ResolveReferences();
            if (cameraTransform == null) return;

            if (activeGlitch != null)
            {
                StopCoroutine(activeGlitch);
                // Trả camera về vị trí chuẩn trước khi lấy lại tâm để không bị trôi lệch (Drift)
                if (isGlitching)
                {
                    cameraTransform.localPosition = originalLocalPos;
                }
            }

            // Chỉ lưu lại vị trí gốc khi camera đang không bị rung
            originalLocalPos = cameraTransform.localPosition;
            isGlitching = true;
            activeGlitch = StartCoroutine(GlitchRoutine());
        }

        public void StopCinematicGlitch()
        {
            if (!IsLocalPlayer()) return;

            if (activeGlitch != null)
            {
                StopCoroutine(activeGlitch);
                activeGlitch = null;
            }

            if (isGlitching && cameraTransform != null)
            {
                cameraTransform.localPosition = originalLocalPos;
            }

            isGlitching = false;
            if (glitchVolume != null)
            {
                glitchVolume.weight = 0f;
            }
        }

        private IEnumerator GlitchRoutine()
        {
            while (true)
            {
                if (cameraTransform != null)
                {
                    cameraTransform.localPosition = originalLocalPos + Random.insideUnitSphere * shakeIntensity;
                }

                if (glitchVolume != null)
                {
                    glitchVolume.weight = Random.Range(0.6f, 1f);
                }

                yield return new WaitForSeconds(shakeSpeed);
            }
        }
    }
}