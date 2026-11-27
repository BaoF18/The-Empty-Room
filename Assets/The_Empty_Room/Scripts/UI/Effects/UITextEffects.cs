using System;
using System.Collections;
using UnityEngine;
using TMPro;

namespace TER.UI.Effects
{
    /// <summary>
    /// Reusable UI animation utilities for text fading and rolling number effects.
    /// Can be called from any script or UI system without code duplication.
    /// </summary>
    public static class UITextEffects
    {
        /// <summary>
        /// Fades a TMP_Text component alpha smoothly from startAlpha to endAlpha over duration.
        /// </summary>
        public static IEnumerator FadeText(TMP_Text text, float fromAlpha, float toAlpha, float duration)
        {
            if (text == null) yield break;

            Color c = text.color;
            c.a = fromAlpha;
            text.color = c;

            if (duration <= 0f)
            {
                c.a = toAlpha;
                text.color = c;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                c.a = Mathf.Lerp(fromAlpha, toAlpha, t);
                text.color = c;
                yield return null;
            }

            c.a = toAlpha;
            text.color = c;
        }

        /// <summary>
        /// Fades a CanvasGroup alpha smoothly from startAlpha to endAlpha over duration.
        /// </summary>
        public static IEnumerator FadeCanvasGroup(CanvasGroup canvasGroup, float fromAlpha, float toAlpha, float duration)
        {
            if (canvasGroup == null) yield break;

            canvasGroup.alpha = fromAlpha;

            if (duration <= 0f)
            {
                canvasGroup.alpha = toAlpha;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
                yield return null;
            }

            canvasGroup.alpha = toAlpha;
        }

        /// <summary>
        /// Creates a sci-fi number rolling / decoder effect that gradually locks digits to targetNumber.
        /// </summary>
        /// <param name="text">The TMP_Text component to update.</param>
        /// <param name="prefix">Prefix string, e.g. 'Level '.</param>
        /// <param name="targetNumber">The final settled number, e.g. 29.</param>
        /// <param name="digitCount">Number of digits with leading zeroes, e.g. 3 for '029'.</param>
        /// <param name="duration">Total animation time in seconds.</param>
        /// <param name="tickInterval">Interval between digit rolls.</param>
        /// <param name="onTick">Callback invoked whenever digits roll (e.g. for SFX).</param>
        public static IEnumerator RollNumber(
            TMP_Text text,
            string prefix,
            int targetNumber,
            int digitCount,
            float duration,
            float tickInterval = 0.05f,
            Action onTick = null)
        {
            if (text == null) yield break;

            string targetFormatted = targetNumber.ToString("D" + digitCount);
            if (targetFormatted.Length > digitCount)
            {
                digitCount = targetFormatted.Length;
            }

            char[] currentDigits = new char[digitCount];
            float elapsed = 0f;
            float nextTick = 0f;

            // Decoder effect: digits lock in sequence from left to right as time progresses
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);

                if (elapsed >= nextTick)
                {
                    nextTick = elapsed + tickInterval;

                    for (int i = 0; i < digitCount; i++)
                    {
                        // Stagger lock timing for each digit (last digit locks at progress = 1.0)
                        float lockThreshold = (float)(i + 1) / (digitCount + 1);
                        if (progress >= lockThreshold)
                        {
                            currentDigits[i] = targetFormatted[i];
                        }
                        else
                        {
                            currentDigits[i] = (char)('0' + UnityEngine.Random.Range(0, 10));
                        }
                    }

                    text.text = prefix + new string(currentDigits);
                    onTick?.Invoke();
                }

                yield return null;
            }

            // Ensure exact target is set at completion
            text.text = prefix + targetFormatted;
            onTick?.Invoke();
        }

        /// <summary>
        /// Smoothly scales a Transform from its current localScale to targetScale over duration.
        /// </summary>
        public static IEnumerator ScaleTransform(Transform target, Vector3 targetScale, float duration, bool useUnscaledTime = true)
        {
            if (target == null) yield break;

            Vector3 startScale = target.localScale;
            if (duration <= 0f)
            {
                target.localScale = targetScale;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                target.localScale = Vector3.LerpUnclamped(startScale, targetScale, t);
                yield return null;
            }

            target.localScale = targetScale;
        }

        /// <summary>
        /// Smoothly transitions a TMP_Text color from its current color to targetColor over duration.
        /// </summary>
        public static IEnumerator TransitionTextColor(TMP_Text text, Color targetColor, float duration, bool useUnscaledTime = true)
        {
            if (text == null) yield break;

            Color startColor = text.color;
            if (duration <= 0f)
            {
                text.color = targetColor;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                text.color = Color.Lerp(startColor, targetColor, t);
                yield return null;
            }

            text.color = targetColor;
        }

        /// <summary>
        /// Enables or disables the underline style on a TMP_Text component.
        /// </summary>
        public static void SetTextUnderline(TMP_Text text, bool underline)
        {
            if (text == null) return;

            if (underline)
            {
                text.fontStyle |= FontStyles.Underline;
            }
            else
            {
                text.fontStyle &= ~FontStyles.Underline;
            }
        }
    }
}

