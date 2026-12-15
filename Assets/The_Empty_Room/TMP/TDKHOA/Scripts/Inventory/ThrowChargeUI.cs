using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Radial throw-charge UI controller driven by Inspector-assigned uGUI references or a UI prefab.
    /// Does not procedurally generate Canvases, Sprites, or auto-attach components.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThrowChargeUI : MonoBehaviour
    {
        [Header("UI References (Assign Directly)")]
        [Tooltip("Root GameObject of the throw charge UI (toggled active while visible).")]
        [SerializeField] private GameObject uiRoot;
        [Tooltip("Optional CanvasGroup on the UI root for smooth fade-in and fade-out.")]
        [SerializeField] private CanvasGroup canvasGroup;
        [Tooltip("RectTransform scaled during the full-charge punch and breathing pulse.")]
        [SerializeField] private RectTransform ringContainer;
        [Tooltip("Radial 360 Filled Image displaying the current charge progress.")]
        [SerializeField] private Image fillImage;
        [Tooltip("Optional glow Image shown and pulsed when charge reaches 100%.")]
        [SerializeField] private Image glowImage;

        [Header("Or Spawn From Prefab (Optional)")]
        [Tooltip("Optional UI prefab instantiated if uiRoot is not assigned. "
               + "Binds an Image named 'ChargeFill' (or first Filled Image), optional 'ChargeGlow', and CanvasGroup.")]
        [SerializeField] private GameObject uiPrefab;
        [Tooltip("Parent transform (e.g. your HUD Canvas) where uiPrefab will be instantiated.")]
        [SerializeField] private Transform uiParent;

        [Header("Colors")]
        [SerializeField] private Color lowChargeColor = new Color(0.95f, 0.96f, 0.98f, 0.92f);
        [SerializeField] private Color midChargeColor = new Color(1.0f, 0.78f, 0.24f, 0.96f);
        [SerializeField] private Color fullChargeColor = new Color(1.0f, 0.34f, 0.14f, 1.0f);
        [SerializeField] private Color fullGlowColor = new Color(1.0f, 0.52f, 0.18f, 0.65f);

        [Header("Motion & Full-Charge Pulse")]
        [SerializeField, Min(1f)] private float fadeInSpeed = 16f;
        [SerializeField, Min(1f)] private float fadeOutSpeed = 11f;
        [SerializeField, Min(1f)] private float fullPunchScale = 1.22f;
        [SerializeField, Min(0.05f)] private float fullPunchDuration = 0.22f;
        [SerializeField, Min(0f)] private float fullPulseAmplitude = 0.045f;
        [SerializeField, Min(0.5f)] private float fullPulseSpeed = 7.5f;

        private bool spawnedFromPrefab;
        private bool isVisible;
        private bool isFullCharge;
        private float punchTimer;
        private float fullChargeElapsed;

        private void Awake()
        {
            if (uiRoot != null)
            {
                ConfigureBoundImages();
                HideImmediate();
            }
        }

        private void Update()
        {
            if (uiRoot == null || !uiRoot.activeSelf)
                return;

            float dt = Time.unscaledDeltaTime;

            if (canvasGroup != null)
            {
                float targetAlpha = isVisible ? 1f : 0f;
                float speed = isVisible ? fadeInSpeed : fadeOutSpeed;
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, speed * dt);

                if (!isVisible && canvasGroup.alpha <= 0.001f)
                {
                    canvasGroup.alpha = 0f;
                    uiRoot.SetActive(false);
                    return;
                }
            }
            else if (!isVisible)
            {
                uiRoot.SetActive(false);
                return;
            }

            if (ringContainer != null)
            {
                float scale = 1f;

                if (punchTimer > 0f)
                {
                    punchTimer = Mathf.Max(0f, punchTimer - dt);
                    float normalized = 1f - (punchTimer / Mathf.Max(0.01f, fullPunchDuration));
                    float punchCurve = Mathf.Sin(normalized * Mathf.PI);
                    scale = Mathf.Lerp(1.04f, fullPunchScale, punchCurve);
                }
                else if (isFullCharge)
                {
                    fullChargeElapsed += dt;
                    scale = 1.03f + Mathf.Sin(fullChargeElapsed * fullPulseSpeed) * fullPulseAmplitude;
                }

                ringContainer.localScale = new Vector3(scale, scale, 1f);
            }

            if (glowImage != null)
            {
                if (isFullCharge)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(fullChargeElapsed * fullPulseSpeed);
                    Color targetGlow = fullGlowColor;
                    targetGlow.a = fullGlowColor.a * pulse;
                    glowImage.color = Color.Lerp(glowImage.color, targetGlow, 14f * dt);
                }
                else
                {
                    Color hidden = fullGlowColor;
                    hidden.a = 0f;
                    glowImage.color = Color.Lerp(glowImage.color, hidden, 14f * dt);
                }
            }
        }

        private void OnDisable()
        {
            HideImmediate();
        }

        private void OnDestroy()
        {
            if (spawnedFromPrefab && uiRoot != null)
                Destroy(uiRoot);
        }

        /// <summary>
        /// Updates the radial fill amount, color gradient, and visibility state.
        /// </summary>
        public void SetCharge(float charge01, bool fullCharge)
        {
            if (!TryEnsureUI())
                return;

            float clamped = Mathf.Clamp01(charge01);
            isVisible = true;
            isFullCharge = fullCharge;

            if (!uiRoot.activeSelf)
            {
                uiRoot.SetActive(true);
                if (canvasGroup != null)
                    canvasGroup.alpha = 0f;
            }

            if (fillImage != null)
            {
                fillImage.fillAmount = clamped;
                fillImage.color = EvaluateChargeColor(clamped);
            }
        }

        /// <summary>
        /// Triggers the one-shot scale punch and glow flare when charge hits 100%.
        /// </summary>
        public void TriggerFullChargePulse()
        {
            if (!TryEnsureUI())
                return;

            isFullCharge = true;
            punchTimer = fullPunchDuration;
            fullChargeElapsed = 0f;

            if (glowImage != null)
            {
                glowImage.color = fullGlowColor;
            }
        }

        /// <summary>
        /// Smoothly fades out and hides the radial charge indicator.
        /// </summary>
        public void Hide()
        {
            isVisible = false;
            isFullCharge = false;
            punchTimer = 0f;
            fullChargeElapsed = 0f;
        }

        private void HideImmediate()
        {
            isVisible = false;
            isFullCharge = false;
            punchTimer = 0f;
            fullChargeElapsed = 0f;

            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
            if (ringContainer != null)
                ringContainer.localScale = Vector3.one;
            if (glowImage != null)
            {
                Color c = glowImage.color;
                c.a = 0f;
                glowImage.color = c;
            }
            if (uiRoot != null)
                uiRoot.SetActive(false);
        }

        private Color EvaluateChargeColor(float t)
        {
            if (t < 0.55f)
            {
                return Color.Lerp(lowChargeColor, midChargeColor, t / 0.55f);
            }

            return Color.Lerp(midChargeColor, fullChargeColor, (t - 0.55f) / 0.45f);
        }

        private bool TryEnsureUI()
        {
            if (uiRoot != null)
                return true;

            if (uiPrefab == null)
                return false;

            uiRoot = Instantiate(uiPrefab, uiParent, false);
            spawnedFromPrefab = true;

            if (ringContainer == null)
            {
                Transform ringChild = uiRoot.transform.Find("CrosshairChargeRing");
                ringContainer = ringChild != null
                    ? ringChild.GetComponent<RectTransform>()
                    : uiRoot.GetComponent<RectTransform>();
            }
            if (canvasGroup == null)
                canvasGroup = uiRoot.GetComponentInChildren<CanvasGroup>(true);

            Image[] images = uiRoot.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img == null) continue;

                if (fillImage == null && (img.name == "ChargeFill" || img.type == Image.Type.Filled))
                {
                    fillImage = img;
                }
                else if (glowImage == null && img.name == "ChargeGlow")
                {
                    glowImage = img;
                }
            }

            ConfigureBoundImages();
            HideImmediate();
            return true;
        }

        private void ConfigureBoundImages()
        {
            if (fillImage != null)
            {
                fillImage.type = Image.Type.Filled;
                fillImage.fillMethod = Image.FillMethod.Radial360;
                fillImage.fillOrigin = (int)Image.Origin360.Top;
                fillImage.fillClockwise = true;
                fillImage.fillAmount = 0f;
                fillImage.raycastTarget = false;
            }

            if (glowImage != null)
            {
                glowImage.raycastTarget = false;
                Color c = glowImage.color;
                c.a = 0f;
                glowImage.color = c;
            }
        }
    }
}
