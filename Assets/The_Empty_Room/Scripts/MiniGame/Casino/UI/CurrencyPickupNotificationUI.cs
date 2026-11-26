using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Điều khiển khung UI thông báo nhặt tiền tệ ở cạnh trái màn hình (Hoạt ảnh kiểu PUBG Mobile Killfeed - Phương án A).
    /// - Chuẩn hóa: Luôn giữ ĐÚNG vị trí (AnchoredPosition) và kích thước (LocalScale) mà bạn đã thiết kế trong Inspector.
    /// - Khi nhặt: Trượt nhẹ từ bên trái vào đúng vị trí thiết kế, hiển thị icon và số lượng.
    /// - Cơ chế Cộng dồn (Option A): Nếu nhặt liên tiếp, số lượng tự nảy số (+1 -> +2 -> +3...) và reset thời gian hiển thị.
    /// - Kết thúc: Trôi nhẹ lên trên và mờ dần (Float Up & Fade Out) rồi tự ẩn.
    /// </summary>
    public class CurrencyPickupNotificationUI : MonoBehaviour
    {
        [Header("Bộ lọc Tiền tệ")]
        [Tooltip("Key PlayerPrefs cần hiển thị (để trống nếu muốn nhận thông báo của mọi loại tiền tệ)")]
        [SerializeField] private string targetPlayerPrefsKey = "Player_Coins";

        [Header("Các thành phần UI trên khung")]
        [Tooltip("RectTransform của khung thông báo (để trống script sẽ tự lấy trên chính nó)")]
        [SerializeField] private RectTransform notificationBox;

        [Tooltip("CanvasGroup để làm hiệu ứng mờ dần (tự thêm nếu thiếu)")]
        [SerializeField] private CanvasGroup canvasGroup;

        [Tooltip("Image hiển thị icon tiền tệ lấy từ ItemDefinition")]
        [SerializeField] private Image iconImage;

        [Tooltip("TextMeshPro hiển thị số lượng (vd: +1, +5)")]
        [SerializeField] private TMP_Text amountTextTMP;
        [SerializeField] private Text amountTextUI;

        [Tooltip("TextMeshPro hiển thị tên tiền tệ (tùy chọn)")]
        [SerializeField] private TMP_Text nameTextTMP;
        [SerializeField] private Text nameTextUI;

        [Header("Vị trí và Kích thước Chuẩn (Target Transform)")]
        [Tooltip("Tự động lưu vị trí và scale mà bạn đã thiết kế trong Inspector")]
        [SerializeField] private bool autoCaptureFromInspector = true;

        [Tooltip("Vị trí chuẩn của khung khi hiển thị trên màn hình")]
        [SerializeField] private Vector2 targetAnchoredPosition;

        [Tooltip("Scale chuẩn của khung theo đúng thiết kế của bạn")]
        [SerializeField] private Vector3 targetScale = Vector3.one;

        [Header("Cấu hình Hoạt ảnh (Animation)")]
        [Tooltip("Khoảng cách trượt vào từ mép trái (pixel)")]
        [SerializeField] private float slideDistance = 60f;

        [Tooltip("Thời gian trượt vào (giây)")]
        [SerializeField] private float slideInDuration = 0.22f;

        [Tooltip("Thời gian dừng hiển thị trên màn hình trước khi mờ dần (giây)")]
        [SerializeField] private float holdDuration = 1.3f;

        [Tooltip("Khoảng cách trôi lên trên khi mờ dần (pixel)")]
        [SerializeField] private float floatUpDistance = 30f;

        [Tooltip("Thời gian mờ dần và bay lên (giây)")]
        [SerializeField] private float fadeOutDuration = 0.35f;

        [Tooltip("Độ nảy nhẹ (nhân với scale gốc) khi nhặt cộng dồn")]
        [SerializeField] private float punchScaleMultiplier = 1.15f;

        private Coroutine activeAnimRoutine;
        private Coroutine punchRoutine;
        private int currentStackedAmount = 0;
        private float currentHoldTimer = 0f;
        private bool isShowing = false;

        private void Awake()
        {
            if (notificationBox == null)
            {
                notificationBox = GetComponent<RectTransform>();
            }

            if (canvasGroup == null)
            {
                if (notificationBox != null)
                {
                    canvasGroup = notificationBox.GetComponent<CanvasGroup>();
                    if (canvasGroup == null)
                        canvasGroup = notificationBox.gameObject.AddComponent<CanvasGroup>();
                }
                else
                {
                    canvasGroup = GetComponent<CanvasGroup>();
                    if (canvasGroup == null)
                        canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            // Ghi nhớ vị trí và scale chuẩn theo thiết kế của bạn trong Inspector
            CaptureOriginalTransform();
        }

        private void CaptureOriginalTransform()
        {
            if (notificationBox != null)
            {
                if (autoCaptureFromInspector || targetScale == Vector3.zero)
                {
                    targetAnchoredPosition = notificationBox.anchoredPosition;
                    targetScale = notificationBox.localScale;
                }
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (autoCaptureFromInspector && notificationBox != null && !Application.isPlaying)
            {
                targetAnchoredPosition = notificationBox.anchoredPosition;
                targetScale = notificationBox.localScale;
            }
        }
#endif

        private void Start()
        {
            // Mặc định ẩn hoàn toàn khi bắt đầu chơi game và giữ đúng scale/vị trí chuẩn
            HideImmediate();
        }

        private void OnEnable()
        {
            CoinPickup.OnCurrencyPickedUp += HandleCurrencyPickedUp;
            TER.Items.ItemPickup.OnItemPickedUp += HandleCurrencyPickedUp;
        }

        private void OnDisable()
        {
            CoinPickup.OnCurrencyPickedUp -= HandleCurrencyPickedUp;
            TER.Items.ItemPickup.OnItemPickedUp -= HandleCurrencyPickedUp;
        }

        private void HandleCurrencyPickedUp(string key, int amount, Sprite icon, string displayName)
        {
            // Kiểm tra bộ lọc nếu có
            if (!string.IsNullOrEmpty(targetPlayerPrefsKey) && key != targetPlayerPrefsKey)
            {
                return;
            }

            // Gán Icon từ ItemDefinition
            if (iconImage != null)
            {
                if (icon != null)
                {
                    iconImage.sprite = icon;
                    iconImage.gameObject.SetActive(true);
                }
                else
                {
                    iconImage.gameObject.SetActive(false);
                }
            }

            // Gán tên nếu có text
            if (nameTextTMP != null) nameTextTMP.text = displayName;
            if (nameTextUI != null) nameTextUI.text = displayName;

            if (isShowing)
            {
                // PHƯƠNG ÁN A: Đang hiện thì cộng dồn số lượng và nảy số
                currentStackedAmount += amount;
                UpdateAmountDisplay(currentStackedAmount);
                currentHoldTimer = holdDuration; // Reset thời gian đếm ngược

                if (punchRoutine != null) StopCoroutine(punchRoutine);
                punchRoutine = StartCoroutine(PunchScaleRoutine());
            }
            else
            {
                // Bắt đầu chuỗi hiển thị mới
                currentStackedAmount = amount;
                UpdateAmountDisplay(currentStackedAmount);

                if (activeAnimRoutine != null) StopCoroutine(activeAnimRoutine);
                activeAnimRoutine = StartCoroutine(ShowNotificationSequence());
            }
        }

        private void UpdateAmountDisplay(int amount)
        {
            string formatted = $"+{amount}";
            if (amountTextTMP != null) amountTextTMP.text = formatted;
            if (amountTextUI != null) amountTextUI.text = formatted;
        }

        private IEnumerator ShowNotificationSequence()
        {
            isShowing = true;
            notificationBox.gameObject.SetActive(true);
            notificationBox.localScale = targetScale; // Giữ chuẩn scale theo thiết kế

            // 1. Giai đoạn Trượt vào từ mép trái đến đúng targetAnchoredPosition
            Vector2 startPos = new Vector2(targetAnchoredPosition.x - slideDistance, targetAnchoredPosition.y);
            notificationBox.anchoredPosition = startPos;
            canvasGroup.alpha = 0f;

            float elapsed = 0f;
            while (elapsed < slideInDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / slideInDuration);
                // EaseOutQuad làm chuyển động êm
                float ease = 1f - (1f - t) * (1f - t);

                notificationBox.anchoredPosition = Vector2.Lerp(startPos, targetAnchoredPosition, ease);
                canvasGroup.alpha = Mathf.Lerp(0f, 1f, ease);
                yield return null;
            }

            // Cố định tại ĐÚNG vị trí bạn thiết kế
            notificationBox.anchoredPosition = targetAnchoredPosition;
            canvasGroup.alpha = 1f;

            // 2. Giai đoạn Dừng hiển thị (Hold), hỗ trợ cộng dồn thời gian
            currentHoldTimer = holdDuration;
            while (currentHoldTimer > 0f)
            {
                currentHoldTimer -= Time.unscaledDeltaTime;
                yield return null;
            }

            // 3. Giai đoạn Bay lên trên và mờ dần (Float Up & Fade Out)
            Vector2 targetUpPos = new Vector2(targetAnchoredPosition.x, targetAnchoredPosition.y + floatUpDistance);
            elapsed = 0f;
            while (elapsed < fadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOutDuration);
                float ease = t * t; // EaseInQuad

                notificationBox.anchoredPosition = Vector2.Lerp(targetAnchoredPosition, targetUpPos, ease);
                canvasGroup.alpha = Mathf.Lerp(1f, 0f, ease);
                yield return null;
            }

            HideImmediate();
            isShowing = false;
            activeAnimRoutine = null;
        }

        private IEnumerator PunchScaleRoutine()
        {
            Vector3 punchTarget = targetScale * punchScaleMultiplier;
            float t = 0f;
            float duration = 0.08f;

            // Nảy to lên từ targetScale
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                notificationBox.localScale = Vector3.Lerp(targetScale, punchTarget, t / duration);
                yield return null;
            }

            // Thu nhỏ về lại targetScale
            t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                notificationBox.localScale = Vector3.Lerp(punchTarget, targetScale, t / duration);
                yield return null;
            }

            notificationBox.localScale = targetScale;
            punchRoutine = null;
        }

        private void HideImmediate()
        {
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (notificationBox != null)
            {
                notificationBox.anchoredPosition = targetAnchoredPosition;
                notificationBox.localScale = targetScale; // Khôi phục đúng scale gốc
                notificationBox.gameObject.SetActive(false);
            }
            currentStackedAmount = 0;
            isShowing = false;
        }
    }
}
