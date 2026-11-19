using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Updates a UI Image fill amount to visually represent health.
/// Works identically for both Screen Space (Player) and World Space (Enemy) Canvases.
/// </summary>
public class HealthBarUI : MonoBehaviour
{
    [Header("UI References")]
    [Tooltip("The UI Image component representing the health bar. Image Type must be set to 'Filled'.")]
    [SerializeField] private Image healthFillImage;

    [Tooltip("Drag the parent object containing BOTH background and fill here (must have a CanvasGroup). If left empty, the script will try to find it automatically.")]
    [SerializeField] private CanvasGroup rootCanvasGroup;

    [Header("Stealth & Visibility (World Space Only)")]
    [Tooltip("Enable this ONLY for enemies. If false, the health bar is always visible (used for the Player HUD).")]
    [SerializeField] private bool enableStealthVisibility = false;

    [Tooltip("Maximum distance from the camera for the health bar to be visible.")]
    [SerializeField] private float maxVisibilityDistance = 5f;

    [Tooltip("Required alignment (Dot Product) between the camera's forward vector and the direction to the UI. (1 = center, 0.85 = focused)")]
    [Range(0.5f, 1f)]
    [SerializeField] private float lookThreshold = 0.85f;

    [Tooltip("Layers that block the line of sight (e.g., Default, Wall). Do NOT include the Enemy layer.")]
    [SerializeField] private LayerMask obstacleLayers;

    private Camera mainCamera;

    private void Awake()
    {
        mainCamera = Camera.main;

        if (enableStealthVisibility)
        {
            if (rootCanvasGroup == null)
            {
                // Tự động quét tìm CanvasGroup ở các object bọc ngoài (VD: HealthBackground)
                rootCanvasGroup = GetComponentInParent<CanvasGroup>();

                // Nếu cha không có, tự động tạo mới tại object hiện tại
                if (rootCanvasGroup == null)
                {
                    rootCanvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            // Tắt UI của quái lúc mới spawn để tránh bị giật hình (pop-in)
            SetVisibility(false);
        }
    }

    private void Start()
    {
        // Trong chế độ Multiplayer: Thanh máu HUD Screen Space chỉ được render trên chính máy của Local Player
        if (!enableStealthVisibility)
        {
            var netObj = GetComponentInParent<Unity.Netcode.NetworkObject>();
            if (netObj != null && Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
            {
                if (!netObj.IsOwner)
                {
                    Canvas parentCanvas = GetComponentInParent<Canvas>();
                    if (parentCanvas != null && parentCanvas.renderMode != RenderMode.WorldSpace)
                    {
                        parentCanvas.gameObject.SetActive(false);
                    }
                    else
                    {
                        gameObject.SetActive(false);
                    }
                    enabled = false;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Updates the visual fill of the health bar. 
    /// This method is designed to be called directly from a HealthComponent's UnityEvent via the Inspector.
    /// </summary>
    /// <param name="percentage">A normalized float value between 0.0 and 1.0.</param>
    public void UpdateHealthFill(float percentage)
    {
        // Nếu không phải đối tượng active hoặc là Remote Player thì không cập nhật
        if (!isActiveAndEnabled && !enableStealthVisibility) return;

        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = Mathf.Clamp01(percentage);
        }
    }

    private void LateUpdate()
    {
        // Bỏ qua toàn bộ tính toán tàng hình nếu đây là thanh máu của Player (HUD)
        if (!enableStealthVisibility || mainCamera == null) return;

        // Lấy tâm xoay là object cha để xoay CẢ background và fill
        Transform targetTransform = rootCanvasGroup != null ? rootCanvasGroup.transform : transform;

        // 1. Billboard Effect: Xoay toàn bộ UI đối diện với Camera
        targetTransform.forward = mainCamera.transform.forward;

        // 2. Distance Check: Nếu đứng quá xa thì tắt luôn cho nhẹ máy
        float distanceToPlayer = Vector3.Distance(mainCamera.transform.position, targetTransform.position);
        if (distanceToPlayer > maxVisibilityDistance)
        {
            SetVisibility(false);
            return;
        }

        // 3. Look Direction Check (Dot Product): Kiểm tra xem tâm nhìn của Player có đang rọi vào quái không
        Vector3 directionToUI = (targetTransform.position - mainCamera.transform.position).normalized;
        float lookAlignment = Vector3.Dot(mainCamera.transform.forward, directionToUI);

        if (lookAlignment >= lookThreshold)
        {
            // 4. Line of Sight Check (Raycast): Đảm bảo không có bức tường nào chắn giữa Camera và Quái
            if (!Physics.Raycast(mainCamera.transform.position, directionToUI, distanceToPlayer, obstacleLayers))
            {
                SetVisibility(true);
            }
            else
            {
                SetVisibility(false); // Bị vật cản che khuất
            }
        }
        else
        {
            SetVisibility(false); // Player không nhìn trực diện
        }
    }

    /// <summary>
    /// Toggles the CanvasGroup alpha to show or hide the entire health bar smoothly.
    /// </summary>
    private void SetVisibility(bool isVisible)
    {
        if (rootCanvasGroup != null)
        {
            rootCanvasGroup.alpha = isVisible ? 1f : 0f;
        }
    }
}