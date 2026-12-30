using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

/// <summary>
/// Identifies individual camera post-processing effects managed by <see cref="GraphicManager"/>.
/// </summary>
public enum CameraEffectType
{
    LensDistortion,
    Vignette,
    ChromaticAberration,
    FilmGrain
}

/// <summary>
/// Manages HDRP Global Volume graphic settings (Exposure compensation and camera effects),
/// persists player preferences via PlayerPrefs, automatically applies them across scenes
/// that use the target VolumeProfile, and provides temporary override APIs for minigames or cutscenes.
/// </summary>
public class GraphicManager : MonoBehaviour
{
    public static GraphicManager Instance { get; private set; }

    private const string PrefKeyLensDistortion = "Graphic_LensDistortion";
    private const string PrefKeyVignette = "Graphic_Vignette";
    private const string PrefKeyChromaticAberration = "Graphic_ChromaticAberration";
    private const string PrefKeyFilmGrain = "Graphic_FilmGrain";
    private const string PrefKeyExposureCompensation = "Graphic_ExposureCompensation";
    private const string DefaultOverrideSource = "Default";

    [Header("Volume Target")]
    [Tooltip("Assign SkyandFogSettingsProfile here. Only Volumes using this profile will be managed across scenes.")]
    [SerializeField] private VolumeProfile targetProfile;

    [Tooltip("Optional: Assign the Global Volume in the initial scene to avoid searching on startup.")]
    [SerializeField] private Volume initialVolume;

    [Header("Exposure Limits (Centered at 0)")]
    [SerializeField] private float minExposureCompensation = -1.5f;
    [SerializeField] private float maxExposureCompensation = 1.5f;
    [SerializeField] private float defaultExposureCompensation = 0f;

    // Saved user preferences
    private bool lensDistortionEnabled = true;
    private bool vignetteEnabled = true;
    private bool chromaticAberrationEnabled = true;
    private bool filmGrainEnabled = true;
    private float exposureCompensation;

    // Active runtime Volume and cached HDRP VolumeComponent references
    private Volume activeVolume;
    private Exposure exposureOverride;
    private LensDistortion lensDistortionOverride;
    private Vignette vignetteOverride;
    private ChromaticAberration chromaticAberrationOverride;
    private FilmGrain filmGrainOverride;

    // Original intensity values cached from the profile so toggling off/on restores exact look
    private float baseLensDistortionIntensity;
    private float baseVignetteIntensity;
    private float baseChromaticAberrationIntensity;
    private float baseFilmGrainIntensity;

    // Registered camera noise planes (e.g., Plane under CameraMotionPivot in PlayerSingle / Multiplayer Player)
    private readonly List<GameObject> registeredNoisePlanes = new List<GameObject>();

    // Temporary blocker keys per effect (does not modify PlayerPrefs)
    private readonly Dictionary<CameraEffectType, HashSet<string>> temporaryBlockers =
        new Dictionary<CameraEffectType, HashSet<string>>
        {
            { CameraEffectType.LensDistortion, new HashSet<string>() },
            { CameraEffectType.Vignette, new HashSet<string>() },
            { CameraEffectType.ChromaticAberration, new HashSet<string>() },
            { CameraEffectType.FilmGrain, new HashSet<string>() }
        };

    /// <summary>
    /// Invoked whenever graphic settings change (user update or reset).
    /// </summary>
    public event Action OnSettingsChanged;

    public float MinExposureCompensation => minExposureCompensation;
    public float MaxExposureCompensation => maxExposureCompensation;
    public float ExposureCompensation => exposureCompensation;

    public bool IsLensDistortionEnabled => lensDistortionEnabled;
    public bool IsVignetteEnabled => vignetteEnabled;
    public bool IsChromaticAberrationEnabled => chromaticAberrationEnabled;
    public bool IsFilmGrainEnabled => filmGrainEnabled;

    /// <summary>
    /// Returns true if at least one of the 4 camera effects is enabled in user settings.
    /// </summary>
    public bool AreAnyCameraEffectsEnabled =>
        lensDistortionEnabled || vignetteEnabled || chromaticAberrationEnabled || filmGrainEnabled;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        LoadSettings();
        BindVolumeInCurrentScene(preferInitialVolume: true);
        SyncExistingNoisePlanes();
        ApplyAllToVolume();
    }

    private void OnEnable()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
    }

    private void OnDisable()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindVolumeInCurrentScene(preferInitialVolume: false);
        SyncExistingNoisePlanes();
        ApplyAllToVolume();
    }

    #region Public API - User Settings (Saved to PlayerPrefs)

    /// <summary>
    /// Enables or disables all 4 camera effects at once and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetAllCameraEffectsEnabled(false);
    /// </summary>
    public void SetAllCameraEffectsEnabled(bool enabled)
    {
        lensDistortionEnabled = enabled;
        vignetteEnabled = enabled;
        chromaticAberrationEnabled = enabled;
        filmGrainEnabled = enabled;

        SaveCameraEffects();
        ApplyCameraEffectsToVolume();
        OnSettingsChanged?.Invoke();
    }

    /// <summary>
    /// Enables or disables a specific camera effect and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetCameraEffectEnabled(CameraEffectType.Vignette, false);
    /// </summary>
    public void SetCameraEffectEnabled(CameraEffectType effect, bool enabled)
    {
        switch (effect)
        {
            case CameraEffectType.LensDistortion:
                lensDistortionEnabled = enabled;
                break;
            case CameraEffectType.Vignette:
                vignetteEnabled = enabled;
                break;
            case CameraEffectType.ChromaticAberration:
                chromaticAberrationEnabled = enabled;
                break;
            case CameraEffectType.FilmGrain:
                filmGrainEnabled = enabled;
                break;
        }

        SaveCameraEffects();
        ApplyCameraEffectsToVolume();
        OnSettingsChanged?.Invoke();
    }

    /// <summary>
    /// Returns the saved user preference for a specific camera effect.
    /// </summary>
    public bool GetCameraEffectEnabled(CameraEffectType effect)
    {
        switch (effect)
        {
            case CameraEffectType.LensDistortion: return lensDistortionEnabled;
            case CameraEffectType.Vignette: return vignetteEnabled;
            case CameraEffectType.ChromaticAberration: return chromaticAberrationEnabled;
            case CameraEffectType.FilmGrain: return filmGrainEnabled;
            default: return true;
        }
    }

    /// <summary>
    /// Sets Lens Distortion and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetLensDistortionEnabled(false);
    /// </summary>
    public void SetLensDistortionEnabled(bool enabled) =>
        SetCameraEffectEnabled(CameraEffectType.LensDistortion, enabled);

    /// <summary>
    /// Sets Vignette and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetVignetteEnabled(false);
    /// </summary>
    public void SetVignetteEnabled(bool enabled) =>
        SetCameraEffectEnabled(CameraEffectType.Vignette, enabled);

    /// <summary>
    /// Sets Chromatic Aberration and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetChromaticAberrationEnabled(false);
    /// </summary>
    public void SetChromaticAberrationEnabled(bool enabled) =>
        SetCameraEffectEnabled(CameraEffectType.ChromaticAberration, enabled);

    /// <summary>
    /// Sets Film Grain and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetFilmGrainEnabled(false);
    /// </summary>
    public void SetFilmGrainEnabled(bool enabled) =>
        SetCameraEffectEnabled(CameraEffectType.FilmGrain, enabled);

    /// <summary>
    /// Sets Exposure compensation (clamped between min and max) and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.SetExposureCompensation(0.5f);
    /// </summary>
    public void SetExposureCompensation(float value)
    {
        exposureCompensation = Mathf.Clamp(value, minExposureCompensation, maxExposureCompensation);
        PlayerPrefs.SetFloat(PrefKeyExposureCompensation, exposureCompensation);
        PlayerPrefs.Save();

        ApplyExposureToVolume();
        OnSettingsChanged?.Invoke();
    }

    /// <summary>
    /// Resets all graphic settings (4 camera effects ON, Exposure compensation = 0) and saves to PlayerPrefs.
    /// Usage: GraphicManager.Instance.ResetToDefaults();
    /// </summary>
    public void ResetToDefaults()
    {
        lensDistortionEnabled = true;
        vignetteEnabled = true;
        chromaticAberrationEnabled = true;
        filmGrainEnabled = true;
        exposureCompensation = Mathf.Clamp(defaultExposureCompensation, minExposureCompensation, maxExposureCompensation);

        SaveCameraEffects();
        PlayerPrefs.SetFloat(PrefKeyExposureCompensation, exposureCompensation);
        PlayerPrefs.Save();

        ApplyAllToVolume();
        OnSettingsChanged?.Invoke();
    }

    #endregion

    #region Public API - Temporary Overrides (For Minigames / Cutscenes, NOT Saved)

    /// <summary>
    /// Temporarily disables or re-enables a single camera effect without changing the player's saved settings.
    /// When re-enabled, the effect restores to whatever the player configured in Settings.
    /// Usage (Minigame Start): GraphicManager.Instance.SetTemporaryEffectDisabled(CameraEffectType.LensDistortion, true, "SafeKeypad");
    /// Usage (Minigame End):   GraphicManager.Instance.SetTemporaryEffectDisabled(CameraEffectType.LensDistortion, false, "SafeKeypad");
    /// </summary>
    public void SetTemporaryEffectDisabled(CameraEffectType effect, bool disabled, string sourceKey = DefaultOverrideSource)
    {
        string key = string.IsNullOrEmpty(sourceKey) ? DefaultOverrideSource : sourceKey;
        HashSet<string> blockers = temporaryBlockers[effect];

        if (disabled)
        {
            blockers.Add(key);
        }
        else
        {
            blockers.Remove(key);
        }

        ApplyCameraEffectsToVolume();
        ApplyNoisePlanesState();
    }

    /// <summary>
    /// Temporarily disables or re-enables all 4 camera effects without changing the player's saved settings.
    /// Usage (Minigame Start): GraphicManager.Instance.SetTemporaryAllCameraEffectsDisabled(true, "CasinoGame");
    /// Usage (Minigame End):   GraphicManager.Instance.SetTemporaryAllCameraEffectsDisabled(false, "CasinoGame");
    /// </summary>
    public void SetTemporaryAllCameraEffectsDisabled(bool disabled, string sourceKey = DefaultOverrideSource)
    {
        string key = string.IsNullOrEmpty(sourceKey) ? DefaultOverrideSource : sourceKey;

        foreach (KeyValuePair<CameraEffectType, HashSet<string>> pair in temporaryBlockers)
        {
            if (disabled)
            {
                pair.Value.Add(key);
            }
            else
            {
                pair.Value.Remove(key);
            }
        }

        ApplyCameraEffectsToVolume();
        ApplyNoisePlanesState();
    }

    /// <summary>
    /// Clears temporary overrides for a specific sourceKey (or all sources if null/empty).
    /// Usage: GraphicManager.Instance.ClearTemporaryOverrides("SafeKeypad");
    /// </summary>
    public void ClearTemporaryOverrides(string sourceKey = null)
    {
        foreach (KeyValuePair<CameraEffectType, HashSet<string>> pair in temporaryBlockers)
        {
            if (string.IsNullOrEmpty(sourceKey))
            {
                pair.Value.Clear();
            }
            else
            {
                pair.Value.Remove(sourceKey);
            }
        }

        ApplyCameraEffectsToVolume();
        ApplyNoisePlanesState();
    }

    /// <summary>
    /// Registers a camera noise overlay Plane (from PlayerSingle or Multiplayer Player)
    /// so it stays synced with the Film Grain setting and temporary minigame overrides.
    /// Typically called automatically by CameraNoisePlane.
    /// </summary>
    public void RegisterNoisePlane(GameObject plane)
    {
        if (plane == null)
        {
            return;
        }

        if (!registeredNoisePlanes.Contains(plane))
        {
            registeredNoisePlanes.Add(plane);
        }

        plane.SetActive(IsFilmGrainEffectivelyEnabled());
    }

    /// <summary>
    /// Unregisters a camera noise overlay Plane when its Player object is destroyed.
    /// </summary>
    public void UnregisterNoisePlane(GameObject plane)
    {
        if (plane == null)
        {
            return;
        }

        registeredNoisePlanes.Remove(plane);
    }

    /// <summary>
    /// Manually registers a Volume at runtime if needed (e.g., dynamically spawned Volume).
    /// Usage: GraphicManager.Instance.RegisterVolume(myVolume);
    /// </summary>
    public void RegisterVolume(Volume volume)
    {
        if (volume == null || !IsMatchingTargetVolume(volume))
        {
            return;
        }

        CacheVolumeOverrides(volume);
        ApplyAllToVolume();
    }

    #endregion

    #region Internal Volume Binding & Persistence

    private void BindVolumeInCurrentScene(bool preferInitialVolume)
    {
        ClearCachedVolume();

        if (preferInitialVolume && initialVolume != null && IsMatchingTargetVolume(initialVolume))
        {
            CacheVolumeOverrides(initialVolume);
            return;
        }

        // FindObjectsByType only queries Volume components once per scene load (not all GameObjects).
        Volume[] volumes = FindObjectsByType<Volume>(FindObjectsSortMode.None);
        for (int i = 0; i < volumes.Length; i++)
        {
            if (IsMatchingTargetVolume(volumes[i]))
            {
                CacheVolumeOverrides(volumes[i]);
                return;
            }
        }
    }

    private bool IsMatchingTargetVolume(Volume volume)
    {
        if (volume == null)
        {
            return false;
        }

        if (targetProfile == null)
        {
            return volume.isGlobal;
        }

        return volume.sharedProfile == targetProfile;
    }

    private void CacheVolumeOverrides(Volume volume)
    {
        activeVolume = volume;

        // Accessing volume.profile creates a runtime instance so the asset on disk is never mutated.
        VolumeProfile runtimeProfile = volume.profile;
        if (runtimeProfile == null)
        {
            return;
        }

        runtimeProfile.TryGet(out exposureOverride);
        if (runtimeProfile.TryGet(out lensDistortionOverride))
        {
            baseLensDistortionIntensity = lensDistortionOverride.intensity.value;
        }
        if (runtimeProfile.TryGet(out vignetteOverride))
        {
            baseVignetteIntensity = vignetteOverride.intensity.value;
        }
        if (runtimeProfile.TryGet(out chromaticAberrationOverride))
        {
            baseChromaticAberrationIntensity = chromaticAberrationOverride.intensity.value;
        }
        if (runtimeProfile.TryGet(out filmGrainOverride))
        {
            baseFilmGrainIntensity = filmGrainOverride.intensity.value;
        }
    }

    private void ClearCachedVolume()
    {
        activeVolume = null;
        exposureOverride = null;
        lensDistortionOverride = null;
        vignetteOverride = null;
        chromaticAberrationOverride = null;
        filmGrainOverride = null;
    }

    private void SyncExistingNoisePlanes()
    {
        IReadOnlyList<CameraNoisePlane> instances = CameraNoisePlane.ActiveInstances;
        for (int i = 0; i < instances.Count; i++)
        {
            CameraNoisePlane noisePlane = instances[i];
            if (noisePlane != null)
            {
                RegisterNoisePlane(noisePlane.PlaneObject);
            }
        }
    }

    private void ApplyAllToVolume()
    {
        ApplyCameraEffectsToVolume();
        ApplyNoisePlanesState();
        ApplyExposureToVolume();
    }

    private bool IsFilmGrainEffectivelyEnabled()
    {
        return filmGrainEnabled && temporaryBlockers[CameraEffectType.FilmGrain].Count == 0;
    }

    private void ApplyNoisePlanesState()
    {
        bool enabled = IsFilmGrainEffectivelyEnabled();
        for (int i = registeredNoisePlanes.Count - 1; i >= 0; i--)
        {
            GameObject plane = registeredNoisePlanes[i];
            if (plane == null)
            {
                registeredNoisePlanes.RemoveAt(i);
                continue;
            }

            if (plane.activeSelf != enabled)
            {
                plane.SetActive(enabled);
            }
        }
    }

    private void ApplyCameraEffectsToVolume()
    {
        if (activeVolume == null)
        {
            return;
        }

        if (lensDistortionOverride != null)
        {
            bool enabled = lensDistortionEnabled && temporaryBlockers[CameraEffectType.LensDistortion].Count == 0;
            lensDistortionOverride.active = enabled;
            lensDistortionOverride.intensity.overrideState = true;
            lensDistortionOverride.intensity.value = enabled ? baseLensDistortionIntensity : 0f;
        }

        if (vignetteOverride != null)
        {
            bool enabled = vignetteEnabled && temporaryBlockers[CameraEffectType.Vignette].Count == 0;
            vignetteOverride.active = enabled;
            vignetteOverride.intensity.overrideState = true;
            vignetteOverride.intensity.value = enabled ? baseVignetteIntensity : 0f;
        }

        if (chromaticAberrationOverride != null)
        {
            bool enabled = chromaticAberrationEnabled && temporaryBlockers[CameraEffectType.ChromaticAberration].Count == 0;
            chromaticAberrationOverride.active = enabled;
            chromaticAberrationOverride.intensity.overrideState = true;
            chromaticAberrationOverride.intensity.value = enabled ? baseChromaticAberrationIntensity : 0f;
        }

        if (filmGrainOverride != null)
        {
            bool enabled = IsFilmGrainEffectivelyEnabled();
            filmGrainOverride.active = enabled;
            filmGrainOverride.intensity.overrideState = true;
            filmGrainOverride.intensity.value = enabled ? baseFilmGrainIntensity : 0f;
        }

        ApplyNoisePlanesState();

        if (activeVolume.profile != null)
        {
            activeVolume.profile.isDirty = true;
        }
    }

    private void ApplyExposureToVolume()
    {
        if (activeVolume == null || exposureOverride == null)
        {
            return;
        }

        exposureOverride.compensation.overrideState = true;
        exposureOverride.compensation.value = exposureCompensation;
    }

    private void LoadSettings()
    {
        lensDistortionEnabled = PlayerPrefs.GetInt(PrefKeyLensDistortion, 1) == 1;
        vignetteEnabled = PlayerPrefs.GetInt(PrefKeyVignette, 1) == 1;
        chromaticAberrationEnabled = PlayerPrefs.GetInt(PrefKeyChromaticAberration, 1) == 1;
        filmGrainEnabled = PlayerPrefs.GetInt(PrefKeyFilmGrain, 1) == 1;

        float savedExposure = PlayerPrefs.GetFloat(PrefKeyExposureCompensation, defaultExposureCompensation);
        exposureCompensation = Mathf.Clamp(savedExposure, minExposureCompensation, maxExposureCompensation);
    }

    private void SaveCameraEffects()
    {
        PlayerPrefs.SetInt(PrefKeyLensDistortion, lensDistortionEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefKeyVignette, vignetteEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefKeyChromaticAberration, chromaticAberrationEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefKeyFilmGrain, filmGrainEnabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    #endregion
}

