using UnityEngine;

namespace TER.Puzzles.Go
{
    public class GoBoardAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip placeClip;
        [SerializeField] private AudioClip captureClip;
        [SerializeField] private AudioClip rejectedClip;
        [SerializeField] private AudioClip winClip;
        [SerializeField] private AudioClip loseClip;
        [SerializeField] private bool randomizePitch = true;

        public void PlayPlace(Vector3 position)
        {
            Play3D(placeClip, position);
        }

        public void PlayCapture(Vector3 position)
        {
            Play3D(captureClip, position);
        }

        public void PlayRejected()
        {
            Play2D(rejectedClip, AudioType.UI);
        }

        public void PlayResult(bool playerWon)
        {
            Play2D(playerWon ? winClip : loseClip, AudioType.SFX);
        }

        void Play3D(AudioClip clip, Vector3 position)
        {
            if (clip == null || AudioManager.Instance == null)
                return;

            float pitch = randomizePitch ? Random.Range(0.94f, 1.06f) : 1f;
            AudioManager.Instance.PlaySFX_3D(clip, position, pitch, AudioType.SFX);
        }

        void Play2D(AudioClip clip, AudioType type)
        {
            if (clip == null || AudioManager.Instance == null)
                return;

            AudioManager.Instance.PlaySFX_2D(clip, 1f, type);
        }
    }
}
