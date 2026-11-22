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
    /// - Hỗ trợ cả 2 cách tương tác tự nhiên:
    ///   1. RÊ CHUỘT KÉO XUỐNG: Khi kéo xuống quá ngưỡng triggerThreshold (mặc định 60%), máy sẽ nhả chốt quay.
    ///   2. CLICK CHUỘT TRỰC TIẾP: Người chơi chỉ cần click vào tay cầm cần gạt hoặc thanh ray, cần sẽ tự giật xuống và quay.
    /// - Khóa tương tác khi các cuộn đang xoay hoặc đang chờ phản hồi từ Server.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class CasinoLeverHandle : MonoBehaviour, 
        IPointerDownHandler, 
        IPointerUpHandler, 
        IPointerClickHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler
    {
        [Header("Cấu hình Slider Cần Gạt")]
        [Tooltip("Slider dọc của Unity (sẽ tự động lấy nếu gắn cùng GameObject)")]
        [SerializeField] private Slider leverSlider;

        [Tooltip("Ngưỡng kéo xuống (0.6 = 60%) để kích hoạt quay")]
        [Range(0.3f, 0.95f)]
        [SerializeField] private float triggerThreshold = 0.60f;

        [Tooltip("Thời gian cần lò xo bật nảy trở lại vị trí số 0")]
        [SerializeField] private float springBackDuration = 0.25f;

        [Tooltip("Cho phép click chuột 1 phát là tự động giật cần quay luôn")]
        [SerializeField] private bool allowClickToPull = true;

        public event Action OnLeverPulled;

        private bool isLocked;
        private bool isPulling;
        private Coroutine springCoroutine;

        public bool IsLocked => isLocked;

        private void Awake()
        {
            EnsureSlider();
        }

        private void OnEnable()
        {
            EnsureSlider();
        }

        private void EnsureSlider()
        {
            if (leverSlider == null)
                leverSlider = GetComponent<Slider>();

            if (leverSlider != null)
            {
                leverSlider.direction = Slider.Direction.TopToBottom;
                leverSlider.minValue = 0f;
                leverSlider.maxValue = 1f;

                leverSlider.onValueChanged.RemoveListener(HandleSliderValueChanged);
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
            if (!locked)
            {
                isPulling = false;
            }
        }

        /// <summary>
        /// Khôi phục cần gạt về trạng thái sẵn sàng mở khóa tại đỉnh (0)
        /// </summary>
        public void ResetToDefault()
        {
            if (springCoroutine != null)
            {
                StopCoroutine(springCoroutine);
                springCoroutine = null;
            }
            isPulling = false;
            SetLocked(false);
            if (leverSlider != null)
            {
                leverSlider.interactable = true;
                leverSlider.value = 0f;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (isLocked) return;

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

            if (leverSlider != null && leverSlider.value < triggerThreshold)
            {
                ResetLeverToTop();
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (isLocked || !allowClickToPull) return;

            // Nếu người chơi chỉ click chuột (không cần kéo rê), tự động gạt cần quay luôn!
            PullLeverProgrammatically();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (isLocked) return;
            isPulling = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (isLocked) return;
            isPulling = true;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (isLocked) return;
            isPulling = false;
            if (leverSlider != null && leverSlider.value < triggerThreshold)
            {
                ResetLeverToTop();
            }
        }

        private void HandleSliderValueChanged(float value)
        {
            if (isLocked) return;

            // Khi người chơi kéo chạm mốc ngưỡng trở lên -> Kích hoạt cơ cấu nhả chốt (Trigger)
            if (value >= triggerThreshold)
            {
                PullLeverProgrammatically();
            }
        }

        /// <summary>
        /// Kích hoạt chuỗi hoạt ảnh gạt cần hoàn chỉnh và báo cho CasinoGame quay
        /// </summary>
        public void PullLeverProgrammatically()
        {
            if (isLocked) return;
            isPulling = false;
            TriggerLeverActivation();
        }

        private void TriggerLeverActivation()
        {
            if (springCoroutine != null)
                StopCoroutine(springCoroutine);

            springCoroutine = StartCoroutine(FullPullAndBounceBackRoutine());
            OnLeverPulled?.Invoke();
        }

        private IEnumerator FullPullAndBounceBackRoutine()
        {
            SetLocked(true);

            // 1. Hạ nhanh xuống hết hành trình (chạm đáy)
            if (leverSlider != null)
            {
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
                    float curved = 1f - Mathf.Sin(progress * Mathf.PI * 0.5f);
                    leverSlider.value = curved;
                    yield return null;
                }

                leverSlider.value = 0f;
            }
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
            if (leverSlider != null)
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
            }
            springCoroutine = null;
        }
    }
}
