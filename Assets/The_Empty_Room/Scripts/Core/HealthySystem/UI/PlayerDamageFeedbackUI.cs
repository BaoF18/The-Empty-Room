using System.Collections.Generic;
using TER.Player.Survival;
using TER.PlayerSystems;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Displays horror-styled screen damage feedback for the local player:
    /// 1. Blood vignette flash and blood splatter overlay on hit.
    /// 2. Pooled directional damage indicators rotating around screen center toward the attacker.
    /// 3. Low-health heartbeat vignette pulse (below 30% HP) and heavy downed blood overlay.
    /// 4. Optional hit and heartbeat AudioClip slots.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerDamageFeedbackUI : MonoBehaviour
    {
        private const string DefaultVignetteResource = "DamageFeedback/BloodVignette";
        private const string DefaultSplatterResource = "DamageFeedback/BloodSplatter";
        private const string DefaultIndicatorResource = "DamageFeedback/DamageDirectionIndicator";

        private static readonly Dictionary<string, Sprite> CachedResourceSprites = new Dictionary<string, Sprite>(3);

        [Header("Target References (Auto-Resolved If Empty)")]
        [SerializeField] private HealthComponent healthComponent;
        [SerializeField] private PlayerSurvivalState survivalState;
        [SerializeField] private Camera playerCamera;

        [Header("Sprites (Leave Empty To Use Default Generated Sprites)")]
        [SerializeField] private Sprite bloodVignetteSprite;
        [SerializeField] private Sprite bloodSplatterSprite;
        [SerializeField] private Sprite directionIndicatorSprite;

        [Header("Canvas Settings")]
        [SerializeField] private int canvasSortingOrder = 50;

        [Header("Hit Flash & Blood Splatter")]
        [SerializeField] private Color vignetteColor = new Color(0.88f, 0.06f, 0.08f, 1f);
        [SerializeField] private Color splatterColor = new Color(0.75f, 0.04f, 0.06f, 1f);
        [Tooltip("Reference damage used to normalize hit intensity (e.g. 35 damage = full intensity).")]
        [SerializeField] private float referenceMaxHitDamage = 35f;
        [SerializeField] [Range(0f, 1f)] private float minHitVignetteAlpha = 0.45f;
        [SerializeField] [Range(0f, 1f)] private float maxHitVignetteAlpha = 0.90f;
        [SerializeField] private float hitFlashFadeDuration = 0.55f;
        [SerializeField] [Range(0f, 1f)] private float minHitSplatterAlpha = 0.35f;
        [SerializeField] [Range(0f, 1f)] private float maxHitSplatterAlpha = 0.85f;
        [SerializeField] private float splatterHoldDuration = 0.18f;
        [SerializeField] private float splatterFadeDuration = 1.65f;
        [Tooltip("Optional: Enable if this player prefab does not already invoke CameraShakeController.PlayDamageShake on hit.")]
        [SerializeField] private bool triggerCameraShakeOnHit = false;

        [Header("Directional Damage Indicator")]
        [SerializeField] private Color indicatorColor = new Color(0.95f, 0.10f, 0.10f, 1f);
        [SerializeField] private int indicatorPoolSize = 5;
        [SerializeField] private float indicatorDiameter = 520f;
        [SerializeField] private float indicatorDuration = 1.35f;
        [SerializeField] private float indicatorFadeInDuration = 0.06f;
        [SerializeField] private float indicatorHoldDuration = 0.35f;

        [Header("Low Health Heartbeat & Downed")]
        [SerializeField] [Range(0.05f, 0.6f)] private float lowHealthThreshold = 0.30f;
        [SerializeField] [Range(0f, 1f)] private float lowHealthBaseAlpha = 0.22f;
        [SerializeField] [Range(0f, 1f)] private float lowHealthMaxPulseAlpha = 0.78f;
        [SerializeField] private float minHeartbeatBps = 1.05f;
        [SerializeField] private float maxHeartbeatBps = 2.10f;
        [SerializeField] [Range(0f, 0.1f)] private float heartbeatScaleAmount = 0.035f;
        [SerializeField] [Range(0f, 1f)] private float downedVignetteAlpha = 0.82f;
        [SerializeField] [Range(0f, 1f)] private float downedSplatterAlpha = 0.45f;

        [Header("Audio (Optional)")]
        [SerializeField] private AudioClip hitSoundClip;
        [SerializeField] [Range(0f, 1f)] private float hitSoundVolume = 0.85f;
        [SerializeField] private AudioClip heartbeatClip;
        [Tooltip("True for a continuous looping heartbeat track; false to trigger one-shot on each beat.")]
        [SerializeField] private bool loopHeartbeatClip = true;
        [SerializeField] [Range(0f, 1f)] private float minHeartbeatVolume = 0.30f;
        [SerializeField] [Range(0f, 1f)] private float maxHeartbeatVolume = 0.90f;
        [SerializeField] private float minHeartbeatPitch = 0.95f;
        [SerializeField] private float maxHeartbeatPitch = 1.38f;

        private sealed class DirectionIndicatorSlot
        {
            public bool Active;
            public Vector3 SourceWorldPosition;
            public float Elapsed;
            public float Duration;
            public float PeakAlpha;
            public RectTransform Rect;
            public Image Image;
        }

        private Canvas overlayCanvas;
        private Image vignetteImage;
        private RectTransform vignetteRect;
        private Image splatterImage;
        private RectTransform splatterRect;
        private DirectionIndicatorSlot[] indicatorPool;

        private AudioSource hitAudioSource;
        private AudioSource heartbeatAudioSource;

        private bool isInitialized;
        private bool isSubscribed;
        private float currentHealthPercent = 1f;
        private float hitVignetteAlpha;
        private float splatterAlpha;
        private float splatterHoldTimer;
        private float heartbeatPhase;
        private float smoothedLowHealthAlpha;
        private bool splatterFlipToggle;

        private void Awake()
        {
            ResolveReferences();
        }

        private void Start()
        {
            if (!IsLocalPlayerOwner())
            {
                enabled = false;
                return;
            }

            InitializeRuntimeUI();
            SubscribeEvents();
            SyncInitialHealthState();
        }

        private void OnEnable()
        {
            if (isInitialized && !isSubscribed && IsLocalPlayerOwner())
            {
                SubscribeEvents();
                SyncInitialHealthState();
            }
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            ClearAllFeedbackImmediate();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (overlayCanvas != null)
            {
                Destroy(overlayCanvas.gameObject);
                overlayCanvas = null;
            }
        }

        private void Update()
        {
            if (!isInitialized) return;

            if (!EnsureRuntimeUIValid())
                return;

            if (healthComponent == null)
            {
                ClearAllFeedbackImmediate();
                return;
            }

            bool isCompletelyDead = healthComponent.IsDead
                || (survivalState != null && survivalState.IsCompletelyDead);

            if (isCompletelyDead)
            {
                ClearAllFeedbackImmediate();
                return;
            }

            bool isDowned = survivalState != null && survivalState.IsDowned;
            float dt = Time.unscaledDeltaTime;

            UpdateHitFlash(dt);
            UpdateSplatter(dt, isDowned);
            UpdateLowHealthHeartbeat(dt, isDowned);
            UpdateDirectionIndicators(dt);
        }

        private void ResolveReferences()
        {
            if (healthComponent == null)
                healthComponent = GetComponent<HealthComponent>() ?? GetComponentInParent<HealthComponent>();

            if (survivalState == null)
                survivalState = GetComponent<PlayerSurvivalState>() ?? GetComponentInParent<PlayerSurvivalState>();

            if (playerCamera == null)
                playerCamera = GetComponentInChildren<Camera>(true);

            if (playerCamera == null && CameraShakeController.Instance != null)
                playerCamera = CameraShakeController.Instance.mainCamera;

            if (playerCamera == null)
                playerCamera = Camera.main;
        }

        private bool IsLocalPlayerOwner()
        {
            bool isMultiplayer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isMultiplayer) return true;

            NetworkObject netObj = GetComponent<NetworkObject>() ?? GetComponentInParent<NetworkObject>();
            if (netObj == null) return true;

            return netObj.IsOwner;
        }

        private bool EnsureRuntimeUIValid()
        {
            if (overlayCanvas != null && vignetteImage != null && splatterImage != null && indicatorPool != null)
            {
                bool allSlotsValid = true;
                for (int i = 0; i < indicatorPool.Length; i++)
                {
                    if (indicatorPool[i] == null || indicatorPool[i].Image == null || indicatorPool[i].Rect == null)
                    {
                        allSlotsValid = false;
                        break;
                    }
                }
                if (allSlotsValid) return true;
            }

            // Rebuild cleanly if the overlay hierarchy was ever destroyed across a scene transition.
            if (overlayCanvas != null)
            {
                Destroy(overlayCanvas.gameObject);
                overlayCanvas = null;
            }

            isInitialized = false;
            InitializeRuntimeUI();
            return isInitialized;
        }

        private void InitializeRuntimeUI()
        {
            if (isInitialized && overlayCanvas != null) return;

            ResolveReferences();

            Sprite resolvedVignette = bloodVignetteSprite != null ? bloodVignetteSprite : LoadDefaultSprite(DefaultVignetteResource);
            Sprite resolvedSplatter = bloodSplatterSprite != null ? bloodSplatterSprite : LoadDefaultSprite(DefaultSplatterResource);
            Sprite resolvedIndicator = directionIndicatorSprite != null ? directionIndicatorSprite : LoadDefaultSprite(DefaultIndicatorResource);

            GameObject canvasGo = new GameObject("PlayerDamageFeedback_Canvas");
            // Parent to the player so the overlay survives cross-scene transitions with DontDestroyOnLoad players.
            canvasGo.transform.SetParent(transform, false);
            overlayCanvas = canvasGo.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = canvasSortingOrder;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Layer 1: Full-screen blood vignette
            vignetteImage = CreateFullScreenImage("BloodVignette", canvasGo.transform, resolvedVignette, vignetteColor);
            vignetteRect = vignetteImage.rectTransform;

            // Layer 2: Full-screen blood splatter
            splatterImage = CreateFullScreenImage("BloodSplatter", canvasGo.transform, resolvedSplatter, splatterColor);
            splatterRect = splatterImage.rectTransform;

            // Layer 3: Pooled directional indicators around screen center
            int poolCount = Mathf.Max(1, indicatorPoolSize);
            indicatorPool = new DirectionIndicatorSlot[poolCount];
            GameObject poolRoot = new GameObject("DirectionIndicators", typeof(RectTransform));
            RectTransform poolRect = poolRoot.GetComponent<RectTransform>();
            poolRect.SetParent(canvasGo.transform, false);
            poolRect.anchorMin = new Vector2(0.5f, 0.5f);
            poolRect.anchorMax = new Vector2(0.5f, 0.5f);
            poolRect.pivot = new Vector2(0.5f, 0.5f);
            poolRect.sizeDelta = new Vector2(indicatorDiameter, indicatorDiameter);
            poolRect.anchoredPosition = Vector2.zero;

            for (int i = 0; i < poolCount; i++)
            {
                GameObject slotGo = new GameObject($"DamageIndicator_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                RectTransform rect = slotGo.GetComponent<RectTransform>();
                rect.SetParent(poolRect, false);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(indicatorDiameter, indicatorDiameter);
                rect.anchoredPosition = Vector2.zero;

                Image img = slotGo.GetComponent<Image>();
                img.sprite = resolvedIndicator;
                img.color = new Color(indicatorColor.r, indicatorColor.g, indicatorColor.b, 0f);
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.enabled = false;

                indicatorPool[i] = new DirectionIndicatorSlot
                {
                    Active = false,
                    Rect = rect,
                    Image = img
                };
            }

            // Dedicated 2D audio sources for optional hit and heartbeat clips (reuse if already created on rebuild)
            if (hitAudioSource == null)
            {
                hitAudioSource = gameObject.AddComponent<AudioSource>();
                hitAudioSource.playOnAwake = false;
                hitAudioSource.loop = false;
                hitAudioSource.spatialBlend = 0f;
            }

            if (heartbeatAudioSource == null)
            {
                heartbeatAudioSource = gameObject.AddComponent<AudioSource>();
                heartbeatAudioSource.playOnAwake = false;
                heartbeatAudioSource.loop = loopHeartbeatClip;
                heartbeatAudioSource.spatialBlend = 0f;
            }

            isInitialized = true;
            ClearAllFeedbackImmediate();
        }

        private static Image CreateFullScreenImage(string objectName, Transform parent, Sprite sprite, Color baseColor)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);

            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0f);
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        private void SubscribeEvents()
        {
            if (isSubscribed || healthComponent == null) return;

            healthComponent.OnDamageFeedback += HandleDamageFeedback;
            healthComponent.OnHealthPercentChanged.AddListener(HandleHealthPercentChanged);
            healthComponent.OnHeal.AddListener(HandleHealed);
            healthComponent.OnDie.AddListener(HandleDied);
            isSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!isSubscribed || healthComponent == null) return;

            healthComponent.OnDamageFeedback -= HandleDamageFeedback;
            healthComponent.OnHealthPercentChanged.RemoveListener(HandleHealthPercentChanged);
            healthComponent.OnHeal.RemoveListener(HandleHealed);
            healthComponent.OnDie.RemoveListener(HandleDied);
            isSubscribed = false;
        }

        private void SyncInitialHealthState()
        {
            if (healthComponent == null || healthComponent.MaxHealth <= 0f) return;
            currentHealthPercent = Mathf.Clamp01(healthComponent.CurrentHealth / healthComponent.MaxHealth);
        }

        private void HandleHealthPercentChanged(float percent)
        {
            float prev = currentHealthPercent;
            currentHealthPercent = Mathf.Clamp01(percent);

            // Detect full reset / respawn
            if (currentHealthPercent >= 0.999f && prev < 0.999f)
            {
                ClearAllFeedbackImmediate();
            }
        }

        private void HandleHealed()
        {
            if (healthComponent != null && healthComponent.MaxHealth > 0f)
            {
                currentHealthPercent = Mathf.Clamp01(healthComponent.CurrentHealth / healthComponent.MaxHealth);
            }

            // Clear lingering hit flash when revived or healed above low-health threshold
            if (currentHealthPercent > lowHealthThreshold)
            {
                hitVignetteAlpha = Mathf.Min(hitVignetteAlpha, 0.2f);
            }
        }

        private void HandleDied()
        {
            ClearAllFeedbackImmediate();
        }

        private void HandleDamageFeedback(DamageFeedbackInfo info)
        {
            if (!IsLocalPlayerOwner()) return;
            if (!EnsureRuntimeUIValid()) return;
            if (healthComponent != null && healthComponent.IsDead) return;

            float damageNorm = referenceMaxHitDamage > 0f
                ? Mathf.Clamp01(info.DamageAmount / referenceMaxHitDamage)
                : 1f;

            // Spike blood vignette flash
            float targetFlash = Mathf.Lerp(minHitVignetteAlpha, maxHitVignetteAlpha, damageNorm);
            hitVignetteAlpha = Mathf.Max(hitVignetteAlpha, targetFlash);

            // Spike blood splatter and flip orientation so consecutive hits feel organic
            float targetSplatter = Mathf.Lerp(minHitSplatterAlpha, maxHitSplatterAlpha, damageNorm);
            splatterAlpha = Mathf.Max(splatterAlpha, targetSplatter);
            splatterHoldTimer = splatterHoldDuration;
            if (splatterRect != null)
            {
                splatterFlipToggle = !splatterFlipToggle;
                splatterRect.localScale = new Vector3(splatterFlipToggle ? -1f : 1f, 1f, 1f);
            }

            // Spawn directional indicator only when a world-space attacker position exists
            if (info.HasSourcePosition)
            {
                SpawnDirectionIndicator(info.SourcePosition, damageNorm);
            }

            // Optional hit audio
            if (hitSoundClip != null && hitAudioSource != null)
            {
                hitAudioSource.PlayOneShot(hitSoundClip, hitSoundVolume * Mathf.Lerp(0.75f, 1f, damageNorm));
            }

            // Optional camera shake (off by default to avoid double-shaking with existing triggers)
            if (triggerCameraShakeOnHit && CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.PlayDamageShake();
            }
        }

        private void SpawnDirectionIndicator(Vector3 sourceWorldPos, float damageNorm)
        {
            if (indicatorPool == null || indicatorPool.Length == 0) return;

            DirectionIndicatorSlot chosen = null;
            float oldestElapsed = -1f;

            for (int i = 0; i < indicatorPool.Length; i++)
            {
                DirectionIndicatorSlot slot = indicatorPool[i];
                if (!slot.Active)
                {
                    chosen = slot;
                    break;
                }

                if (slot.Elapsed > oldestElapsed)
                {
                    oldestElapsed = slot.Elapsed;
                    chosen = slot;
                }
            }

            if (chosen == null || chosen.Image == null || chosen.Rect == null) return;

            chosen.Active = true;
            chosen.SourceWorldPosition = sourceWorldPos;
            chosen.Elapsed = 0f;
            chosen.Duration = Mathf.Max(0.1f, indicatorDuration);
            chosen.PeakAlpha = Mathf.Lerp(0.70f, 1f, damageNorm);
            chosen.Image.enabled = true;
            UpdateSingleIndicatorTransform(chosen);
        }

        private void UpdateHitFlash(float dt)
        {
            if (hitVignetteAlpha <= 0f) return;

            float fadeRate = hitFlashFadeDuration > 0.01f ? (1f / hitFlashFadeDuration) : 10f;
            hitVignetteAlpha = Mathf.MoveTowards(hitVignetteAlpha, 0f, fadeRate * dt);
        }

        private void UpdateSplatter(float dt, bool isDowned)
        {
            if (splatterImage == null) return;

            if (splatterHoldTimer > 0f)
            {
                splatterHoldTimer -= dt;
            }
            else if (splatterAlpha > 0f)
            {
                float fadeRate = splatterFadeDuration > 0.01f ? (1f / splatterFadeDuration) : 5f;
                splatterAlpha = Mathf.MoveTowards(splatterAlpha, 0f, fadeRate * dt);
            }

            float finalSplatter = isDowned ? Mathf.Max(splatterAlpha, downedSplatterAlpha) : splatterAlpha;
            if (finalSplatter > 0.004f)
            {
                if (!splatterImage.enabled) splatterImage.enabled = true;
                splatterImage.color = new Color(splatterColor.r, splatterColor.g, splatterColor.b, finalSplatter);
            }
            else if (splatterImage.enabled)
            {
                splatterImage.enabled = false;
            }
        }

        private void UpdateLowHealthHeartbeat(float dt, bool isDowned)
        {
            if (vignetteImage == null) return;

            bool isLowHealth = !isDowned && currentHealthPercent <= lowHealthThreshold && currentHealthPercent > 0f;
            float dangerT = 0f;

            if (isDowned)
            {
                dangerT = 1f;
            }
            else if (isLowHealth)
            {
                dangerT = 1f - Mathf.Clamp01(currentHealthPercent / Mathf.Max(0.01f, lowHealthThreshold));
            }

            float targetLowAlpha = 0f;
            float scalePulse = 1f;

            if (isLowHealth || isDowned)
            {
                float prevPhase = heartbeatPhase;
                float bps = isDowned
                    ? Mathf.Lerp(minHeartbeatBps, maxHeartbeatBps, 0.75f)
                    : Mathf.Lerp(minHeartbeatBps, maxHeartbeatBps, dangerT);

                heartbeatPhase = (heartbeatPhase + dt * bps) % 1f;
                float pulse = EvaluateHeartbeatWave(heartbeatPhase);

                if (isDowned)
                {
                    targetLowAlpha = Mathf.Lerp(downedVignetteAlpha * 0.80f, downedVignetteAlpha, pulse);
                }
                else
                {
                    float baseA = Mathf.Lerp(lowHealthBaseAlpha * 0.5f, lowHealthBaseAlpha, dangerT);
                    float peakA = Mathf.Lerp(lowHealthBaseAlpha + 0.15f, lowHealthMaxPulseAlpha, dangerT);
                    targetLowAlpha = Mathf.Lerp(baseA, peakA, pulse);
                }

                scalePulse = 1f + heartbeatScaleAmount * (1f - pulse);
                UpdateHeartbeatAudio(true, dangerT, prevPhase, heartbeatPhase);
            }
            else
            {
                heartbeatPhase = 0f;
                UpdateHeartbeatAudio(false, 0f, 0f, 0f);
            }

            smoothedLowHealthAlpha = Mathf.Lerp(smoothedLowHealthAlpha, targetLowAlpha, Mathf.Clamp01(dt * 12f));
            float finalVignetteAlpha = Mathf.Max(hitVignetteAlpha, smoothedLowHealthAlpha);

            if (finalVignetteAlpha > 0.004f)
            {
                if (!vignetteImage.enabled) vignetteImage.enabled = true;
                vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, finalVignetteAlpha);
                if (vignetteRect != null)
                {
                    vignetteRect.localScale = new Vector3(scalePulse, scalePulse, 1f);
                }
            }
            else if (vignetteImage.enabled)
            {
                vignetteImage.enabled = false;
                if (vignetteRect != null)
                {
                    vignetteRect.localScale = Vector3.one;
                }
            }
        }

        /// <summary>
        /// Produces a realistic double-peak (lub-dub) heartbeat envelope in [0, 1].
        /// </summary>
        private static float EvaluateHeartbeatWave(float phase)
        {
            // Primary beat ("lub") around phase 0.12
            float lub = Mathf.Exp(-Mathf.Pow((phase - 0.12f) / 0.055f, 2f));
            // Secondary beat ("dub") around phase 0.28
            float dub = 0.65f * Mathf.Exp(-Mathf.Pow((phase - 0.28f) / 0.065f, 2f));
            return Mathf.Clamp01(lub + dub);
        }

        private void UpdateHeartbeatAudio(bool active, float dangerT, float prevPhase, float currentPhase)
        {
            if (heartbeatAudioSource == null || heartbeatClip == null) return;

            if (!active)
            {
                if (heartbeatAudioSource.isPlaying && loopHeartbeatClip)
                {
                    heartbeatAudioSource.volume = Mathf.MoveTowards(heartbeatAudioSource.volume, 0f, Time.unscaledDeltaTime * 2.5f);
                    if (heartbeatAudioSource.volume <= 0.005f)
                    {
                        heartbeatAudioSource.Stop();
                    }
                }
                return;
            }

            float targetVol = Mathf.Lerp(minHeartbeatVolume, maxHeartbeatVolume, dangerT);
            float targetPitch = Mathf.Lerp(minHeartbeatPitch, maxHeartbeatPitch, dangerT);

            if (loopHeartbeatClip)
            {
                heartbeatAudioSource.loop = true;
                if (heartbeatAudioSource.clip != heartbeatClip)
                    heartbeatAudioSource.clip = heartbeatClip;

                if (!heartbeatAudioSource.isPlaying)
                    heartbeatAudioSource.Play();

                heartbeatAudioSource.volume = Mathf.Lerp(heartbeatAudioSource.volume, targetVol, Time.unscaledDeltaTime * 6f);
                heartbeatAudioSource.pitch = Mathf.Lerp(heartbeatAudioSource.pitch, targetPitch, Time.unscaledDeltaTime * 6f);
            }
            else
            {
                heartbeatAudioSource.loop = false;
                // Fire once per cycle wrap when entering the primary beat
                bool crossedBeatStart = currentPhase < prevPhase || (prevPhase < 0.05f && currentPhase >= 0.05f);
                if (crossedBeatStart)
                {
                    heartbeatAudioSource.pitch = targetPitch;
                    heartbeatAudioSource.PlayOneShot(heartbeatClip, targetVol);
                }
            }
        }

        private void UpdateDirectionIndicators(float dt)
        {
            if (indicatorPool == null) return;

            for (int i = 0; i < indicatorPool.Length; i++)
            {
                DirectionIndicatorSlot slot = indicatorPool[i];
                if (slot == null || !slot.Active) continue;
                if (slot.Image == null || slot.Rect == null)
                {
                    slot.Active = false;
                    continue;
                }

                slot.Elapsed += dt;
                if (slot.Elapsed >= slot.Duration)
                {
                    slot.Active = false;
                    slot.Image.enabled = false;
                    continue;
                }

                UpdateSingleIndicatorTransform(slot);

                float alphaFactor;
                if (slot.Elapsed < indicatorFadeInDuration && indicatorFadeInDuration > 0.001f)
                {
                    alphaFactor = slot.Elapsed / indicatorFadeInDuration;
                }
                else if (slot.Elapsed < indicatorFadeInDuration + indicatorHoldDuration)
                {
                    alphaFactor = 1f;
                }
                else
                {
                    float fadeOutSpan = Mathf.Max(0.05f, slot.Duration - indicatorFadeInDuration - indicatorHoldDuration);
                    float t = Mathf.Clamp01((slot.Elapsed - indicatorFadeInDuration - indicatorHoldDuration) / fadeOutSpan);
                    alphaFactor = (1f - t) * (1f - t);
                }

                float finalAlpha = slot.PeakAlpha * alphaFactor;
                slot.Image.color = new Color(indicatorColor.r, indicatorColor.g, indicatorColor.b, finalAlpha);
            }
        }

        private void UpdateSingleIndicatorTransform(DirectionIndicatorSlot slot)
        {
            if (slot == null || slot.Rect == null) return;

            if (playerCamera == null || !playerCamera.isActiveAndEnabled)
            {
                playerCamera = null;
                ResolveReferences();
                if (playerCamera == null) return;
            }

            Transform camTransform = playerCamera.transform;
            Vector3 toSource = slot.SourceWorldPosition - camTransform.position;
            toSource.y = 0f;

            if (toSource.sqrMagnitude < 0.0001f) return;

            Vector3 camForward = camTransform.forward;
            camForward.y = 0f;
            if (camForward.sqrMagnitude < 0.0001f)
            {
                camForward = camTransform.up;
                camForward.y = 0f;
            }

            // Positive SignedAngle = attacker to the right -> negative Z rotation rotates top-aligned arc clockwise to the right.
            float signedAngle = Vector3.SignedAngle(camForward.normalized, toSource.normalized, Vector3.up);
            slot.Rect.localEulerAngles = new Vector3(0f, 0f, -signedAngle);
        }

        private void ClearAllFeedbackImmediate()
        {
            hitVignetteAlpha = 0f;
            splatterAlpha = 0f;
            splatterHoldTimer = 0f;
            smoothedLowHealthAlpha = 0f;
            heartbeatPhase = 0f;

            if (vignetteImage != null)
            {
                vignetteImage.enabled = false;
                vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, 0f);
            }

            if (vignetteRect != null)
            {
                vignetteRect.localScale = Vector3.one;
            }

            if (splatterImage != null)
            {
                splatterImage.enabled = false;
                splatterImage.color = new Color(splatterColor.r, splatterColor.g, splatterColor.b, 0f);
            }

            if (indicatorPool != null)
            {
                for (int i = 0; i < indicatorPool.Length; i++)
                {
                    if (indicatorPool[i] == null) continue;
                    indicatorPool[i].Active = false;
                    if (indicatorPool[i].Image != null)
                        indicatorPool[i].Image.enabled = false;
                }
            }

            if (heartbeatAudioSource != null && heartbeatAudioSource.isPlaying)
            {
                heartbeatAudioSource.Stop();
            }
        }

        private static Sprite LoadDefaultSprite(string resourcePath)
        {
            if (CachedResourceSprites.TryGetValue(resourcePath, out Sprite cached) && cached != null)
                return cached;

            Sprite sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    sprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    sprite.name = tex.name + "_RuntimeSprite";
                }
            }

            if (sprite != null)
            {
                CachedResourceSprites[resourcePath] = sprite;
            }

            return sprite;
        }
    }
}
