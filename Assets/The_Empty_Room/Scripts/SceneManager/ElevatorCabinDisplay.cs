using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Lightweight per-elevator component that renders the cabin LED displays using a shared
/// <see cref="ElevatorDisplayConfig"/> ScriptableObject, with optional per-elevator overrides.
/// </summary>
public sealed class ElevatorCabinDisplay : MonoBehaviour
{
    private static readonly string[] DotFrames = { "", ".", "..", "..." };
    private static ElevatorDisplayConfig runtimeFallbackConfig;

    [Header("Shared Config (Single Source of Truth)")]
    [Tooltip("Assign the shared ElevatorDisplayConfig asset here so all elevators share one central setup.")]
    [SerializeField] private ElevatorDisplayConfig config;

    [Header("Per-Elevator Override (Optional)")]
    [Tooltip("EXIT elevators only: enable to override Travel Routes from Config for this specific elevator.")]
    [SerializeField] private bool useCustomTravelOverride = false;
    [SerializeField] private ElevatorDisplayConfig.TravelRouteConfig customTravelOverride =
        new ElevatorDisplayConfig.TravelRouteConfig
        {
            headerText = "LEVEL 0 -> 1",
            directionLabel = "DOWN",
            startFloor = 0,
            endFloor = 1,
            useNegativeSign = false
        };

    [Tooltip("ENTER elevators only: fill to override Arrival Labels from Config for this specific elevator. Leave empty if this prefab is shared across multiple scenes.")]
    [SerializeField] private string customArrivalLabel;

    [Header("Optional Scene TMP References (Leave Empty to Auto-Spawn)")]
    [SerializeField] private TextMeshPro overheadText;
    [SerializeField] private TextMeshPro panelText;

    private Coroutine animationCoroutine;
    private ElevatorDisplayConfig subscribedConfig;

    private ElevatorDisplayConfig ActiveConfig
    {
        get
        {
            if (config != null)
                return config;

            if (runtimeFallbackConfig == null)
                runtimeFallbackConfig = ScriptableObject.CreateInstance<ElevatorDisplayConfig>();

            return runtimeFallbackConfig;
        }
    }

    /// <summary>
    /// Finds an existing <see cref="ElevatorCabinDisplay"/> on or under <paramref name="cabinRoot"/>,
    /// or creates one if none is attached.
    /// </summary>
    public static ElevatorCabinDisplay EnsureOn(Transform cabinRoot, ElevatorDisplayConfig fallbackConfig = null)
    {
        if (cabinRoot == null)
            return null;

        ElevatorCabinDisplay display = cabinRoot.GetComponent<ElevatorCabinDisplay>();
        if (display == null)
            display = cabinRoot.GetComponentInChildren<ElevatorCabinDisplay>(true);

        if (display == null)
            display = cabinRoot.gameObject.AddComponent<ElevatorCabinDisplay>();

        display.Initialize(fallbackConfig);
        return display;
    }

    public void Initialize(ElevatorDisplayConfig fallbackConfig = null)
    {
        if (config == null && fallbackConfig != null)
            config = fallbackConfig;

        BindConfigSubscription();

        ElevatorDisplayConfig cfg = ActiveConfig;

        if (cfg.overheadLayout.enabled && overheadText == null)
            overheadText = FindOrCreateLedText("ElevatorOverheadLED");

        if (cfg.panelLayout.enabled && panelText == null)
            panelText = FindOrCreateLedText("ElevatorPanelLED");

        ApplyLayoutAndStyle();
    }

    private void OnEnable()
    {
        BindConfigSubscription();
    }

    private void OnDisable()
    {
        UnbindConfigSubscription();
        StopAnimation();
    }

    private void BindConfigSubscription()
    {
        if (subscribedConfig == config)
            return;

        UnbindConfigSubscription();

        if (config != null)
        {
            subscribedConfig = config;
            subscribedConfig.Changed += HandleConfigChanged;
        }
    }

    private void UnbindConfigSubscription()
    {
        if (subscribedConfig != null)
        {
            subscribedConfig.Changed -= HandleConfigChanged;
            subscribedConfig = null;
        }
    }

    private void HandleConfigChanged()
    {
        if (overheadText != null || panelText != null)
            ApplyLayoutAndStyle();
    }

    private TextMeshPro FindOrCreateLedText(string objectName)
    {
        Transform existing = transform.Find(objectName);
        GameObject textObj = existing != null ? existing.gameObject : new GameObject(objectName);
        if (existing == null)
            textObj.transform.SetParent(transform, false);

        TextMeshPro tmp = textObj.GetComponent<TextMeshPro>();
        if (tmp == null)
            tmp = textObj.AddComponent<TextMeshPro>();

        textObj.SetActive(false);
        return tmp;
    }

    public void ApplyLayoutAndStyle()
    {
        ElevatorDisplayConfig cfg = ActiveConfig;
        TMP_FontAsset resolvedFont = cfg.ledFont != null ? cfg.ledFont : TMP_Settings.defaultFontAsset;

        if (overheadText != null)
            ApplySlotSettings(overheadText, cfg.overheadLayout, resolvedFont, cfg.textColor);

        if (panelText != null)
            ApplySlotSettings(panelText, cfg.panelLayout, resolvedFont, cfg.textColor);
    }

    private static void ApplySlotSettings(
        TextMeshPro tmp,
        ElevatorDisplayConfig.DisplaySlotSettings settings,
        TMP_FontAsset font,
        Color color)
    {
        RectTransform rect = tmp.rectTransform;
        rect.localPosition = settings.localPosition;
        rect.localRotation = Quaternion.Euler(settings.localEulerAngles);
        rect.localScale = settings.localScale;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = settings.boxSize;

        if (font != null && tmp.font != font)
            tmp.font = font;

        tmp.fontSize = settings.fontSize;
        tmp.lineSpacing = settings.lineSpacing;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;

        MeshRenderer renderer = tmp.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    /// <summary>
    /// Starts animating floor/level movement on an EXIT elevator for <paramref name="targetSceneName"/>.
    /// </summary>
    public void StartTravelDisplay(string targetSceneName, float duration)
    {
        ElevatorDisplayConfig.TravelRouteConfig route = ResolveTravelRoute(targetSceneName);
        StartTravelDisplay(route, duration);
    }

    /// <summary>
    /// Starts animating floor/level movement using an explicit route configuration.
    /// </summary>
    public void StartTravelDisplay(ElevatorDisplayConfig.TravelRouteConfig route, float duration)
    {
        Initialize();
        StopAnimation();

        ElevatorDisplayConfig.TravelRouteConfig activeRoute =
            route ?? ActiveConfig.fallbackTravelRoute ?? new ElevatorDisplayConfig.TravelRouteConfig();

        SetDisplaysVisible(true);
        animationCoroutine = StartCoroutine(AnimateTravelRoutine(activeRoute, Mathf.Max(0.5f, duration)));
    }

    /// <summary>
    /// Shows the arrival indicator on an ENTER elevator when a new scene loads.
    /// </summary>
    public void ShowArrivalDisplay(string overrideLabel = null)
    {
        Initialize();
        StopAnimation();

        ElevatorDisplayConfig cfg = ActiveConfig;
        string levelLabel = ResolveArrivalLabel(overrideLabel);
        string title = string.IsNullOrWhiteSpace(cfg.arrivedTitle) ? string.Empty : cfg.arrivedTitle.Trim();
        string panelContent = string.IsNullOrEmpty(title) || string.Equals(title, levelLabel, StringComparison.OrdinalIgnoreCase)
            ? levelLabel
            : title + "\n" + levelLabel;

        ShowCustomText(levelLabel, panelContent);
    }

    /// <summary>
    /// Displays arbitrary text on the overhead and control panel LEDs (for scripted events, warnings, etc.).
    /// </summary>
    public void ShowCustomText(string overheadContent, string panelContent)
    {
        Initialize();
        StopAnimation();
        SetDisplaysVisible(true);

        ElevatorDisplayConfig cfg = ActiveConfig;

        if (overheadText != null && cfg.overheadLayout.enabled)
            overheadText.text = overheadContent ?? string.Empty;

        if (panelText != null && cfg.panelLayout.enabled)
            panelText.text = panelContent ?? string.Empty;
    }

    public void Hide()
    {
        StopAnimation();
        SetDisplaysVisible(false);
    }

    [ContextMenu("Preview Travel Display")]
    private void ContextPreviewTravel()
    {
        Initialize();
        ElevatorDisplayConfig cfg = ActiveConfig;
        ElevatorDisplayConfig.TravelRouteConfig route = ResolveTravelRoute(string.Empty);
        string floorText = cfg.FormatFloor(route.startFloor, route.useNegativeSign);
        ShowCustomText(
            (route.headerText ?? string.Empty) + "...",
            (route.directionLabel ?? string.Empty) + "\n" + floorText + "\n...");
    }

    [ContextMenu("Preview Arrival Display")]
    private void ContextPreviewArrival()
    {
        ShowArrivalDisplay();
    }

    [ContextMenu("Hide Display")]
    private void ContextHideDisplay()
    {
        Hide();
    }

    private void StopAnimation()
    {
        if (animationCoroutine != null)
        {
            StopCoroutine(animationCoroutine);
            animationCoroutine = null;
        }
    }

    private void SetDisplaysVisible(bool visible)
    {
        ElevatorDisplayConfig cfg = ActiveConfig;

        if (overheadText != null)
            overheadText.gameObject.SetActive(visible && cfg.overheadLayout.enabled);

        if (panelText != null)
            panelText.gameObject.SetActive(visible && cfg.panelLayout.enabled);
    }

    private IEnumerator AnimateTravelRoutine(ElevatorDisplayConfig.TravelRouteConfig route, float duration)
    {
        ElevatorDisplayConfig cfg = ActiveConfig;
        WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.05f, cfg.updateInterval));

        string headerBase = route.headerText ?? string.Empty;
        string directionLabel = route.directionLabel ?? string.Empty;
        string idleDots = string.IsNullOrEmpty(cfg.idleDotsText) ? "---" : cfg.idleDotsText;

        float startTime = Time.time;
        int tick = 0;

        while (true)
        {
            float elapsed = Time.time - startTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            int currentFloor = Mathf.RoundToInt(Mathf.Lerp(route.startFloor, route.endFloor, progress));
            string dots = DotFrames[tick % DotFrames.Length];
            string floorText = cfg.FormatFloor(currentFloor, route.useNegativeSign);

            if (overheadText != null && cfg.overheadLayout.enabled)
                overheadText.text = headerBase + dots;

            if (panelText != null && cfg.panelLayout.enabled)
                panelText.text = directionLabel + "\n" + floorText + "\n" + (dots.Length == 0 ? idleDots : dots);

            if (elapsed >= duration)
                break;

            tick++;
            yield return wait;
        }

        // Hold final destination text until scene transition completes.
        if (overheadText != null && cfg.overheadLayout.enabled)
            overheadText.text = headerBase + "...";

        if (panelText != null && cfg.panelLayout.enabled)
            panelText.text = directionLabel + "\n" + cfg.FormatFloor(route.endFloor, route.useNegativeSign) + "\n...";

        animationCoroutine = null;
    }

    private ElevatorDisplayConfig.TravelRouteConfig ResolveTravelRoute(string targetSceneName)
    {
        if (useCustomTravelOverride && customTravelOverride != null)
            return customTravelOverride;

        return ActiveConfig.ResolveTravelRoute(targetSceneName);
    }

    private string ResolveArrivalLabel(string overrideLabel)
    {
        if (!string.IsNullOrWhiteSpace(overrideLabel))
            return overrideLabel.Trim();

        if (!string.IsNullOrWhiteSpace(customArrivalLabel))
            return customArrivalLabel.Trim();

        return ActiveConfig.ResolveArrivalLabel(SceneManager.GetActiveScene().name);
    }

    private void OnValidate()
    {
        BindConfigSubscription();
        if (overheadText != null || panelText != null)
            ApplyLayoutAndStyle();
    }
}
