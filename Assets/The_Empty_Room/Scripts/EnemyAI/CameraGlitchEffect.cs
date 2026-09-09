using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace TER.EnemyAI
{
    public class CameraGlitchEffect : MonoBehaviour
    {
        [Header("Post-Processing Glitch")]
        public Volume glitchVolume;

        [Header("Camera Shake")]
        public float shakeIntensity = 0.15f;
        public float shakeSpeed = 0.05f;

        private Vector3 originalLocalPos;
        private Coroutine activeGlitch;

        private void Start()
        {
            // Cache original position to return to normal later
            originalLocalPos = transform.localPosition;
            if (glitchVolume != null) glitchVolume.weight = 0f;
        }

        // Called by ShadowDiverEnemy's OnGlitchStart event
        public void StartCinematicGlitch()
        {
            if (activeGlitch != null) StopCoroutine(activeGlitch);
            activeGlitch = StartCoroutine(GlitchRoutine());
        }

        // Called by ShadowDiverEnemy's OnGlitchStop event
        public void StopCinematicGlitch()
        {
            if (activeGlitch != null) StopCoroutine(activeGlitch);

            transform.localPosition = originalLocalPos;
            if (glitchVolume != null) glitchVolume.weight = 0f;
        }

        private IEnumerator GlitchRoutine()
        {
            while (true)
            {
                // Randomly shake camera position
                transform.localPosition = originalLocalPos + Random.insideUnitSphere * shakeIntensity;

                // Flicker the volume weight for a "lagging/glitching" feel
                if (glitchVolume != null) glitchVolume.weight = Random.Range(0.6f, 1f);

                yield return new WaitForSeconds(shakeSpeed);
            }
        }
    }
}