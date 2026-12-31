using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

/// <summary>
/// Updates a UI Image fill amount or slanted battery fill material to visually represent health.
/// Works identically for both Screen Space (Player) and World Space (Enemy) Canvases.
/// </summary>
public class HealthBarUI : MonoBehaviour
{
    private const string SlantedBatteryShaderName = "TER/UI/SlantedBatteryFill";
    private const float FullVisibleCutoffLeftDrain = -0.05f;
    private const float EmptyCutoffLeftDrain = 1.05f;

    private static readonly int SpriteUVBoundsId = Shader.PropertyToID("_SpriteUVBounds");
    private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
    private static readonly int SlantId = Shader.PropertyToID("_Slant");
    private static readonly int DrainFromLeftId = Shader.PropertyToID("_DrainFromLeft");

    [Header("UI References")]
    [Tooltip("The UI Image component representing the health bar. For legacy mode set Image Type to 'Filled'; for slanted battery mode set Image Type to 'Simple' with BatteryHealthFill material.")]
    [SerializeField] private Image healthFillImage;

    [Tooltip("Drag the parent object containing BOTH background and fill here (must have a CanvasGroup). If left empty, the script will try to find it automatically.")]
    [SerializeField] private CanvasGroup rootCanvasGroup;

    [Header("Battery Slanted Fill")]
    [Tooltip("Enables diagonal battery clipping for slanted segmented battery sprites (such as Battery_1).")]
    [SerializeField] private bool enableBatteryFillMode = false;

    [Tooltip("When enabled, drains bar-by-bar (4 -> 3 -> 2 -> 1 -> 0). Disable for smooth continuous fill along the slanted bar angle.")]
    [SerializeField] private bool useDiscreteBatterySegments = true;

    [Tooltip("When enabled, drains from left to right (keeping the rightmost bars lit). Disable to drain from right to left.")]
    [SerializeField] private bool drainFromLeft = true;

    [Tooltip("Normalized slanted-X gap centers separating the battery bars (calibrated for Battery_1).")]
    [SerializeField] private float[] segmentCutoffs = new float[] { 0.2521f, 0.4876f, 0.7402f };

    [Tooltip("Horizontal UV slant offset per unit vertical UV (du/dv) matching the diagonal cuts in Battery_1.")]
    [SerializeField] private float slantOffset = 0.0986f;

    [Header("Low Health Warning (Battery Mode)")]
    [Tooltip("Tints and gently pulses the remaining bar when health drops to or below the low health threshold.")]
    [SerializeField] private bool enableLowHealthWarning = true;

    [Range(0.05f, 0.5f)]
    [SerializeField] private float lowHealthThreshold = 0.25f;

    [SerializeField] private Color normalFillColor = Color.white;
    [SerializeField] private Color lowHealthColor = new Color(0.95f, 0.2f, 0.2f, 1f);
    [SerializeField] private float lowHealthBlinkSpeed = 4.5f;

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
    private Material runtimeBatteryMaterial;
    private float currentHealthPercent = 1f;

    private void Awake()
    {
        mainCamera = Camera.main;

        if (enableBatteryFillMode)
        {
            EnsureBatteryMaterial();
            ApplyBatteryVisual(currentHealthPercent);
        }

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

        currentHealthPercent = Mathf.Clamp01(percentage);

        if (healthFillImage == null) return;

        if (enableBatteryFillMode)
        {
            EnsureBatteryMaterial();
            ApplyBatteryVisual(currentHealthPercent);
            return;
        }

        healthFillImage.fillAmount = currentHealthPercent;
    }

    private void Update()
    {
        if (!enableBatteryFillMode || !enableLowHealthWarning || healthFillImage == null)
            return;

        if (currentHealthPercent > 0f && currentHealthPercent <= lowHealthThreshold)
        {
            float pulse = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * lowHealthBlinkSpeed));
            Color c = lowHealthColor;
            c.a = lowHealthColor.a * pulse;
            healthFillImage.color = c;
        }
    }

    private void OnDestroy()
    {
        if (runtimeBatteryMaterial != null)
        {
            Destroy(runtimeBatteryMaterial);
            runtimeBatteryMaterial = null;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (!Application.isPlaying || !enableBatteryFillMode || healthFillImage == null)
            return;

        EnsureBatteryMaterial();
        ApplyBatteryVisual(currentHealthPercent);
    }
#endif

    private void EnsureBatteryMaterial()
    {
        if (healthFillImage == null)
            return;

        if (runtimeBatteryMaterial == null)
        {
            Material sourceMaterial = healthFillImage.material;
            if (sourceMaterial != null && sourceMaterial.HasProperty(CutoffId))
            {
                runtimeBatteryMaterial = new Material(sourceMaterial);
            }
            else
            {
                Shader batteryShader = Shader.Find(SlantedBatteryShaderName);
                if (batteryShader != null)
                {
                    runtimeBatteryMaterial = new Material(batteryShader);
                }
            }

            if (runtimeBatteryMaterial != null)
            {
                runtimeBatteryMaterial.name = $"{gameObject.name}_SlantedBatteryRuntimeMat";
                healthFillImage.material = runtimeBatteryMaterial;
            }
        }

        if (runtimeBatteryMaterial != null && healthFillImage.sprite != null)
        {
            Vector4 outerUV = DataUtility.GetOuterUV(healthFillImage.sprite);
            runtimeBatteryMaterial.SetVector(SpriteUVBoundsId, outerUV);
            runtimeBatteryMaterial.SetFloat(SlantId, slantOffset);
            runtimeBatteryMaterial.SetFloat(DrainFromLeftId, drainFromLeft ? 1f : 0f);
        }
    }

    private void ApplyBatteryVisual(float normalizedHealth)
    {
        if (healthFillImage == null)
            return;

        if (runtimeBatteryMaterial == null)
        {
            // Fallback if the custom shader is unavailable.
            healthFillImage.fillAmount = normalizedHealth;
            return;
        }

        float cutoff = ComputeSlantedCutoff(normalizedHealth);
        runtimeBatteryMaterial.SetFloat(SlantId, slantOffset);
        runtimeBatteryMaterial.SetFloat(DrainFromLeftId, drainFromLeft ? 1f : 0f);
        runtimeBatteryMaterial.SetFloat(CutoffId, cutoff);

        bool isLowHealth = enableLowHealthWarning && normalizedHealth > 0f && normalizedHealth <= lowHealthThreshold;
        healthFillImage.color = isLowHealth ? lowHealthColor : normalFillColor;
    }

    private float ComputeSlantedCutoff(float normalizedHealth)
    {
        int gapCount = segmentCutoffs != null ? segmentCutoffs.Length : 0;
        int segmentCount = gapCount + 1;

        if (useDiscreteBatterySegments && segmentCount > 1)
        {
            // Keep at least 1 bar visible while the player is still alive (> 0 HP).
            int activeSegments = normalizedHealth <= 0f
                ? 0
                : Mathf.Clamp(Mathf.CeilToInt(normalizedHealth * segmentCount), 1, segmentCount);

            if (drainFromLeft)
            {
                if (activeSegments >= segmentCount) return FullVisibleCutoffLeftDrain;
                if (activeSegments <= 0) return EmptyCutoffLeftDrain;
                int gapIndex = (segmentCount - 1) - activeSegments;
                return segmentCutoffs[gapIndex];
            }
            else
            {
                if (activeSegments >= segmentCount) return EmptyCutoffLeftDrain;
                if (activeSegments <= 0) return FullVisibleCutoffLeftDrain;
                int gapIndex = activeSegments - 1;
                return segmentCutoffs[gapIndex];
            }
        }

        // Smooth continuous fill mapped piecewise-linearly through the exact diagonal gap knots
        // so milestone percentages (25%, 50%, 75%) align cleanly with the bar gaps.
        float progress = drainFromLeft ? (1f - normalizedHealth) : normalizedHealth;
        if (progress <= 0f) return FullVisibleCutoffLeftDrain;
        if (progress >= 1f) return EmptyCutoffLeftDrain;

        if (gapCount == 0)
            return Mathf.Lerp(FullVisibleCutoffLeftDrain, EmptyCutoffLeftDrain, progress);

        float scaled = progress * segmentCount;
        int interval = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, segmentCount - 1);
        float t = scaled - interval;

        float startKnot = interval == 0 ? FullVisibleCutoffLeftDrain : segmentCutoffs[interval - 1];
        float endKnot = interval == segmentCount - 1 ? EmptyCutoffLeftDrain : segmentCutoffs[interval];
        return Mathf.Lerp(startKnot, endKnot, t);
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