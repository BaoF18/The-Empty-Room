using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Điều khiển hoạt ảnh cuộn quay và dừng chính xác của một cột (Reel) trên máy Casino.
    /// </summary>
    public class CasinoReel : MonoBehaviour
    {
        [Header("Giao diện các ô Symbol")]
        [Tooltip("Ô hiển thị biểu tượng phía trên")]
        [SerializeField] private Image topSymbolImage;

        [Tooltip("Ô hiển thị biểu tượng chính giữa (Hàng Payline trúng thưởng)")]
        [SerializeField] private Image centerSymbolImage;

        [Tooltip("Ô hiển thị biểu tượng phía dưới")]
        [SerializeField] private Image bottomSymbolImage;

        [Header("Cấu hình hoạt ảnh")]
        [Tooltip("Tốc độ chuyển đổi biểu tượng khi đang quay nhanh (giây mỗi frame)")]
        [SerializeField] private float fastSpinInterval = 0.05f;

        [Tooltip("Độ giật/nảy nhẹ khi phanh lại vị trí trung tâm")]
        [SerializeField] private float bounceDuration = 0.15f;

        private List<CasinoSymbolDefinition> availableSymbols = new List<CasinoSymbolDefinition>();
        private Coroutine spinCoroutine;
        private CasinoSymbolDefinition currentCenterSymbol;

        public CasinoSymbolDefinition CurrentCenterSymbol => currentCenterSymbol;
        public bool IsSpinning { get; private set; }

        public void Initialize(List<CasinoSymbolDefinition> symbols)
        {
            availableSymbols = symbols;
            if (availableSymbols != null && availableSymbols.Count > 0)
            {
                // Khởi tạo hình ảnh ngẫu nhiên ban đầu
                SetSymbol(topSymbolImage, GetRandomSymbol());
                currentCenterSymbol = GetRandomSymbol();
                SetSymbol(centerSymbolImage, currentCenterSymbol);
                SetSymbol(bottomSymbolImage, GetRandomSymbol());
            }
        }

        /// <summary>
        /// Bắt đầu quay và hãm phanh dừng lại đúng biểu tượng chỉ định tại ô chính giữa.
        /// </summary>
        public void SpinTo(CasinoSymbolDefinition targetSymbol, float spinDuration, Action onStopped)
        {
            if (spinCoroutine != null)
                StopCoroutine(spinCoroutine);

            spinCoroutine = StartCoroutine(SpinRoutine(targetSymbol, spinDuration, onStopped));
        }

        private IEnumerator SpinRoutine(CasinoSymbolDefinition targetSymbol, float spinDuration, Action onStopped)
        {
            IsSpinning = true;
            float elapsed = 0f;

            // Giai đoạn quay nhanh: liên tục xáo trộn biểu tượng tạo cảm giác cuộn tít
            while (elapsed < spinDuration)
            {
                SetSymbol(topSymbolImage, GetRandomSymbol());
                SetSymbol(centerSymbolImage, GetRandomSymbol());
                SetSymbol(bottomSymbolImage, GetRandomSymbol());

                elapsed += fastSpinInterval;
                yield return new WaitForSecondsRealtime(fastSpinInterval);
            }

            // Giai đoạn phanh và dừng chuẩn vào ô mục tiêu
            currentCenterSymbol = targetSymbol;
            SetSymbol(topSymbolImage, GetRandomSymbol());
            SetSymbol(centerSymbolImage, targetSymbol);
            SetSymbol(bottomSymbolImage, GetRandomSymbol());

            // Hiệu ứng giật nhẹ (bounce) tạo cảm giác cơ học máy slot
            if (centerSymbolImage != null)
            {
                Transform t = centerSymbolImage.transform;
                Vector3 originalScale = Vector3.one;
                Vector3 punchScale = new Vector3(1.15f, 0.85f, 1f);

                float bounceTime = 0f;
                while (bounceTime < bounceDuration)
                {
                    bounceTime += Time.unscaledDeltaTime;
                    float progress = bounceTime / bounceDuration;
                    t.localScale = Vector3.Lerp(punchScale, originalScale, progress);
                    yield return null;
                }
                t.localScale = originalScale;
            }

            IsSpinning = false;
            spinCoroutine = null;
            onStopped?.Invoke();
        }

        private void SetSymbol(Image img, CasinoSymbolDefinition symbol)
        {
            if (img != null && symbol != null && symbol.icon != null)
            {
                img.sprite = symbol.icon;
                img.color = Color.white;
            }
        }

        private CasinoSymbolDefinition GetRandomSymbol()
        {
            if (availableSymbols == null || availableSymbols.Count == 0)
                return null;
            return availableSymbols[UnityEngine.Random.Range(0, availableSymbols.Count)];
        }
    }
}

