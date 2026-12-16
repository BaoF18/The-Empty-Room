using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace TER.UI.Effects
{
    /// <summary>
    /// Plays a selected UITextEffects animation on a TMP_Text component.
    /// Can be triggered directly from Button OnClick events or automatically replayed
    /// when external scripts change the TMP_Text string via TMPro_EventManager (no Update loop).
    /// </summary>
    [DisallowMultipleComponent]
    public class UITextEffectPlayer : MonoBehaviour
    {
        public enum TextEffectType
        {
            ScrambleReveal,
            NeonFlicker
        }

        [Header("Target")]
        [SerializeField] private TMP_Text targetText;

        [Header("Effect Selection")]
        [SerializeField] private TextEffectType effectType = TextEffectType.ScrambleReveal;
        [SerializeField] private bool playOnEnable = true;

        [Tooltip("Automatically replays the selected effect when another script changes TMP_Text.text. Uses TMPro_EventManager (zero Update cost).")]
        [SerializeField] private bool replayOnTextChanged = true;

        [SerializeField] private bool useUnscaledTime = true;

        [Header("Scramble Reveal Settings")]
        [SerializeField, Min(0f)] private float durationPerChar = 0.08f;
        [SerializeField, Min(0.005f)] private float tickInterval = 0.025f;
        [SerializeField] private string scrambleChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%&*";

        [Header("Neon Flicker Settings")]
        [SerializeField, Min(0f)] private float neonDuration = 0.65f;
        [SerializeField, Range(0f, 1f)] private float neonMinAlpha = 0.05f;
        [Tooltip("When enabled, NeonFlicker restores the TMP_Text's original vertex color and alpha instead of overriding alpha.")]
        [SerializeField] private bool useOriginalColorAlpha = true;
        [SerializeField, Range(0f, 1f)] private float neonTargetAlpha = 1f;
        [SerializeField, Min(0)] private int neonFlickerCount = 5;

        [Header("Events")]
        [SerializeField] private UnityEvent onEffectStarted;
        [SerializeField] private UnityEvent onEffectCompleted;

        private Coroutine _activeCoroutine;
        private string _lastResolvedText;
        private bool _isPlayingInternal;
        private Color _originalColor;
        private bool _hasOriginalColor;

        private void Awake()
        {
            if (targetText == null)
            {
                targetText = GetComponent<TMP_Text>();
            }

            if (targetText != null)
            {
                _lastResolvedText = targetText.text;
                CaptureOriginalColor();
            }
        }

        private void OnEnable()
        {
            if (targetText == null)
            {
                targetText = GetComponent<TMP_Text>();
            }

            if (targetText == null)
            {
                return;
            }

            _lastResolvedText = targetText.text;
            if (!_hasOriginalColor)
            {
                CaptureOriginalColor();
            }

            if (replayOnTextChanged)
            {
                TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTmpTextChanged);
            }

            if (playOnEnable)
            {
                PlayEffect();
            }
        }

        private void OnDisable()
        {
            if (replayOnTextChanged)
            {
                TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTmpTextChanged);
            }

            StopActiveCoroutine(restoreFinalState: _isPlayingInternal);
        }

        /// <summary>
        /// Triggers the effect configured in the Inspector. Safe to bind directly to a Button OnClick event.
        /// </summary>
        public void PlayEffect()
        {
            if (targetText == null) return;
            PlayEffectInternal(effectType, _isPlayingInternal ? _lastResolvedText : targetText.text);
        }

        /// <summary>
        /// Explicitly plays the ScrambleReveal effect via UITextEffects.
        /// </summary>
        public void PlayScramble()
        {
            if (targetText == null) return;
            PlayEffectInternal(TextEffectType.ScrambleReveal, _isPlayingInternal ? _lastResolvedText : targetText.text);
        }

        /// <summary>
        /// Explicitly plays the NeonFlicker effect via UITextEffects.
        /// </summary>
        public void PlayNeonFlicker()
        {
            if (targetText == null) return;
            PlayEffectInternal(TextEffectType.NeonFlicker, _isPlayingInternal ? _lastResolvedText : targetText.text);
        }

        /// <summary>
        /// Updates the target text and immediately replays the configured effect.
        /// </summary>
        public void PlayEffectWithText(string newText)
        {
            if (targetText == null) return;
            string safeText = newText ?? string.Empty;
            PlayEffectInternal(effectType, safeText);
        }

        /// <summary>
        /// Stops the running effect immediately and restores the settled text/alpha.
        /// </summary>
        public void StopEffect()
        {
            StopActiveCoroutine(restoreFinalState: true);
        }

        private void OnTmpTextChanged(UnityEngine.Object obj)
        {
            if (_isPlayingInternal || obj != targetText || targetText == null)
            {
                return;
            }

            string currentText = targetText.text;

            // Ignore TMP rebuild events caused by color, font, or layout updates with unchanged text.
            if (string.Equals(currentText, _lastResolvedText, StringComparison.Ordinal))
            {
                return;
            }

            _lastResolvedText = currentText;
            PlayEffectInternal(effectType, currentText);
        }

        private void PlayEffectInternal(TextEffectType selectedEffect, string textToDisplay)
        {
            // Refresh the cached color only when idle so we never capture a mid-flicker alpha.
            if (!_isPlayingInternal && targetText != null)
            {
                CaptureOriginalColor();
            }

            StopActiveCoroutine(restoreFinalState: false);

            _lastResolvedText = textToDisplay ?? string.Empty;

            if (!isActiveAndEnabled)
            {
                targetText.text = _lastResolvedText;
                return;
            }

            _activeCoroutine = StartCoroutine(RunEffectRoutine(selectedEffect, _lastResolvedText));
        }

        private IEnumerator RunEffectRoutine(TextEffectType selectedEffect, string textToDisplay)
        {
            _isPlayingInternal = true;
            onEffectStarted?.Invoke();

            switch (selectedEffect)
            {
                case TextEffectType.ScrambleReveal:
                    yield return UITextEffects.ScrambleRevealText(
                        targetText,
                        textToDisplay,
                        durationPerChar,
                        tickInterval,
                        scrambleChars,
                        useUnscaledTime);
                    break;

                case TextEffectType.NeonFlicker:
                    targetText.text = textToDisplay;
                    float targetAlpha = GetResolvedTargetAlpha();
                    float effectiveMinAlpha = Mathf.Min(neonMinAlpha, targetAlpha);
                    yield return UITextEffects.NeonFlickerText(
                        targetText,
                        neonDuration,
                        effectiveMinAlpha,
                        targetAlpha,
                        neonFlickerCount,
                        useUnscaledTime);
                    break;
            }

            _isPlayingInternal = false;
            _activeCoroutine = null;
            onEffectCompleted?.Invoke();
        }

        private void StopActiveCoroutine(bool restoreFinalState)
        {
            if (_activeCoroutine != null)
            {
                StopCoroutine(_activeCoroutine);
                _activeCoroutine = null;
            }

            if (restoreFinalState && targetText != null)
            {
                bool prevFlag = _isPlayingInternal;
                _isPlayingInternal = true;

                targetText.text = _lastResolvedText ?? string.Empty;

                if (_hasOriginalColor)
                {
                    Color restored = _originalColor;
                    if (!useOriginalColorAlpha)
                    {
                        restored.a = neonTargetAlpha;
                    }
                    targetText.color = restored;
                }

                _isPlayingInternal = prevFlag;
            }

            _isPlayingInternal = false;
        }

        private void CaptureOriginalColor()
        {
            _originalColor = targetText.color;
            _hasOriginalColor = true;
        }

        private float GetResolvedTargetAlpha()
        {
            if (useOriginalColorAlpha && _hasOriginalColor)
            {
                return _originalColor.a;
            }

            return neonTargetAlpha;
        }
    }
}

