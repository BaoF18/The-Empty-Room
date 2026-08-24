using UnityEngine;
using TER.Player.Data;
using TER.Player.Core;

namespace TER.Player.Audio
{
    public class PlayerAudioController : MonoBehaviour
    {
        [SerializeField] private PlayerMovementData data;
        [SerializeField] private AudioSource footstepAudioSource;

        private PlayerMovementController movementController;

        private void Awake()
        {
            movementController = GetComponent<PlayerMovementController>();
        }

        // HÀM 1: Dành cho Đi bộ, Chạy và Đi khom
        public void PlayFootstep()
        {
            if (data == null || footstepAudioSource == null || movementController == null) return;

            // Đang lơ lửng trên không thì không phát ra tiếng bước chân
            if (!movementController.IsGrounded) return;

            // MẶC ĐỊNH: Dùng file âm thanh 2 cho cả Đi Bộ và Chạy
            AudioClip clipToPlay = data.WalkStepSound;

            // Kiểm tra: Nếu đang ngồi khom thì đổi sang file âm thanh 1
            if (movementController.IsCrouching)
            {
                clipToPlay = data.CrouchStepSound;
            }

            if (clipToPlay != null)
            {
                footstepAudioSource.pitch = Random.Range(0.9f, 1.1f);
                footstepAudioSource.PlayOneShot(clipToPlay);
            }
        }

        // HÀM 2: Dành riêng cho lúc Nhảy tại chỗ
        public void PlayJumpSound()
        {
            if (data == null || footstepAudioSource == null) return;

            // Dùng luôn file âm thanh 2 cho thao tác nhảy
            if (data.WalkStepSound != null)
            {
                // Cho Pitch trầm xuống một chút để tiếng dậm nhảy nghe có lực hơn
                footstepAudioSource.pitch = Random.Range(0.8f, 0.95f);
                footstepAudioSource.PlayOneShot(data.WalkStepSound);
            }
        }
    }
}