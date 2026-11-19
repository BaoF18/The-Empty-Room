using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Điều khiển hoạt ảnh cuộn quay và dừng chính xác của một cột (Reel) trên máy Casino.
    /// Tự động loại bỏ các symbol lỗi hoặc thiếu icon, đảm bảo tuyệt đối không bị hiện ô vuông trắng.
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

        private void Awake()
        {
            AutoResolveImageReferences();
        }

        private void AutoResolveImageReferences()
        {
            if (topSymbolImage == null || centerSymbolImage == null || bottomSymbolImage == null)
            {
                Image[] childImages = GetComponentsInChildren<Image>(true);
                // Lọc bỏ image của chính container nếu có
                List<Image> itemImages = new List<Image>();
                foreach (var img in childImages)
                {
                    if (img.gameObject != gameObject)
                    {
                        itemImages.Add(img);
                    }
                }

                if (itemImages.Count >= 3)
                {
                    if (topSymbolImage == null) topSymbolImage = itemImages[0];
                    if (centerSymbolImage == null) centerSymbolImage = itemImages[1];
                    if (bottomSymbolImage == null) bottomSymbolImage = itemImages[2];
                }
            }
        }

        public void Initialize(List<CasinoSymbolDefinition> symbols)
        {
            AutoResolveImageReferences();

            availableSymbols = new List<CasinoSymbolDefinition>();
            if (symbols != null)
            {
                foreach (var sym in symbols)
                {
                    if (sym != null && sym.icon != null)
                    {
                        availableSymbols.Add(sym);
                    }
                }
            }

            if (availableSymbols.Count > 0)
            {
                // Khởi tạo hình ảnh ban đầu
                SetSymbol(topSymbolImage, GetRandomSymbol());
                currentCenterSymbol = GetRandomSymbol();
                SetSymbol(centerSymbolImage, currentCenterSymbol);
                SetSymbol(bottomSymbolImage, GetRandomSymbol());
            }
            else
            {
                // Nếu chưa có symbol hợp lệ, ẩn tạm màu trắng
                SetSymbol(topSymbolImage, null);
                SetSymbol(centerSymbolImage, null);
                SetSymbol(bottomSymbolImage, null);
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
            if (img == null) return;

            if (symbol != null && symbol.icon != null)
            {
                img.sprite = symbol.icon;
                img.color = Color.white;
                img.enabled = true;
            }
            else
            {
                img.color = Color.clear; // Không để lộ ô vuông màu trắng mặc định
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
