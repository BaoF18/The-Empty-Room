using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Base view class for Screen-Space health bar widgets (overhead standard/elite bars and boss HUD bars).
    /// Provides smooth alpha fading and a Genshin-style trailing delayed damage fill.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    [RequireComponent(typeof(CanvasGroup))]
    public abstract class HealthBarViewBase : MonoBehaviour
    {
        [Header("Core Visuals")]
        [SerializeField] protected Image fillImage;
        [SerializeField] protected Image delayedFillImage;
        [SerializeField] protected TMP_Text nameText;
        [SerializeField] protected CanvasGroup canvasGroup;

        [Header("Delayed Damage Trail (Genshin Style)")]
        [Tooltip("Delay (seconds) after taking damage before the trailing white/amber bar begins catching up.")]
        [Min(0f)]
        [SerializeField] protected float delayedTrailHold = 0.22f;

        [Tooltip("Speed (normalized HP per second) at which the trailing damage bar catches up to current health.")]
        [Min(0.1f)]
        [SerializeField] protected float delayedTrailSpeed = 1.6f;

        protected RectTransform cachedRectTransform;
        protected IHealthBarTarget boundTarget;

        private float targetFill = 1f;
        private float delayedFill = 1f;
        private float delayedHoldTimer;

        public IHealthBarTarget BoundTarget => boundTarget;
        public float CurrentAlpha => canvasGroup != null ? canvasGroup.alpha : 0f;

        protected virtual void Awake()
        {
            CacheCoreComponents();
        }

        protected void CacheCoreComponents()
        {
            if (cachedRectTransform == null)
                cachedRectTransform = GetComponent<RectTransform>();

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        /// <summary>
        /// Binds this view to a target and immediately synchronizes its visual fill and label.
        /// </summary>
        public virtual void Bind(IHealthBarTarget target)
        {
            CacheCoreComponents();

            if (boundTarget != null)
            {
                boundTarget.OnHealthChanged -= HandleTargetHealthChanged;
            }

            boundTarget = target;
            if (boundTarget == null)
                return;

            boundTarget.OnHealthChanged += HandleTargetHealthChanged;

            ApplyDisplayName(boundTarget.DisplayName, boundTarget.Style);
            SetHealth(boundTarget.HealthNormalized, instant: true);
        }

        /// <summary>
        /// Detaches this view from its current target and resets its alpha.
        /// </summary>
        public virtual void Unbind()
        {
            if (boundTarget != null)
            {
                boundTarget.OnHealthChanged -= HandleTargetHealthChanged;
                boundTarget = null;
            }

            SetAlphaImmediate(0f);
        }

        /// <summary>
        /// Updates the primary health fill and triggers or snaps the trailing damage bar.
        /// </summary>
        public void SetHealth(float normalized, bool instant)
        {
            float clamped = Mathf.Clamp01(normalized);
            bool tookDamage = clamped < targetFill - 0.0001f;
            targetFill = clamped;

            if (fillImage != null)
                fillImage.fillAmount = targetFill;

            if (instant || targetFill >= delayedFill)
            {
                delayedFill = targetFill;
                delayedHoldTimer = 0f;
                if (delayedFillImage != null)
                    delayedFillImage.fillAmount = delayedFill;
            }
            else if (tookDamage)
            {
                delayedHoldTimer = delayedTrailHold;
            }
        }

        /// <summary>
        /// Advances the trailing damage bar animation each frame while visible.
        /// </summary>
        public void TickVisuals(float deltaTime)
        {
            if (delayedFillImage == null || delayedFill <= targetFill)
                return;

            if (delayedHoldTimer > 0f)
            {
                delayedHoldTimer -= deltaTime;
                return;
            }

            delayedFill = Mathf.MoveTowards(delayedFill, targetFill, delayedTrailSpeed * deltaTime);
            delayedFillImage.fillAmount = delayedFill;
        }

        /// <summary>
        /// Smoothly moves alpha toward targetAlpha at the specified speed (units per second).
        /// </summary>
        public float MoveAlphaTowards(float targetAlpha, float fadeSpeed, float deltaTime)
        {
            if (canvasGroup == null)
                return targetAlpha;

            float next = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, fadeSpeed * deltaTime);
            canvasGroup.alpha = next;
            return next;
        }

        public void SetAlphaImmediate(float alpha)
        {
            if (canvasGroup != null)
                canvasGroup.alpha = Mathf.Clamp01(alpha);
        }

        protected virtual void ApplyDisplayName(string displayName, HealthBarStyle style)
        {
            if (nameText == null)
                return;

            bool showName = !string.IsNullOrEmpty(displayName) && style != HealthBarStyle.Standard;
            nameText.gameObject.SetActive(showName);
            if (showName)
                nameText.text = displayName;
        }

        private void HandleTargetHealthChanged(IHealthBarTarget target)
        {
            if (target == boundTarget)
                SetHealth(target.HealthNormalized, instant: false);
        }

        protected virtual void OnDestroy()
        {
            if (boundTarget != null)
            {
                boundTarget.OnHealthChanged -= HandleTargetHealthChanged;
                boundTarget = null;
            }
        }
    }
}
