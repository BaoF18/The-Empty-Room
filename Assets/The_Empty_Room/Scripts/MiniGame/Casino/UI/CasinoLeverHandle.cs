using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Điều khiển cần gạt Casino bằng UI Slider (Top to Bottom):
    /// - Cần luôn có xu hướng nằm ở đỉnh (giá trị = 0).
    /// - Khi người chơi kéo chuột xuống đạt ngưỡng khoảng 80% (value >= 0.8):
    ///   * Kích hoạt vòng quay.
    ///   * Cần tự động hạ hết hành trình và lò xo bật nảy giật ngược về đỉnh (0).
    /// - Nếu người chơi buông tay trước 80%, lò xo tự động kéo cần trở lại đỉnh mà không quay.
    /// - Khóa tương tác khi các cuộn đang xoay.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class CasinoLeverHandle : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [Header("Cấu hình Slider Cần Gạt")]
        [Tooltip("Slider dọc của Unity (sẽ tự động lấy nếu gắn cùng GameObject)")]
        [SerializeField] private Slider leverSlider;

        [Tooltip("Ngưỡng kéo xuống (0.8 = 80%) để kích hoạt quay")]
        [Range(0.5f, 0.95f)]
        [SerializeField] private float triggerThreshold = 0.80f;

        [Tooltip("Thời gian cần lò xo bật nảy trở lại vị trí số 0")]
        [SerializeField] private float springBackDuration = 0.25f;

        public event Action OnLeverPulled;

        private bool isLocked;
        private bool isPulling;
        private Coroutine springCoroutine;

        private void Awake()
        {
            if (leverSlider == null)
                leverSlider = GetComponent<Slider>();

            if (leverSlider != null)
            {
                // Cấu hình Slider dọc từ trên xuống dưới
                leverSlider.direction = Slider.Direction.TopToBottom;
                leverSlider.minValue = 0f;
                leverSlider.maxValue = 1f;
                leverSlider.value = 0f;

                leverSlider.onValueChanged.AddListener(HandleSliderValueChanged);
            }
        }

        public void SetLocked(bool locked)
        {
            isLocked = locked;
            if (leverSlider != null)
            {
                leverSlider.interactable = !locked;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (isLocked) return;

            // Dừng coroutine đàn hồi cũ nếu người chơi bất ngờ bấm lại
            if (springCoroutine != null)
            {
                StopCoroutine(springCoroutine);
                springCoroutine = null;
            }
            isPulling = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (isLocked) return;
            isPulling = false;

            // Nếu người chơi thả tay ra trước khi đạt ngưỡng 80% -> Lò xo tự kéo về 0
            if (leverSlider != null && leverSlider.value < triggerThreshold)
            {
                ResetLeverToTop();
            }
        }

        private void HandleSliderValueChanged(float value)
        {
            if (isLocked || !isPulling) return;

            // Khi người chơi kéo chạm mốc 80% trở lên -> Kích hoạt cơ cấu nhả chốt (Trigger)
            if (value >= triggerThreshold)
            {
                isPulling = false;
                TriggerLeverActivation();
            }
        }

        private void TriggerLeverActivation()
        {
            // Bắt đầu chuỗi hoạt ảnh: trượt hết xuống đáy (1.0) rồi lò xo giật mạnh về đỉnh (0.0)
            if (springCoroutine != null)
                StopCoroutine(springCoroutine);

            springCoroutine = StartCoroutine(FullPullAndBounceBackRoutine());
            OnLeverPulled?.Invoke();
        }

        private IEnumerator FullPullAndBounceBackRoutine()
        {
            SetLocked(true);

            // 1. Hạ nhanh xuống hết hành trình (chạm đáy)
            float startVal = leverSlider.value;
            float t = 0f;
            while (t < 0.06f)
            {
                t += Time.unscaledDeltaTime;
                leverSlider.value = Mathf.Lerp(startVal, 1f, t / 0.06f);
                yield return null;
            }
            leverSlider.value = 1f;

            yield return new WaitForSecondsRealtime(0.04f);

            // 2. Lò xo cơ học giật mạnh cần gạt bật ngược trở lại đỉnh (0f)
            float elapsed = 0f;
            while (elapsed < springBackDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float progress = elapsed / springBackDuration;
                // Hiệu ứng giật nảy lò xo (EaseOutBounce nhẹ)
                float curved = 1f - Mathf.Sin(progress * Mathf.PI * 0.5f);
                leverSlider.value = curved;
                yield return null;
            }

            leverSlider.value = 0f;
            springCoroutine = null;
        }

        private void ResetLeverToTop()
        {
            if (springCoroutine != null)
                StopCoroutine(springCoroutine);

            springCoroutine = StartCoroutine(SmoothReturnToTopRoutine());
        }

        private IEnumerator SmoothReturnToTopRoutine()
        {
            float startVal = leverSlider.value;
            float elapsed = 0f;
            float duration = 0.15f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                leverSlider.value = Mathf.Lerp(startVal, 0f, elapsed / duration);
                yield return null;
            }

            leverSlider.value = 0f;
            springCoroutine = null;
        }
    }
}
