using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Displays a non-blocking HUD warning toast (e.g., "Túi đồ đã đầy!") for both Singleplayer and Multiplayer.
    /// Supports custom Inspector UI (TextMeshProUGUI + CanvasGroup) and automatically builds a clean local fallback
    /// toast when unassigned so every scene and Player prefab works out of the box without cross-player interference.
    /// </summary>
    public class InventoryWarningUI : MonoBehaviour
    {
        [Header("Custom UI References (Optional)")]
        [Tooltip("CanvasGroup controlling toast fade. Auto-resolved or created at runtime if unassigned.")]
        [SerializeField] private CanvasGroup canvasGroup;

        [Tooltip("TextMeshProUGUI displaying the warning text. Auto-resolved or created at runtime if unassigned.")]
        [SerializeField] private TextMeshProUGUI warningText;

        [Tooltip("RectTransform pulsed slightly when triggered. Defaults to canvasGroup's RectTransform.")]
        [SerializeField] private RectTransform toastRect;

        [Header("Display Settings")]
        [SerializeField] private string defaultFullMessage = "Túi đồ đã đầy!";
        [SerializeField] private float holdDuration = 1.5f;
        [SerializeField] private float fadeOutDuration = 0.4f;
        [SerializeField] private float punchScale = 1.06f;
        [SerializeField] private float punchDuration = 0.12f;

        [Header("Optional Audio Cue")]
        [Tooltip("Optional short error SFX played via AudioManager (SFX channel) with spam cooldown.")]
        [SerializeField] private AudioClip warningSfx;
        [SerializeField] private float sfxCooldown = 0.25f;

        [Header("Fallback Layout (Used Only If Unassigned)")]
        [SerializeField] private bool createDefaultIfUnassigned = true;
        [SerializeField] private int fallbackCanvasSortOrder = 65;
        [SerializeField] private Vector2 fallbackAnchorPosition = new Vector2(0f, 185f);

        private static TMP_FontAsset cachedVietnameseFallbackFont;

        private Coroutine displayRoutine;
        private float holdEndTime;
        private float punchEndTime;
        private float nextSfxAllowedTime;
        private bool isFading;
        private Vector3 baseScale = Vector3.one;
        private GameObject runtimeCanvasRoot;
        private GameObject runtimeToastRoot;

        private void Awake()
        {
            ResolveAuthoredUI();
            HideImmediately();
        }

        private void OnDisable()
        {
            if (displayRoutine != null)
            {
                StopCoroutine(displayRoutine);
                displayRoutine = null;
            }

            isFading = false;
            HideImmediately();
        }

        private void OnDestroy()
        {
            if (runtimeCanvasRoot != null)
                Destroy(runtimeCanvasRoot);
            else if (runtimeToastRoot != null)
                Destroy(runtimeToastRoot);
        }

        /// <summary>
        /// Shows the default "Túi đồ đã đầy!" warning toast.
        /// </summary>
        public void ShowInventoryFullWarning()
        {
            ShowWarning(defaultFullMessage);
        }

        /// <summary>
        /// Shows a custom warning toast. Repeated calls while visible or fading immediately restore full alpha,
        /// reset the hold timer, and apply a subtle scale pulse without flickering or allocating new coroutines.
        /// </summary>
        public void ShowWarning(string message)
        {
            if (!isActiveAndEnabled)
                return;

            ResolveOrCreateUI();
            if (canvasGroup == null)
                return;

            if (warningText != null && !string.IsNullOrEmpty(message))
                warningText.text = message;

            // Ensure the toast host hierarchy is active (if a runtime fallback canvas was hidden during lobby).
            if (runtimeCanvasRoot != null && !runtimeCanvasRoot.activeSelf)
                runtimeCanvasRoot.SetActive(true);

            if (!canvasGroup.gameObject.activeInHierarchy)
                return;

            float now = Time.unscaledTime;
            holdEndTime = now + Mathf.Max(0.1f, holdDuration);
            punchEndTime = now + Mathf.Max(0.01f, punchDuration);
            isFading = false;

            canvasGroup.alpha = 1f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            PlayWarningSfx(now);

            if (displayRoutine == null)
                displayRoutine = StartCoroutine(DisplayAndFadeRoutine());
        }

        /// <summary>
        /// Immediately hides the toast without deactivating the host GameObject.
        /// </summary>
        public void HideImmediately()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            if (toastRect != null)
                toastRect.localScale = baseScale;
        }

        private void PlayWarningSfx(float now)
        {
            if (warningSfx == null || now < nextSfxAllowedTime)
                return;

            nextSfxAllowedTime = now + Mathf.Max(0.05f, sfxCooldown);
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_2D(warningSfx, 1f, AudioType.SFX);
            }
        }

        private IEnumerator DisplayAndFadeRoutine()
        {
            while (true)
            {
                // Phase 1: Hold at full opacity; spamming ShowWarning seamlessly extends holdEndTime.
                while (Time.unscaledTime < holdEndTime)
                {
                    canvasGroup.alpha = 1f;
                    UpdatePunchScale();
                    yield return null;
                }

                ResetScale();

                // Phase 2: Smooth fade-out; abort immediately if re-triggered mid-fade.
                isFading = true;
                float elapsed = 0f;
                float safeFade = Mathf.Max(0.01f, fadeOutDuration);

                while (elapsed < safeFade)
                {
                    if (!isFading || Time.unscaledTime < holdEndTime)
                        break;

                    elapsed += Time.unscaledDeltaTime;
                    canvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / safeFade);
                    yield return null;
                }

                if (!isFading || Time.unscaledTime < holdEndTime)
                    continue;

                break;
            }

            HideImmediately();
            isFading = false;
            displayRoutine = null;
        }

        private void UpdatePunchScale()
        {
            if (toastRect == null || punchScale <= 1.001f)
                return;

            float remaining = punchEndTime - Time.unscaledTime;
            if (remaining <= 0f)
            {
                toastRect.localScale = baseScale;
                return;
            }

            float t = Mathf.Clamp01(remaining / Mathf.Max(0.01f, punchDuration));
            float factor = Mathf.Lerp(1f, punchScale, t * t);
            toastRect.localScale = baseScale * factor;
        }

        private void ResetScale()
        {
            if (toastRect != null)
                toastRect.localScale = baseScale;
        }

        private void ResolveOrCreateUI()
        {
            ResolveAuthoredUI();
            if (warningText != null && canvasGroup != null)
                return;

            // Build a crisp, self-contained local HUD toast lazily on first show if no authored UI exists.
            if (createDefaultIfUnassigned)
            {
                CreateDefaultToastUI();
            }
        }

        private void ResolveAuthoredUI()
        {
            if (warningText != null && canvasGroup != null)
            {
                EnsureToastRectAndNonBlocking();
                return;
            }

            // 1. Check for an authored InventoryFullWarning child inside InventoryCanvas.
            if (warningText == null)
            {
                Transform authoredChild = transform.Find("InventoryCanvas/InventoryFullWarning");
                if (authoredChild != null)
                {
                    warningText = authoredChild.GetComponentInChildren<TextMeshProUGUI>(true);
                    canvasGroup = authoredChild.GetComponent<CanvasGroup>();
                    toastRect = authoredChild as RectTransform;
                }
            }

            // 2. Check if this component is attached directly to an authored UI panel/text object.
            if (warningText == null && GetComponent<RectTransform>() != null)
            {
                warningText = GetComponentInChildren<TextMeshProUGUI>(true);
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                toastRect = transform as RectTransform;
            }

            if (warningText != null && canvasGroup == null)
            {
                canvasGroup = warningText.GetComponentInParent<CanvasGroup>();
                if (canvasGroup == null)
                    canvasGroup = warningText.gameObject.AddComponent<CanvasGroup>();
            }

            if (warningText != null && canvasGroup != null)
            {
                EnsureToastRectAndNonBlocking();
            }
        }

        private void EnsureToastRectAndNonBlocking()
        {
            if (toastRect == null && canvasGroup != null)
                toastRect = canvasGroup.GetComponent<RectTransform>();

            if (toastRect != null && baseScale == Vector3.one && toastRect.localScale != Vector3.zero)
                baseScale = toastRect.localScale;

            if (warningText != null)
                warningText.raycastTarget = false;
        }

        private void CreateDefaultToastUI()
        {
            Transform parentCanvasTransform = FindLocalInventoryCanvas();
            if (parentCanvasTransform == null)
            {
                GameObject canvasGo = new GameObject("InventoryWarningCanvas");
                canvasGo.layer = LayerMask.NameToLayer("UI");
                canvasGo.transform.SetParent(transform, false);

                Canvas canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = fallbackCanvasSortOrder;

                CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                runtimeCanvasRoot = canvasGo;
                parentCanvasTransform = canvasGo.transform;
            }

            GameObject toastGo = new GameObject("InventoryFullWarning");
            toastGo.layer = parentCanvasTransform.gameObject.layer;
            toastGo.transform.SetParent(parentCanvasTransform, false);
            runtimeToastRoot = toastGo;

            toastRect = toastGo.AddComponent<RectTransform>();
            toastRect.anchorMin = new Vector2(0.5f, 0f);
            toastRect.anchorMax = new Vector2(0.5f, 0f);
            toastRect.pivot = new Vector2(0.5f, 0.5f);
            toastRect.anchoredPosition = fallbackAnchorPosition;
            toastRect.sizeDelta = new Vector2(420f, 56f);
            baseScale = Vector3.one;

            canvasGroup = toastGo.AddComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            // Dark semi-transparent pill background for readability against bright or dark floors.
            Image bg = toastGo.AddComponent<Image>();
            bg.color = new Color(0.09f, 0.05f, 0.05f, 0.84f);
            bg.raycastTarget = false;

            // Subtle red-amber accent underline.
            GameObject accentGo = new GameObject("AccentBar");
            accentGo.layer = toastGo.layer;
            accentGo.transform.SetParent(toastGo.transform, false);
            RectTransform accentRect = accentGo.AddComponent<RectTransform>();
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(1f, 0f);
            accentRect.pivot = new Vector2(0.5f, 0f);
            accentRect.anchoredPosition = Vector2.zero;
            accentRect.sizeDelta = new Vector2(0f, 4f);
            Image accentImg = accentGo.AddComponent<Image>();
            accentImg.color = new Color(0.95f, 0.34f, 0.24f, 0.95f);
            accentImg.raycastTarget = false;

            // Vietnamese-safe TextMeshProUGUI label.
            GameObject textGo = new GameObject("WarningLabel");
            textGo.layer = toastGo.layer;
            textGo.transform.SetParent(toastGo.transform, false);
            RectTransform textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 6f);
            textRect.offsetMax = new Vector2(-18f, -4f);

            warningText = textGo.AddComponent<TextMeshProUGUI>();
            warningText.text = defaultFullMessage;
            warningText.fontSize = 26f;
            warningText.fontStyle = FontStyles.Bold;
            warningText.alignment = TextAlignmentOptions.Center;
            warningText.color = new Color(1f, 0.92f, 0.86f, 1f);
            warningText.textWrappingMode = TextWrappingModes.NoWrap;
            warningText.raycastTarget = false;

            TMP_FontAsset vietFont = ResolveVietnameseTmpFont();
            if (vietFont != null)
                warningText.font = vietFont;
        }

        private Transform FindLocalInventoryCanvas()
        {
            // Prefer the Player's own active child InventoryCanvas (standard in Multiplayer Player prefab).
            Transform childCanvas = transform.Find("InventoryCanvas");
            if (childCanvas != null && childCanvas.gameObject.activeInHierarchy)
                return childCanvas;

            // Singleplayer fallback: reuse active scene InventoryCanvas only when not in Multiplayer.
            bool isMultiplayer = Unity.Netcode.NetworkManager.Singleton != null &&
                                 Unity.Netcode.NetworkManager.Singleton.IsListening;
            if (!isMultiplayer)
            {
                GameObject sceneCanvas = GameObject.Find("InventoryCanvas");
                if (sceneCanvas != null && sceneCanvas.activeInHierarchy)
                    return sceneCanvas.transform;
            }

            return null;
        }

        private static TMP_FontAsset ResolveVietnameseTmpFont()
        {
            TMP_FontAsset defaultFont = TMP_Settings.defaultFontAsset;
            if (SupportsVietnamese(defaultFont))
                return defaultFont;

            if (cachedVietnameseFallbackFont != null)
                return cachedVietnameseFallbackFont;

            // Reuse any already-loaded TMP font asset in the project that includes Vietnamese diacritics.
            TMP_FontAsset[] loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < loadedFonts.Length; i++)
            {
                if (SupportsVietnamese(loadedFonts[i]))
                {
                    cachedVietnameseFallbackFont = loadedFonts[i];
                    return cachedVietnameseFallbackFont;
                }
            }

            // Dynamic OS font fallback ensures Vietnamese glyphs never render as missing-character boxes.
            try
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Tahoma", "DejaVu Sans" }, 48);
                if (osFont != null)
                {
                    cachedVietnameseFallbackFont = TMP_FontAsset.CreateFontAsset(osFont);
                    if (cachedVietnameseFallbackFont != null)
                    {
                        cachedVietnameseFallbackFont.name = "RuntimeVietnameseWarningSDF";
                        return cachedVietnameseFallbackFont;
                    }
                }
            }
            catch
            {
                // Fall back to TMP default font if OS font creation is unavailable on the target platform.
            }

            return defaultFont;
        }

        private static bool SupportsVietnamese(TMP_FontAsset font)
        {
            if (font == null)
                return false;

            return font.HasCharacter('đ', true) && font.HasCharacter('ầ', true);
        }
    }
}
