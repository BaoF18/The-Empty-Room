using System;
using UnityEngine;
using UnityEngine.UI;
using TER.MiniGame.ParkingTV.Core;

namespace TER.MiniGame.ParkingTV.UI
{
    /// <summary>
    /// Vùng ô đỗ xe vạch vàng:
    /// - Khi xe đi vào trong ô và dừng hẳn: Đổi màu vạch viền sang XANH LÁ
    /// - Đếm ngược giữ yên đủ 1.0 giây (với thanh tiến độ tròn hoặc thanh trượt)
    /// - Nếu xe nhấn ga chạy ra ngoài trước 1 giây: Reset lại màu Vàng
    /// - Hoàn thành đỗ xe: Kích hoạt sự kiện OnParkingSuccess
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class ParkingSlotTrigger : MonoBehaviour
    {
        [Header("Tham chiếu Xe")]
        [SerializeField] private TopDownCarController carController;

        [Header("Hình ảnh viền ô đỗ xe")]
        [Tooltip("Image hiển thị viền ô đỗ (vạch vàng/xanh lá)")]
        [SerializeField] private Image slotBorderImage;

        [Tooltip("Màu viền khi chưa đỗ / đang căn chỉnh (Màu Vàng)")]
        [SerializeField] private Color defaultYellowColor = new Color(1f, 0.92f, 0.23f, 1f);

        [Tooltip("Màu viền khi đã lọt vào ô và giữ yên (Màu Xanh Lá Rực Rỡ)")]
        [SerializeField] private Color successGreenColor = new Color(0.25f, 0.95f, 0.35f, 1f);

        [Header("Thanh tiến độ đếm ngược 1 giây")]
        [Tooltip("Image hiển thị tiến độ 1 giây (FillAmount hoặc slider, có thể null nếu không dùng)")]
        [SerializeField] private Image progressFillImage;

        [Tooltip("Thời gian giữ yên trong ô để hoàn thành (mặc định 1 giây)")]
        [SerializeField] private float requiredHoldTime = 1.0f;

        [Tooltip("Khoảng cách tối đa từ tâm xe tới tâm ô để tính là đỗ gọn")]
        [SerializeField] private float acceptableCenterDistance = 45f;

        private RectTransform slotRect;
        private float currentHoldTimer = 0f;
        private bool isCompleted = false;

        public event Action OnParkingSuccess;
        public float HoldProgress => Mathf.Clamp01(currentHoldTimer / requiredHoldTime);

        private void Awake()
        {
            slotRect = GetComponent<RectTransform>();
            ResetSlot();
        }

        private void Update()
        {
            if (isCompleted || carController == null) return;

            bool isInside = IsCarInsideSlot();

            if (isInside && carController.IsStationary)
            {
                // Xe đã vào ô và đang giữ yên
                slotBorderImage.color = successGreenColor;

                currentHoldTimer += Time.deltaTime;
                if (progressFillImage != null)
                {
                    progressFillImage.gameObject.SetActive(true);
                    progressFillImage.fillAmount = currentHoldTimer / requiredHoldTime;
                }

                if (currentHoldTimer >= requiredHoldTime)
                {
                    isCompleted = true;
                    OnParkingSuccess?.Invoke();
                }
            }
            else
            {
                // Xe chưa vào hoặc đang chuyển động nhấn ga ra ngoài
                currentHoldTimer = Mathf.MoveTowards(currentHoldTimer, 0f, Time.deltaTime * 3f);
                slotBorderImage.color = defaultYellowColor;

                if (progressFillImage != null)
                {
                    progressFillImage.fillAmount = currentHoldTimer / requiredHoldTime;
                    if (currentHoldTimer <= 0.01f)
                    {
                        progressFillImage.gameObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>
        /// Kiểm tra xe có nằm gọn bên trong ô đỗ xe hay không
        /// </summary>
        public bool IsCarInsideSlot()
        {
            if (carController == null || slotRect == null) return false;

            Vector2 carPos = carController.CarRect.anchoredPosition;
            Vector2 slotPos = slotRect.anchoredPosition;

            float dist = Vector2.Distance(carPos, slotPos);
            if (dist > acceptableCenterDistance) return false;

            // Kiểm tra góc đỗ có tương đối thẳng hàng với ô không (+-45 độ)
            float carAngle = carController.CarRect.localEulerAngles.z % 180f;
            float slotAngle = slotRect.localEulerAngles.z % 180f;
            float angleDiff = Mathf.Abs(Mathf.DeltaAngle(carAngle, slotAngle));

            return angleDiff < 50f;
        }

        public void ResetSlot()
        {
            isCompleted = false;
            currentHoldTimer = 0f;
            if (slotBorderImage != null)
            {
                slotBorderImage.color = defaultYellowColor;
            }
            if (progressFillImage != null)
            {
                progressFillImage.fillAmount = 0f;
                progressFillImage.gameObject.SetActive(false);
            }
        }

        public void SetCarController(TopDownCarController car)
        {
            carController = car;
        }
    }
}

