using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Event-driven UI controller for graphic settings (attached to DetailContainerGraphic).
/// Uses Unity UI event listeners instead of Update() and syncs with GraphicManager.
/// </summary>
public class GraphicSettingUI : MonoBehaviour
{
    [Header("Manager Reference (Optional)")]
    [Tooltip("Leave empty to automatically use GraphicManager.Instance.")]
    [SerializeField] private GraphicManager graphicManager;

    [Header("Camera Effects Toggles")]
    [SerializeField] private Toggle allCameraEffectsToggle;
    [SerializeField] private Toggle lensDistortionToggle;
    [SerializeField] private Toggle vignetteToggle;
    [SerializeField] private Toggle chromaticAberrationToggle;
    [SerializeField] private Toggle filmGrainToggle;

    [Header("Brightness (Exposure)")]
    [SerializeField] private Slider exposureSlider;
    [SerializeField] private TMP_Text exposureValueText;

    [Header("Reset")]
    [SerializeField] private Button resetDefaultButton;

    private GraphicManager Manager
    {
        get
        {
            if (graphicManager == null)
            {
                graphicManager = GraphicManager.Instance;
            }
            return graphicManager;
        }
    }

    private void Awake()
    {
        BindUIEvents();
    }

    private void OnEnable()
    {
        RefreshUI();
    }

    private void OnDestroy()
    {
        UnbindUIEvents();
    }

    private void BindUIEvents()
    {
        if (allCameraEffectsToggle != null)
        {
            allCameraEffectsToggle.onValueChanged.AddListener(OnAllCameraEffectsChanged);
        }

        if (lensDistortionToggle != null)
        {
            lensDistortionToggle.onValueChanged.AddListener(OnLensDistortionChanged);
        }

        if (vignetteToggle != null)
        {
            vignetteToggle.onValueChanged.AddListener(OnVignetteChanged);
        }

        if (chromaticAberrationToggle != null)
        {
            chromaticAberrationToggle.onValueChanged.AddListener(OnChromaticAberrationChanged);
        }

        if (filmGrainToggle != null)
        {
            filmGrainToggle.onValueChanged.AddListener(OnFilmGrainChanged);
        }

        if (exposureSlider != null)
        {
            exposureSlider.onValueChanged.AddListener(OnExposureSliderChanged);
        }

        if (resetDefaultButton != null)
        {
            resetDefaultButton.onClick.AddListener(OnResetDefaultClicked);
        }
    }

    private void UnbindUIEvents()
    {
        if (allCameraEffectsToggle != null)
        {
            allCameraEffectsToggle.onValueChanged.RemoveListener(OnAllCameraEffectsChanged);
        }

        if (lensDistortionToggle != null)
        {
            lensDistortionToggle.onValueChanged.RemoveListener(OnLensDistortionChanged);
        }

        if (vignetteToggle != null)
        {
            vignetteToggle.onValueChanged.RemoveListener(OnVignetteChanged);
        }

        if (chromaticAberrationToggle != null)
        {
            chromaticAberrationToggle.onValueChanged.RemoveListener(OnChromaticAberrationChanged);
        }

        if (filmGrainToggle != null)
        {
            filmGrainToggle.onValueChanged.RemoveListener(OnFilmGrainChanged);
        }

        if (exposureSlider != null)
        {
            exposureSlider.onValueChanged.RemoveListener(OnExposureSliderChanged);
        }

        if (resetDefaultButton != null)
        {
            resetDefaultButton.onClick.RemoveListener(OnResetDefaultClicked);
        }
    }

    /// <summary>
    /// Syncs all UI controls with the current values in GraphicManager without triggering change events.
    /// </summary>
    public void RefreshUI()
    {
        GraphicManager manager = Manager;
        if (manager == null)
        {
            Debug.LogWarning("[GraphicSettingUI] GraphicManager instance not found in scene.", this);
            return;
        }

        if (lensDistortionToggle != null)
        {
            lensDistortionToggle.SetIsOnWithoutNotify(manager.IsLensDistortionEnabled);
        }

        if (vignetteToggle != null)
        {
            vignetteToggle.SetIsOnWithoutNotify(manager.IsVignetteEnabled);
        }

        if (chromaticAberrationToggle != null)
        {
            chromaticAberrationToggle.SetIsOnWithoutNotify(manager.IsChromaticAberrationEnabled);
        }

        if (filmGrainToggle != null)
        {
            filmGrainToggle.SetIsOnWithoutNotify(manager.IsFilmGrainEnabled);
        }

        if (allCameraEffectsToggle != null)
        {
            allCameraEffectsToggle.SetIsOnWithoutNotify(manager.AreAnyCameraEffectsEnabled);
        }

        if (exposureSlider != null)
        {
            exposureSlider.minValue = manager.MinExposureCompensation;
            exposureSlider.maxValue = manager.MaxExposureCompensation;
            exposureSlider.SetValueWithoutNotify(manager.ExposureCompensation);
        }

        UpdateExposureValueText(manager.ExposureCompensation);
    }

    private void OnAllCameraEffectsChanged(bool isOn)
    {
        GraphicManager manager = Manager;
        if (manager == null) return;

        manager.SetAllCameraEffectsEnabled(isOn);

        // Sync all 4 child toggles immediately without re-triggering their listeners
        if (lensDistortionToggle != null) lensDistortionToggle.SetIsOnWithoutNotify(isOn);
        if (vignetteToggle != null) vignetteToggle.SetIsOnWithoutNotify(isOn);
        if (chromaticAberrationToggle != null) chromaticAberrationToggle.SetIsOnWithoutNotify(isOn);
        if (filmGrainToggle != null) filmGrainToggle.SetIsOnWithoutNotify(isOn);
    }

    private void OnLensDistortionChanged(bool isOn)
    {
        HandleChildToggleChanged(CameraEffectType.LensDistortion, isOn);
    }

    private void OnVignetteChanged(bool isOn)
    {
        HandleChildToggleChanged(CameraEffectType.Vignette, isOn);
    }

    private void OnChromaticAberrationChanged(bool isOn)
    {
        HandleChildToggleChanged(CameraEffectType.ChromaticAberration, isOn);
    }

    private void OnFilmGrainChanged(bool isOn)
    {
        HandleChildToggleChanged(CameraEffectType.FilmGrain, isOn);
    }

    private void HandleChildToggleChanged(CameraEffectType effect, bool isOn)
    {
        GraphicManager manager = Manager;
        if (manager == null) return;

        manager.SetCameraEffectEnabled(effect, isOn);

        // Automatically uncheck Master if all 4 are off, or check Master if any 1 is on
        if (allCameraEffectsToggle != null)
        {
            allCameraEffectsToggle.SetIsOnWithoutNotify(manager.AreAnyCameraEffectsEnabled);
        }
    }

    private void OnExposureSliderChanged(float value)
    {
        GraphicManager manager = Manager;
        if (manager == null) return;

        manager.SetExposureCompensation(value);
        UpdateExposureValueText(manager.ExposureCompensation);
    }

    /// <summary>
    /// Resets graphic settings to defaults and refreshes the UI.
    /// Can be bound via resetDefaultButton or directly in Inspector OnClick().
    /// </summary>
    public void OnResetDefaultClicked()
    {
        GraphicManager manager = Manager;
        if (manager == null) return;

        manager.ResetToDefaults();
        RefreshUI();
    }

    private void UpdateExposureValueText(float value)
    {
        if (exposureValueText != null)
        {
            exposureValueText.text = value > 0.001f ? $"+{value:0.0}" : $"{value:0.0}";
        }
    }
}

