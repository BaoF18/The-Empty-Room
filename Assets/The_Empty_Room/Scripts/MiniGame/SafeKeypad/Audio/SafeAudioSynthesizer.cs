using UnityEngine;

namespace TER.MiniGame.SafeKeypad.Audio
{
    /// <summary>
    /// Giả lập âm thanh tương tác Bàn phím số két sắt (Keypad) và âm thanh cơ khí mở két sắt bằng toán học sóng âm (Procedural Audio).
    /// Nếu lập trình viên không kéo AudioClip vào Inspector, script sẽ tự động sinh âm thanh tự nhiên tại runtime.
    /// </summary>
    public static class SafeAudioSynthesizer
    {
        private const int SAMPLE_RATE = 44100;

        /// <summary>
        /// Tiếng "Tít" điện tử ngắn khi nhấn nút số (1200Hz -> 1500Hz)
        /// </summary>
        public static AudioClip GetButtonBeep(AudioClip existing = null)
        {
            if (existing != null) return existing;

            float duration = 0.06f;
            int totalSamples = (int)(SAMPLE_RATE * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / totalSamples;
                float freq = Mathf.Lerp(1200f, 1500f, t);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)SAMPLE_RATE));

                // Fade in / out mượt mà để chống nổ loa
                float envelope = 1f;
                if (t < 0.1f) envelope = t / 0.1f;
                else if (t > 0.6f) envelope = (1f - t) / 0.4f;

                samples[i] = wave * envelope * 0.4f;
            }

            AudioClip clip = AudioClip.Create("Safe_Keypad_Beep", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng "È... È..." cảnh báo khi bấm sai mã (2 xung sóng vuông 180Hz)
        /// </summary>
        public static AudioClip GetErrorBuzz(AudioClip existing = null)
        {
            if (existing != null) return existing;

            float duration = 0.28f;
            int totalSamples = (int)(SAMPLE_RATE * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float timeSec = (float)i / SAMPLE_RATE;
                // 2 xung ngắt quãng
                bool isSoundOn = (timeSec < 0.11f) || (timeSec > 0.15f && timeSec < 0.26f);

                if (isSoundOn)
                {
                    float wave = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 180f * timeSec));
                    samples[i] = wave * 0.35f;
                }
                else
                {
                    samples[i] = 0f;
                }
            }

            AudioClip clip = AudioClip.Create("Safe_Error_Buzz", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng chuông điện tử mở khóa thành công (3 nốt thăng dần C6 -> E6 -> G6)
        /// </summary>
        public static AudioClip GetSuccessChime(AudioClip existing = null)
        {
            if (existing != null) return existing;

            float duration = 0.45f;
            int totalSamples = (int)(SAMPLE_RATE * duration);
            float[] samples = new float[totalSamples];

            float[] freqs = { 1046.5f, 1318.5f, 1568.0f }; // C6, E6, G6
            float noteDuration = duration / freqs.Length;

            for (int i = 0; i < totalSamples; i++)
            {
                float timeSec = (float)i / SAMPLE_RATE;
                int noteIndex = Mathf.Clamp((int)(timeSec / noteDuration), 0, freqs.Length - 1);
                float noteLocalTime = timeSec - (noteIndex * noteDuration);
                float noteLocalProgress = noteLocalTime / noteDuration;

                float freq = freqs[noteIndex];
                float wave = Mathf.Sin(2f * Mathf.PI * freq * timeSec) * 0.7f +
                             Mathf.Sin(2f * Mathf.PI * (freq * 2f) * timeSec) * 0.3f;

                float env = 1f - noteLocalProgress;
                samples[i] = wave * env * 0.4f;
            }

            AudioClip clip = AudioClip.Create("Safe_Success_Chime", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng lách cách cơ khí chốt khóa nặng mở ra (Mechanical Heavy Metal Latch Click)
        /// </summary>
        public static AudioClip GetSafeUnlockClick(AudioClip existing = null)
        {
            if (existing != null) return existing;

            float duration = 0.5f;
            int totalSamples = (int)(SAMPLE_RATE * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float timeSec = (float)i / SAMPLE_RATE;
                float progress = timeSec / duration;

                // 2 tiếng cạch kim loại: 1 cái nhỏ lúc t=0.02, 1 cái nặng lúc t=0.18
                float click1 = 0f;
                if (timeSec >= 0.02f && timeSec < 0.07f)
                {
                    float tLocal = (timeSec - 0.02f) / 0.05f;
                    click1 = (Mathf.Sin(2f * Mathf.PI * 400f * timeSec) + (Random.value * 0.5f - 0.25f)) * (1f - tLocal);
                }

                float click2 = 0f;
                if (timeSec >= 0.15f && timeSec < 0.45f)
                {
                    float tLocal = (timeSec - 0.15f) / 0.3f;
                    float freq = Mathf.Lerp(160f, 60f, tLocal);
                    click2 = (Mathf.Sin(2f * Mathf.PI * freq * timeSec) * 0.7f + (Random.value * 0.4f - 0.2f)) * Mathf.Pow(1f - tLocal, 2f);
                }

                samples[i] = Mathf.Clamp((click1 * 0.5f + click2 * 0.8f), -1f, 1f) * 0.5f;
            }

            AudioClip clip = AudioClip.Create("Safe_Mechanical_Latch", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}

