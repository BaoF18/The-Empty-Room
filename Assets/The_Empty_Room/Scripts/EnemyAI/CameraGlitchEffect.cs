using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace TER.EnemyAI
{
    public class CameraGlitchEffect : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Main Camera")]
        public Transform cameraTransform;

        [Header("Post-Processing Glitch")]
        public Volume glitchVolume;

        [Header("Camera Shake")]
        public float shakeIntensity = 0.15f;
        public float shakeSpeed = 0.05f;

        private Vector3 originalLocalPos;
        private Coroutine activeGlitch;

        private void Start()
        {
            if (cameraTransform == null) cameraTransform = Camera.main.transform;
            // Lưu lại vị trí TƯƠNG ĐỐI của camera so với cơ thể (thường là ngang tầm mắt)
            originalLocalPos = cameraTransform.localPosition;
            if (glitchVolume != null) glitchVolume.weight = 0f;
        }

        public void StartCinematicGlitch()
        {
            if (activeGlitch != null) StopCoroutine(activeGlitch);
            // Cập nhật lại vị trí phòng khi đang lén lút (Crouch) làm thay đổi chiều cao camera
            originalLocalPos = cameraTransform.localPosition;
            activeGlitch = StartCoroutine(GlitchRoutine());
        }

        public void StopCinematicGlitch()
        {
            if (activeGlitch != null) StopCoroutine(activeGlitch);

            cameraTransform.localPosition = originalLocalPos;
            if (glitchVolume != null) glitchVolume.weight = 0f;
        }

        private IEnumerator GlitchRoutine()
        {
            while (true)
            {
                // Chỉ rung lắc cái Camera, cơ thể Player đứng im
                cameraTransform.localPosition = originalLocalPos + Random.insideUnitSphere * shakeIntensity;

                if (glitchVolume != null) glitchVolume.weight = Random.Range(0.6f, 1f);

                yield return new WaitForSeconds(shakeSpeed);
            }
        }
    }
}