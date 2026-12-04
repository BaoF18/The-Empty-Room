using UnityEngine;

namespace TER.Puzzles.Pouring
{
    /// <summary>
    /// Generates procedural fallback AudioClips for the pouring puzzle when no clips are assigned in the Inspector.
    /// </summary>
    public static class PouringAudioSynthesizer
    {
        private const int SampleRate = 44100;

        private static AudioClip cachedPumpClip;
        private static AudioClip cachedBlockedClip;
        private static AudioClip cachedWinClip;

        public static AudioClip GetPumpWaterClip(AudioClip existing = null)
        {
            if (existing != null)
                return existing;

            if (cachedPumpClip != null)
                return cachedPumpClip;

            const float duration = 0.42f;
            int totalSamples = (int)(SampleRate * duration);
            float[] samples = new float[totalSamples];

            float lowPass = 0f;
            float phase = 0f;
            System.Random rng = new System.Random(1337);

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / totalSamples;
                float timeSec = (float)i / SampleRate;

                // Soft envelope: quick fade in, smooth tail out
                float envelope = 1f;
                if (t < 0.08f)
                    envelope = t / 0.08f;
                else if (t > 0.65f)
                    envelope = (1f - t) / 0.35f;

                // Filtered noise for flowing water texture
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.08f, 0.22f, Mathf.Sin(t * Mathf.PI));
                lowPass += cutoff * (white - lowPass);

                // Subtle rising bubble resonance
                float bubbleFreq = Mathf.Lerp(260f, 520f, t) + Mathf.Sin(timeSec * 45f) * 35f;
                phase += 2f * Mathf.PI * bubbleFreq / SampleRate;
                float bubble = Mathf.Sin(phase) * 0.14f * (0.5f + 0.5f * Mathf.Sin(timeSec * 28f));

                samples[i] = Mathf.Clamp((lowPass * 0.55f + bubble) * envelope * 0.65f, -1f, 1f);
            }

            cachedPumpClip = AudioClip.Create("Pouring_Water_Pump", totalSamples, 1, SampleRate, false);
            cachedPumpClip.SetData(samples, 0);
            return cachedPumpClip;
        }

        public static AudioClip GetBlockedClip(AudioClip existing = null)
        {
            if (existing != null)
                return existing;

            if (cachedBlockedClip != null)
                return cachedBlockedClip;

            const float duration = 0.14f;
            int totalSamples = (int)(SampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / totalSamples;
                float timeSec = (float)i / SampleRate;
                float freq = Mathf.Lerp(220f, 140f, t);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * timeSec);
                float env = (1f - t) * (1f - t);
                samples[i] = wave * env * 0.3f;
            }

            cachedBlockedClip = AudioClip.Create("Pouring_Blocked", totalSamples, 1, SampleRate, false);
            cachedBlockedClip.SetData(samples, 0);
            return cachedBlockedClip;
        }

        public static AudioClip GetWinClip(AudioClip existing = null)
        {
            if (existing != null)
                return existing;

            if (cachedWinClip != null)
                return cachedWinClip;

            const float duration = 0.55f;
            int totalSamples = (int)(SampleRate * duration);
            float[] samples = new float[totalSamples];

            float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5, E5, G5, C6
            float noteDuration = duration / freqs.Length;

            for (int i = 0; i < totalSamples; i++)
            {
                float timeSec = (float)i / SampleRate;
                int noteIndex = Mathf.Clamp((int)(timeSec / noteDuration), 0, freqs.Length - 1);
                float localProgress = (timeSec - noteIndex * noteDuration) / noteDuration;

                float freq = freqs[noteIndex];
                float wave = Mathf.Sin(2f * Mathf.PI * freq * timeSec) * 0.75f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2f * timeSec) * 0.25f;

                float env = Mathf.Sin(Mathf.Min(localProgress / 0.15f, 1f) * Mathf.PI * 0.5f) * (1f - localProgress);
                samples[i] = wave * env * 0.35f;
            }

            cachedWinClip = AudioClip.Create("Pouring_Win_Chime", totalSamples, 1, SampleRate, false);
            cachedWinClip.SetData(samples, 0);
            return cachedWinClip;
        }
    }
}
