using System.Collections;
using UnityEngine;

namespace TER.Puzzles.Go
{
    public class GoStoneView : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private string placeTrigger = "Place";
        [SerializeField] private string captureTrigger = "Capture";
        [SerializeField] private ParticleSystem placeEffect;
        [SerializeField] private ParticleSystem captureEffect;
        [SerializeField] private float dropHeight = 0.25f;
        [SerializeField] private float dropSeconds = 0.2f;
        [SerializeField] private float captureSeconds = 0.45f;

        public IEnumerator PlayPlace(Vector3 restPosition, Vector3 up)
        {
            Vector3 start = restPosition + up * dropHeight;
            transform.position = start;
            if (animator != null && !string.IsNullOrEmpty(placeTrigger))
                animator.SetTrigger(placeTrigger);
            if (placeEffect != null)
                placeEffect.Play();

            float duration = Mathf.Max(0.01f, dropSeconds);
            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                float t = Mathf.Clamp01(time / duration);
                float eased = 1f - (1f - t) * (1f - t);
                transform.position = Vector3.Lerp(start, restPosition, eased);
                yield return null;
            }

            transform.position = restPosition;
        }

        public IEnumerator PlayCapture()
        {
            bool animated = animator != null && !string.IsNullOrEmpty(captureTrigger);
            if (animated)
                animator.SetTrigger(captureTrigger);
            if (captureEffect != null)
                captureEffect.Play();

            if (animated)
            {
                yield return new WaitForSeconds(Mathf.Max(0.01f, captureSeconds));
                yield break;
            }

            Vector3 scale = transform.localScale;
            float duration = Mathf.Max(0.01f, captureSeconds);
            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                transform.localScale = Vector3.Lerp(scale, Vector3.zero, Mathf.Clamp01(time / duration));
                yield return null;
            }
        }
    }
}
