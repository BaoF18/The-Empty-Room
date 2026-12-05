using UnityEngine;

namespace TER.Puzzles.Pouring
{
    public class PouringPuzzleAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip pumpClip;
        [SerializeField] private AudioClip blockedClip;
        [SerializeField] private AudioClip winClip;
        [SerializeField] private bool randomizePitch = true;

        public void PlayPump(Vector3 position, AudioClip overrideClip = null)
        {
            AudioClip clip = PouringAudioSynthesizer.GetPumpWaterClip(overrideClip != null ? overrideClip : pumpClip);
            Play3D(clip, position, AudioType.SFX);
        }

        public void PlayBlocked(Vector3 position, AudioClip overrideClip = null)
        {
            AudioClip clip = PouringAudioSynthesizer.GetBlockedClip(overrideClip != null ? overrideClip : blockedClip);
            Play3D(clip, position, AudioType.UI);
        }

        public void PlayWin(AudioClip overrideClip = null)
        {
            AudioClip clip = PouringAudioSynthesizer.GetWinClip(overrideClip != null ? overrideClip : winClip);
            Play2D(clip, AudioType.SFX);
        }

        private void Play3D(AudioClip clip, Vector3 position, AudioType type)
        {
            if (clip == null || AudioManager.Instance == null)
                return;

            float pitch = randomizePitch ? Random.Range(0.94f, 1.06f) : 1f;
            AudioManager.Instance.PlaySFX_3D(clip, position, pitch, type);
        }

        private void Play2D(AudioClip clip, AudioType type)
        {
            if (clip == null || AudioManager.Instance == null)
                return;

            AudioManager.Instance.PlaySFX_2D(clip, 1f, type);
        }
    }
}
