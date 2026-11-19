using UnityEngine;

namespace TER.MiniGame.ParkingTV.Audio
{
    /// <summary>
    /// Bộ tổng hợp âm thanh thủ tục (Procedural Audio Synthesizer) cho Minigame Đỗ xe:
    /// Tự động sinh ra tiếng còi bíp bíp, tiếng máy nổ idle, tiếng máy chạy và nhạc chuông chiến thắng bằng code
    /// nếu người dùng chưa kịp kéo file âm thanh vào Inspector.
    /// </summary>
    public static class ParkingAudioSynthesizer
    {
        private static AudioClip cachedHornClip;
        private static AudioClip cachedIdleClip;
        private static AudioClip cachedDriveClip;
        private static AudioClip cachedSuccessClip;
        private static AudioClip cachedBgmClip;

        public static AudioClip GetHornBeep(AudioClip userClip)
        {
            if (userClip != null) return userClip;
            if (cachedHornClip != null) return cachedHornClip;

            // Tạo tiếng còi bíp bíp 2 hồi (Beep-Beep: ~440Hz & 554Hz)
            int sampleRate = 44100;
            float duration = 0.35f;
            int totalSamples = (int)(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                // 2 tiếng bíp: hồi 1 (0.0s -> 0.12s), nghỉ (0.12s -> 0.18s), hồi 2 (0.18s -> 0.30s)
                bool isBeep1 = t < 0.12f;
                bool isBeep2 = t >= 0.18f && t < 0.30f;

                if (isBeep1 || isBeep2)
                {
                    float localT = isBeep1 ? t : (t - 0.18f);
                    // Fade in và fade out nhẹ để tránh tiếng click
                    float envelope = Mathf.Sin((localT / 0.12f) * Mathf.PI);

                    // Hòa âm hai nốt còi xe cổ điển: A4 (440Hz) và C#5 (554Hz)
                    float tone1 = Mathf.Sin(2f * Mathf.PI * 440f * t);
                    float tone2 = Mathf.Sin(2f * Mathf.PI * 554f * t);
                    float tone = (tone1 * 0.6f + tone2 * 0.4f);

                    samples[i] = tone * envelope * 0.5f;
                }
                else
                {
                    samples[i] = 0f;
                }
            }

            cachedHornClip = AudioClip.Create("Procedural_HornBeep", totalSamples, 1, sampleRate, false);
            cachedHornClip.SetData(samples, 0);
            return cachedHornClip;
        }

        public static AudioClip GetEngineIdle(AudioClip userClip)
        {
            if (userClip != null) return userClip;
            if (cachedIdleClip != null) return cachedIdleClip;

            // Tiếng rù rù trầm lúc xe đứng yên (~45Hz)
            int sampleRate = 44100;
            float duration = 1.0f;
            int totalSamples = (int)(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                // Sóng vuông mềm + sóng sin tần số thấp
                float fundamental = Mathf.Sin(2f * Mathf.PI * 45f * t);
                float sub = Mathf.Sin(2f * Mathf.PI * 90f * t) * 0.4f;
                float noise = (Random.value * 2f - 1f) * 0.08f;

                samples[i] = (fundamental + sub + noise) * 0.25f;
            }

            cachedIdleClip = AudioClip.Create("Procedural_EngineIdle", totalSamples, 1, sampleRate, false);
            cachedIdleClip.SetData(samples, 0);
            return cachedIdleClip;
        }

        public static AudioClip GetEngineDrive(AudioClip userClip)
        {
            if (userClip != null) return userClip;
            if (cachedDriveClip != null) return cachedDriveClip;

            // Tiếng gầm rú tăng tốc (~110Hz)
            int sampleRate = 44100;
            float duration = 1.0f;
            int totalSamples = (int)(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float fundamental = Mathf.Sin(2f * Mathf.PI * 110f * t);
                float harmonic = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.5f;
                float subHarmonic = Mathf.Sin(2f * Mathf.PI * 330f * t) * 0.25f;
                float noise = (Random.value * 2f - 1f) * 0.12f;

                samples[i] = (fundamental + harmonic + subHarmonic + noise) * 0.3f;
            }

            cachedDriveClip = AudioClip.Create("Procedural_EngineDrive", totalSamples, 1, sampleRate, false);
            cachedDriveClip.SetData(samples, 0);
            return cachedDriveClip;
        }

        public static AudioClip GetSuccessChime(AudioClip userClip)
        {
            if (userClip != null) return userClip;
            if (cachedSuccessClip != null) return cachedSuccessClip;

            // Chuỗi hợp âm vinh quang 8-bit: C5 (523Hz) -> E5 (659Hz) -> G5 (784Hz) -> C6 (1046Hz)
            int sampleRate = 44100;
            float noteDuration = 0.12f;
            float[] notes = new float[] { 523.25f, 659.25f, 783.99f, 1046.50f };
            float totalDuration = noteDuration * notes.Length + 0.3f;
            int totalSamples = (int)(sampleRate * totalDuration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                int noteIndex = Mathf.FloorToInt(t / noteDuration);

                if (noteIndex < notes.Length)
                {
                    float freq = notes[noteIndex];
                    float localT = t - (noteIndex * noteDuration);
                    float env = Mathf.Exp(-localT * 8f);
                    float wave = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t);
                    samples[i] = wave * env * 0.4f;
                }
                else
                {
                    // Ngân nốt cuối
                    float localT = t - (notes.Length * noteDuration);
                    float env = Mathf.Exp(-localT * 4f);
                    float wave = Mathf.Sin(2f * Mathf.PI * notes[notes.Length - 1] * t);
                    samples[i] = wave * env * 0.4f;
                }
            }

            cachedSuccessClip = AudioClip.Create("Procedural_SuccessChime", totalSamples, 1, sampleRate, false);
            cachedSuccessClip.SetData(samples, 0);
            return cachedSuccessClip;
        }

        public static AudioClip GetArcadeBGM(AudioClip userClip)
        {
            if (userClip != null) return userClip;
            if (cachedBgmClip != null) return cachedBgmClip;

            // Giai điệu nền vui nhộn cổ điển (Chiptune 8-bar loop)
            int sampleRate = 44100;
            float tempo = 120f; // BPM
            float beatDur = 60f / tempo;
            float totalDur = beatDur * 8f; // 8 beats loop (~4s)
            int totalSamples = (int)(sampleRate * totalDur);
            float[] samples = new float[totalSamples];

            float[] melody = new float[] { 261.63f, 329.63f, 392.00f, 523.25f, 392.00f, 329.63f, 293.66f, 261.63f };

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                int beatIdx = Mathf.Clamp(Mathf.FloorToInt(t / beatDur), 0, melody.Length - 1);
                float freq = melody[beatIdx];
                float localT = t % beatDur;

                // Sóng vuông chiptune dịu êm
                float phase = (t * freq) % 1.0f;
                float square = phase < 0.5f ? 0.5f : -0.5f;
                float env = 1f - (localT / beatDur) * 0.6f;

                samples[i] = square * env * 0.12f;
            }

            cachedBgmClip = AudioClip.Create("Procedural_ArcadeBGM", totalSamples, 1, sampleRate, false);
            cachedBgmClip.SetData(samples, 0);
            return cachedBgmClip;
        }
    }
}

