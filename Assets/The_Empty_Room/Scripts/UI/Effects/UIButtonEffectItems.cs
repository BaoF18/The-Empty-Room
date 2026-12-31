using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TER.UI.Effects
{
    /// <summary>
    /// Base class for modular button effects managed by UIButtonEffects.
    /// Subclasses define only their own Inspector fields and delegate animations to UITextEffects.
    /// </summary>
    [Serializable]
    public abstract class UIButtonEffectBase
    {
        [SerializeField] private bool isEnabled = true;

        protected Coroutine ActiveCoroutine;

        public bool IsEnabled => isEnabled;

        public virtual string DisplayName => GetType().Name;

        public virtual void OnInit(UIButtonEffects owner) { }

        public virtual void OnEnable(UIButtonEffects owner) { }

        public virtual void OnPointerEnter(UIButtonEffects owner) { }

        public virtual void OnPointerExit(UIButtonEffects owner) { }

        public virtual void OnPointerDown(UIButtonEffects owner, PointerEventData eventData) { }

        public virtual void OnPointerUp(UIButtonEffects owner, PointerEventData eventData) { }

        /// <summary>
        /// Rebinds sound effects to a persistent AudioSource when a UI template is moved to a DontDestroyOnLoad overlay.
        /// </summary>
        public virtual void RebindAudioSource(AudioSource source) { }

        /// <summary>
        /// Stops this effect's coroutine and restores its idle visual state.
        /// </summary>
        public virtual void OnReset(UIButtonEffects owner)
        {
            if (owner != null && ActiveCoroutine != null)
            {
                owner.StopEffectCoroutine(ref ActiveCoroutine);
            }
        }
    }

    /// <summary>
    /// Animates a Filled Image (Horizontal, Origin = Left) from idleFillAmount to hoverFillAmount on hover.
    /// </summary>
    [Serializable]
    public class HoverFillEffect : UIButtonEffectBase
    {
        [Tooltip("UI Image with Type = Filled, Fill Method = Horizontal, Fill Origin = Left.")]
        [SerializeField] private Image hoverFillImage;
        [SerializeField, Range(0f, 1f)] private float idleFillAmount = 0f;
        [SerializeField, Range(0f, 1f)] private float hoverFillAmount = 1f;
        [SerializeField, Min(0f)] private float fillEnterDuration = 0.2f;
        [SerializeField, Min(0f)] private float fillExitDuration = 0.15f;

        public override string DisplayName => "Hover Fill Image";

        public override void OnInit(UIButtonEffects owner)
        {
            if (hoverFillImage != null)
            {
                hoverFillImage.fillAmount = idleFillAmount;
            }
        }

        public override void OnPointerEnter(UIButtonEffects owner)
        {
            if (hoverFillImage == null) return;
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.FillImage(hoverFillImage, hoverFillAmount, fillEnterDuration, owner.UseUnscaledTime));
        }

        public override void OnPointerExit(UIButtonEffects owner)
        {
            if (hoverFillImage == null) return;
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.FillImage(hoverFillImage, idleFillAmount, fillExitDuration, owner.UseUnscaledTime));
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            if (hoverFillImage != null)
            {
                hoverFillImage.fillAmount = idleFillAmount;
            }
        }
    }

    /// <summary>
    /// Scales a target Transform down slightly on press and returns it to its original scale.
    /// </summary>
    [Serializable]
    public class PressScaleEffect : UIButtonEffectBase
    {
        [Tooltip("Transform to scale when pressed. Defaults to the UIButtonEffects GameObject.")]
        [SerializeField] private Transform scaleTarget;
        [SerializeField, Range(0.5f, 1f)] private float pressedScaleMultiplier = 0.92f;
        [SerializeField, Min(0f)] private float scaleDownDuration = 0.06f;
        [SerializeField, Min(0f)] private float scaleUpDuration = 0.1f;

        [Tooltip("If enabled, keeps the button scaled down while held until released.")]
        [SerializeField] private bool holdScaleWhilePressed = false;

        private Vector3 _baseScale = Vector3.one;
        private bool _hasBaseScale;
        private bool _isPointerDown;

        public override string DisplayName => "Press Scale Punch";

        public override void OnInit(UIButtonEffects owner)
        {
            ResolveTarget(owner);
            if (scaleTarget != null)
            {
                _baseScale = scaleTarget.localScale;
                _hasBaseScale = true;
            }
        }

        public override void OnPointerDown(UIButtonEffects owner, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;

            ResolveTarget(owner);
            if (scaleTarget == null) return;
            if (!_hasBaseScale)
            {
                _baseScale = scaleTarget.localScale;
                _hasBaseScale = true;
            }

            _isPointerDown = true;

            if (holdScaleWhilePressed)
            {
                Vector3 pressedScale = _baseScale * pressedScaleMultiplier;
                owner.RestartEffectCoroutine(
                    ref ActiveCoroutine,
                    UITextEffects.ScaleTransform(scaleTarget, pressedScale, scaleDownDuration, owner.UseUnscaledTime));
            }
            else
            {
                owner.RestartEffectCoroutine(
                    ref ActiveCoroutine,
                    UITextEffects.PunchScale(
                        scaleTarget,
                        _baseScale,
                        pressedScaleMultiplier,
                        scaleDownDuration,
                        scaleUpDuration,
                        owner.UseUnscaledTime));
            }
        }

        public override void OnPointerUp(UIButtonEffects owner, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;

            if (_isPointerDown && holdScaleWhilePressed && scaleTarget != null)
            {
                owner.RestartEffectCoroutine(
                    ref ActiveCoroutine,
                    UITextEffects.ScaleTransform(scaleTarget, _baseScale, scaleUpDuration, owner.UseUnscaledTime));
            }

            _isPointerDown = false;
        }

        public override void OnPointerExit(UIButtonEffects owner)
        {
            if (_isPointerDown && holdScaleWhilePressed && scaleTarget != null)
            {
                owner.RestartEffectCoroutine(
                    ref ActiveCoroutine,
                    UITextEffects.ScaleTransform(scaleTarget, _baseScale, scaleUpDuration, owner.UseUnscaledTime));
                _isPointerDown = false;
            }
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            _isPointerDown = false;
            if (scaleTarget != null && _hasBaseScale)
            {
                scaleTarget.localScale = _baseScale;
            }
        }

        private void ResolveTarget(UIButtonEffects owner)
        {
            if (scaleTarget == null && owner != null)
            {
                scaleTarget = owner.transform;
            }
        }
    }

    /// <summary>
    /// Smoothly transitions a TMP_Text color on hover while preserving its original RGBA (including alpha).
    /// Skips cleanly if targetText is left unassigned.
    /// </summary>
    [Serializable]
    public class HoverTextColorEffect : UIButtonEffectBase
    {
        [SerializeField] private TMP_Text targetText;
        [SerializeField] private Color hoverColor = Color.white;
        [SerializeField, Min(0f)] private float enterDuration = 0.15f;
        [SerializeField, Min(0f)] private float exitDuration = 0.15f;

        private Color _baseColor;
        private bool _hasBaseColor;

        public override string DisplayName => "Hover Text Color";

        public override void OnInit(UIButtonEffects owner)
        {
            if (targetText != null)
            {
                _baseColor = targetText.color;
                _hasBaseColor = true;
            }
        }

        public override void OnPointerEnter(UIButtonEffects owner)
        {
            if (targetText == null) return;
            if (!_hasBaseColor)
            {
                _baseColor = targetText.color;
                _hasBaseColor = true;
            }

            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.TransitionTextColor(targetText, hoverColor, enterDuration, owner.UseUnscaledTime));
        }

        public override void OnPointerExit(UIButtonEffects owner)
        {
            if (targetText == null || !_hasBaseColor) return;
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.TransitionTextColor(targetText, _baseColor, exitDuration, owner.UseUnscaledTime));
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            if (targetText != null && _hasBaseColor)
            {
                targetText.color = _baseColor;
            }
        }
    }

    /// <summary>
    /// Plays a one-shot sound effect when the pointer enters the button.
    /// </summary>
    [Serializable]
    public class HoverSoundEffect : UIButtonEffectBase
    {
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        public override string DisplayName => "Hover Sound";

        public override void OnPointerEnter(UIButtonEffects owner)
        {
            UITextEffects.PlaySound(audioSource, clip, volume);
        }

        public override void RebindAudioSource(AudioSource source)
        {
            if (source != null) audioSource = source;
        }
    }

    /// <summary>
    /// Plays a one-shot sound effect when the button is pressed down with the left mouse button.
    /// </summary>
    [Serializable]
    public class PressSoundEffect : UIButtonEffectBase
    {
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        public override string DisplayName => "Press Sound";

        public override void OnPointerDown(UIButtonEffects owner, PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            UITextEffects.PlaySound(audioSource, clip, volume);
        }

        public override void RebindAudioSource(AudioSource source)
        {
            if (source != null) audioSource = source;
        }
    }

    /// <summary>
    /// Smoothly fades a TMP_Text in when the pointer hovers the button and fades it back out on exit.
    /// Skips cleanly if targetText is left unassigned.
    /// </summary>
    [Serializable]
    public class HoverFadeTextEffect : UIButtonEffectBase
    {
        [SerializeField] private TMP_Text targetText;
        [SerializeField, Range(0f, 1f)] private float idleAlpha = 0f;
        [Tooltip("When enabled, hovering fades to the TMP_Text's initial alpha instead of hoverAlpha.")]
        [SerializeField] private bool useOriginalAlphaAsHover = true;
        [SerializeField, Range(0f, 1f)] private float hoverAlpha = 1f;
        [SerializeField, Min(0f)] private float enterDuration = 0.2f;
        [SerializeField, Min(0f)] private float exitDuration = 0.15f;

        private float _resolvedHoverAlpha = 1f;
        private bool _hasCapturedAlpha;

        public override string DisplayName => "Hover Fade Text";

        public override void OnInit(UIButtonEffects owner)
        {
            if (targetText == null) return;

            CaptureHoverAlpha();
            SetTextAlpha(idleAlpha);
        }

        public override void OnPointerEnter(UIButtonEffects owner)
        {
            if (targetText == null) return;

            if (!_hasCapturedAlpha)
            {
                CaptureHoverAlpha();
            }

            float targetAlpha = useOriginalAlphaAsHover ? _resolvedHoverAlpha : hoverAlpha;
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.FadeTextTo(targetText, targetAlpha, enterDuration, owner.UseUnscaledTime));
        }

        public override void OnPointerExit(UIButtonEffects owner)
        {
            if (targetText == null) return;

            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.FadeTextTo(targetText, idleAlpha, exitDuration, owner.UseUnscaledTime));
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            if (targetText != null)
            {
                SetTextAlpha(idleAlpha);
            }
        }

        private void CaptureHoverAlpha()
        {
            _resolvedHoverAlpha = targetText.color.a;
            _hasCapturedAlpha = true;
        }

        private void SetTextAlpha(float alpha)
        {
            Color c = targetText.color;
            c.a = Mathf.Clamp01(alpha);
            targetText.color = c;
        }
    }

    /// <summary>
    /// Shows and smoothly fades in a UI panel/object (via CanvasGroup) when the button is hovered,
    /// and fades it back out on exit. Skips cleanly if targetUI is left unassigned.
    /// </summary>
    [Serializable]
    public class HoverShowUIEffect : UIButtonEffectBase
    {
        [Tooltip("Target UI object with a CanvasGroup (Panel, Tooltip, Popup, etc.).")]
        [SerializeField] private CanvasGroup targetUI;
        [SerializeField, Range(0f, 1f)] private float idleAlpha = 0f;
        [Tooltip("When enabled, hovering fades to the CanvasGroup's initial alpha instead of hoverAlpha.")]
        [SerializeField] private bool useOriginalAlphaAsHover = true;
        [SerializeField, Range(0f, 1f)] private float hoverAlpha = 1f;
        [SerializeField, Min(0f)] private float enterDuration = 0.2f;
        [SerializeField, Min(0f)] private float exitDuration = 0.15f;
        [Tooltip("Automatically activates targetUI on hover and deactivates it when faded out to 0.")]
        [SerializeField] private bool toggleGameObjectActive = true;

        private float _resolvedHoverAlpha = 1f;
        private bool _hasCapturedAlpha;

        public override string DisplayName => "Hover Show UI";

        public override void OnInit(UIButtonEffects owner)
        {
            if (targetUI == null) return;

            CaptureHoverAlpha();
            ApplyIdleState(owner);
        }

        public override void OnPointerEnter(UIButtonEffects owner)
        {
            if (targetUI == null) return;

            if (!_hasCapturedAlpha)
            {
                CaptureHoverAlpha();
            }

            if (toggleGameObjectActive && !targetUI.gameObject.activeSelf)
            {
                targetUI.alpha = idleAlpha;
                targetUI.gameObject.SetActive(true);
            }

            float targetAlpha = useOriginalAlphaAsHover ? _resolvedHoverAlpha : hoverAlpha;
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.FadeCanvasGroupTo(targetUI, targetAlpha, enterDuration, owner.UseUnscaledTime));
        }

        public override void OnPointerExit(UIButtonEffects owner)
        {
            if (targetUI == null) return;

            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                FadeOutAndOptionallyHide(owner));
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            if (targetUI != null)
            {
                ApplyIdleState(owner);
            }
        }

        private IEnumerator FadeOutAndOptionallyHide(UIButtonEffects owner)
        {
            yield return UITextEffects.FadeCanvasGroupTo(targetUI, idleAlpha, exitDuration, owner.UseUnscaledTime);

            if (CanDeactivate(owner) && idleAlpha <= 0f)
            {
                targetUI.gameObject.SetActive(false);
            }

            ActiveCoroutine = null;
        }

        private void CaptureHoverAlpha()
        {
            _resolvedHoverAlpha = targetUI.alpha;
            _hasCapturedAlpha = true;
        }

        private void ApplyIdleState(UIButtonEffects owner)
        {
            targetUI.alpha = Mathf.Clamp01(idleAlpha);
            if (CanDeactivate(owner) && idleAlpha <= 0f)
            {
                targetUI.gameObject.SetActive(false);
            }
        }

        private bool CanDeactivate(UIButtonEffects owner)
        {
            return toggleGameObjectActive && (owner == null || targetUI.gameObject != owner.gameObject);
        }
    }

    /// <summary>
    /// Slides a RectTransform up from below into its original anchoredPosition whenever the host UI is enabled (SetActive(true)).
    /// </summary>
    [Serializable]
    public class SlideInFromBottomEffect : UIButtonEffectBase
    {
        [Tooltip("RectTransform to animate. Defaults to the UIButtonEffects GameObject.")]
        [SerializeField] private RectTransform targetRect;
        [Tooltip("Vertical distance (in UI pixels) below the original position where the slide starts.")]
        [SerializeField, Min(0f)] private float slideDistance = 80f;
        [SerializeField, Min(0f)] private float duration = 0.25f;

        private Vector2 _originalAnchoredPos;
        private bool _hasCapturedPos;

        public override string DisplayName => "Slide In From Bottom (OnEnable)";

        public override void OnInit(UIButtonEffects owner)
        {
            ResolveAndCapture(owner);
        }

        public override void OnEnable(UIButtonEffects owner)
        {
            ResolveAndCapture(owner);
            if (targetRect == null) return;

            Vector2 startPos = _originalAnchoredPos + new Vector2(0f, -slideDistance);
            owner.RestartEffectCoroutine(
                ref ActiveCoroutine,
                UITextEffects.SlideRectTransform(targetRect, startPos, _originalAnchoredPos, duration, owner.UseUnscaledTime));
        }

        public override void OnReset(UIButtonEffects owner)
        {
            base.OnReset(owner);
            if (targetRect != null && _hasCapturedPos)
            {
                targetRect.anchoredPosition = _originalAnchoredPos;
            }
        }

        private void ResolveAndCapture(UIButtonEffects owner)
        {
            if (targetRect == null && owner != null)
            {
                targetRect = owner.GetComponent<RectTransform>();
            }

            if (targetRect != null && !_hasCapturedPos)
            {
                _originalAnchoredPos = targetRect.anchoredPosition;
                _hasCapturedPos = true;
            }
        }
    }

    /// <summary>
    /// Plays a one-shot sound effect whenever the host UI is enabled (SetActive(true)).
    /// </summary>
    [Serializable]
    public class EnableSoundEffect : UIButtonEffectBase
    {
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        public override string DisplayName => "Enable Sound (OnEnable)";

        public override void OnEnable(UIButtonEffects owner)
        {
            UITextEffects.PlaySound(audioSource, clip, volume);
        }

        public override void RebindAudioSource(AudioSource source)
        {
            if (source != null) audioSource = source;
        }
    }
}

