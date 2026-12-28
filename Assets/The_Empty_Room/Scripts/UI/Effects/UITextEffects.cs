using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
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
        /// Fades a TMP_Text component alpha smoothly from its current alpha to toAlpha over duration.
        /// </summary>
        public static IEnumerator FadeTextTo(TMP_Text text, float toAlpha, float duration, bool useUnscaledTime = true)
        {
            if (text == null) yield break;

            Color c = text.color;
            float fromAlpha = c.a;
            float clampedTarget = Mathf.Clamp01(toAlpha);

            if (duration <= 0f)
            {
                c.a = clampedTarget;
                text.color = c;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                c = text.color;
                c.a = Mathf.Lerp(fromAlpha, clampedTarget, t);
                text.color = c;
                yield return null;
            }

            c = text.color;
            c.a = clampedTarget;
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
        /// Fades a CanvasGroup alpha smoothly from its current alpha to toAlpha over duration.
        /// </summary>
        public static IEnumerator FadeCanvasGroupTo(
            CanvasGroup canvasGroup,
            float toAlpha,
            float duration,
            bool useUnscaledTime = true)
        {
            if (canvasGroup == null) yield break;

            float fromAlpha = canvasGroup.alpha;
            float clampedTarget = Mathf.Clamp01(toAlpha);

            if (duration <= 0f)
            {
                canvasGroup.alpha = clampedTarget;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                canvasGroup.alpha = Mathf.Lerp(fromAlpha, clampedTarget, t);
                yield return null;
            }

            canvasGroup.alpha = clampedTarget;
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

        private const string DefaultScrambleChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%&*";

        /// <summary>
        /// Reveals text one character at a time from left to right.
        /// Each character cycles through random glyphs before locking permanently to its target character.
        /// Uses SetCharArray to minimize GC allocations during playback.
        /// </summary>
        public static IEnumerator ScrambleRevealText(
            TMP_Text text,
            string targetText,
            float durationPerChar = 0.08f,
            float tickInterval = 0.025f,
            string scrambleChars = null,
            bool useUnscaledTime = true,
            Action onTick = null)
        {
            if (text == null) yield break;

            if (string.IsNullOrEmpty(targetText))
            {
                text.text = string.Empty;
                yield break;
            }

            if (string.IsNullOrEmpty(scrambleChars))
            {
                scrambleChars = DefaultScrambleChars;
            }

            int totalLength = targetText.Length;
            char[] buffer = new char[totalLength];
            int scramblePoolLength = scrambleChars.Length;

            float safeDuration = Mathf.Max(0f, durationPerChar);
            float safeInterval = Mathf.Max(0.005f, tickInterval);

            for (int i = 0; i < totalLength; i++)
            {
                char targetChar = targetText[i];

                // Keep whitespace/newlines immediately without scrambling.
                if (char.IsWhiteSpace(targetChar) || safeDuration <= 0f)
                {
                    buffer[i] = targetChar;
                    text.SetCharArray(buffer, 0, i + 1);
                    continue;
                }

                float elapsed = 0f;
                float nextTick = 0f;

                while (elapsed < safeDuration)
                {
                    if (elapsed >= nextTick)
                    {
                        nextTick = elapsed + safeInterval;
                        buffer[i] = scrambleChars[UnityEngine.Random.Range(0, scramblePoolLength)];
                        text.SetCharArray(buffer, 0, i + 1);
                        onTick?.Invoke();
                    }

                    elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    yield return null;
                }

                // Lock this character permanently before moving on to the next one.
                buffer[i] = targetChar;
                text.SetCharArray(buffer, 0, i + 1);
            }

            text.text = targetText;
            onTick?.Invoke();
        }

        /// <summary>
        /// Simulates a neon sign powering on with irregular alpha flickers before stabilizing at targetAlpha.
        /// </summary>
        public static IEnumerator NeonFlickerText(
            TMP_Text text,
            float duration = 0.65f,
            float minAlpha = 0.05f,
            float targetAlpha = 1f,
            int flickerCount = 5,
            bool useUnscaledTime = true,
            Action<bool> onFlickerStateChanged = null)
        {
            if (text == null) yield break;

            Color c = text.color;
            float clampedMin = Mathf.Clamp01(minAlpha);
            float clampedTarget = Mathf.Clamp01(targetAlpha);

            if (duration <= 0f || flickerCount <= 0)
            {
                c.a = clampedTarget;
                text.color = c;
                onFlickerStateChanged?.Invoke(true);
                yield break;
            }

            // Build irregular on/off step intervals across the requested duration.
            int steps = flickerCount * 2;
            float elapsedTotal = 0f;
            float remaining = duration;

            for (int step = 0; step < steps; step++)
            {
                bool isOn = (step % 2) == 1;
                float stepsLeft = steps - step;
                float avgStepTime = remaining / stepsLeft;

                // Shorter off dips near the end create a realistic neon warm-up cadence.
                float jitter = UnityEngine.Random.Range(0.45f, 1.45f);
                float stepDuration = (step == steps - 1)
                    ? remaining
                    : Mathf.Clamp(avgStepTime * jitter, 0.015f, remaining);

                float alpha = isOn
                    ? clampedTarget * UnityEngine.Random.Range(0.75f, 1f)
                    : Mathf.Lerp(clampedMin, clampedTarget, UnityEngine.Random.Range(0f, 0.25f));

                c.a = alpha;
                text.color = c;
                onFlickerStateChanged?.Invoke(isOn);

                float stepElapsed = 0f;
                while (stepElapsed < stepDuration)
                {
                    float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    stepElapsed += dt;
                    elapsedTotal += dt;
                    yield return null;
                }

                remaining = Mathf.Max(0f, duration - elapsedTotal);
            }

            c.a = clampedTarget;
            text.color = c;
            onFlickerStateChanged?.Invoke(true);
        }

        /// <summary>
        /// Smoothly animates a UI Image's fillAmount from its current value to targetFill.
        /// Use Image.Type = Filled, Fill Method = Horizontal, Origin = Left for left-to-right hover bars.
        /// </summary>
        public static IEnumerator FillImage(Image image, float targetFill, float duration, bool useUnscaledTime = true)
        {
            if (image == null) yield break;

            float startFill = image.fillAmount;
            float clampedTarget = Mathf.Clamp01(targetFill);

            if (duration <= 0f)
            {
                image.fillAmount = clampedTarget;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                image.fillAmount = Mathf.Lerp(startFill, clampedTarget, t);
                yield return null;
            }

            image.fillAmount = clampedTarget;
        }

        /// <summary>
        /// Scales a Transform down slightly from baseScale and then springs back to baseScale to simulate a button press.
        /// </summary>
        public static IEnumerator PunchScale(
            Transform target,
            Vector3 baseScale,
            float pressedScaleMultiplier = 0.92f,
            float downDuration = 0.06f,
            float upDuration = 0.1f,
            bool useUnscaledTime = true)
        {
            if (target == null) yield break;

            Vector3 pressedScale = baseScale * pressedScaleMultiplier;
            yield return ScaleTransform(target, pressedScale, downDuration, useUnscaledTime);
            yield return ScaleTransform(target, baseScale, upDuration, useUnscaledTime);
        }

        /// <summary>
        /// Plays a one-shot UI sound effect safely without interrupting other clips on the same AudioSource.
        /// </summary>
        public static void PlaySound(AudioSource source, AudioClip clip, float volume = 1f)
        {
            if (source == null || clip == null || !source.isActiveAndEnabled) return;
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        /// <summary>
        /// Smoothly slides a RectTransform's anchoredPosition from fromPos to toPos with an ease-out curve.
        /// </summary>
        public static IEnumerator SlideRectTransform(
            RectTransform target,
            Vector2 fromPos,
            Vector2 toPos,
            float duration,
            bool useUnscaledTime = true)
        {
            if (target == null) yield break;

            target.anchoredPosition = fromPos;

            if (duration <= 0f)
            {
                target.anchoredPosition = toPos;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                target.anchoredPosition = Vector2.LerpUnclamped(fromPos, toPos, eased);
                yield return null;
            }

            target.anchoredPosition = toPos;
        }
    }
}

