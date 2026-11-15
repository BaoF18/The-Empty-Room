using UnityEngine;
using UnityEngine.Rendering;
using TER.PlayerSystems; // Required to access the central controller

namespace TER.EnemyAI
{
    public class CameraGlitchEffect : MonoBehaviour
    {
        [Header("Post-Processing Glitch")]
        public Volume glitchVolume;

        [Header("Camera Shake")]
        public float shakeIntensity = 0.15f;
        public float shakeSpeed = 0.05f;

        // [FIX] Changed from Start() to Awake() to ensure the volume is suppressed at the very first frame.
        private void Awake()
        {
            // Attempt to initialize via the centralized controller
            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.SetVolumeActive(glitchVolume, false);
            }
            // Fallback: If the controller isn't awake yet due to execution order, manually suppress the volume
            else if (glitchVolume != null)
            {
                glitchVolume.weight = 0f;
                glitchVolume.gameObject.SetActive(false);
            }
        }

        public void StartCinematicGlitch()
        {
            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.StartCinematicShake(shakeIntensity, shakeSpeed, glitchVolume);
            }
            else
            {
                Debug.LogWarning("[CameraGlitchEffect] CameraShakeController instance is missing!");
            }
        }

        public void StopCinematicGlitch()
        {
            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.StopCinematicShake(glitchVolume);
            }
        }
    }
}