using UnityEngine;

namespace TER.MiniGame.ParkingTV.Core
{
    public enum ObstacleShape
    {
        Circle, // Dành cho cọc tiêu tròn (Cone)
        Box     // Dành cho hàng rào, gờ giảm tốc, bức tường dài (Barrier / Fence)
    }

    /// <summary>
    /// Gắn script này vào bất kỳ cọc tiêu, hàng rào hoặc chướng ngại vật nào trong bãi đỗ xe
    /// để xe không bao giờ đi xuyên qua được!
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class ParkingObstacle : MonoBehaviour
    {
        [Header("Hình dáng va chạm")]
        [Tooltip("Circle: Dành cho cọc tiêu tròn\nBox: Dành cho hàng rào chữ nhật dài")]
        [SerializeField] private ObstacleShape shape = ObstacleShape.Circle;

        [Header("Tùy chỉnh kích thước Hitbox")]
        [Tooltip("Tỷ lệ thu phóng vùng cản (0.9 = 90% kích thước hình ảnh để va chạm thật mắt)")]
        [Range(0.2f, 2.0f)]
        [SerializeField] private float hitboxScale = 0.9f;

        private RectTransform rectTransform;

        public ObstacleShape Shape => shape;
        public float HitboxScale => hitboxScale;
        public RectTransform Rect => rectTransform != null ? rectTransform : (rectTransform = GetComponent<RectTransform>());

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
        }

        public void SetShape(ObstacleShape newShape)
        {
            shape = newShape;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            if (rectTransform == null) return;

            Gizmos.color = Color.red;
            Vector3 center = rectTransform.position;
            Vector3 size = new Vector3(
                rectTransform.rect.width * rectTransform.lossyScale.x * hitboxScale,
                rectTransform.rect.height * rectTransform.lossyScale.y * hitboxScale,
                1f
            );

            if (shape == ObstacleShape.Circle)
            {
                float radius = Mathf.Min(size.x, size.y) * 0.5f;
                Gizmos.DrawWireSphere(center, radius);
            }
            else
            {
                Gizmos.DrawWireCube(center, size);
            }
        }
#endif
    }
}

