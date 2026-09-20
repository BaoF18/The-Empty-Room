using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Audio
{
    public class PlayerAudioController : MonoBehaviour
    {
        [SerializeField] private PlayerMovementData data;
        [SerializeField] private AudioSource footstepAudioSource;

        [Header("Ground Check")]
        [Tooltip("Chọn layer của mặt đất để tia Raycast không bắn nhầm vào chính nhân vật")]
        [SerializeField] private LayerMask groundMask = ~0;

        private Animator animator;
        private PlayerInputReader inputReader;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            inputReader = GetComponent<PlayerInputReader>();
            if (inputReader == null) inputReader = GetComponentInParent<PlayerInputReader>();
        }

        // HÀM 1: Dành cho Đi bộ, Chạy và Đi khom
        public void PlayFootstep()
        {
            if (data == null || footstepAudioSource == null) return;

            bool isIntendingToMove = Mathf.Abs(inputReader.MoveForward) > 0.05f || Mathf.Abs(inputReader.MoveRight) > 0.05f;

            if (!isIntendingToMove) return;

            if (!IsPhysicallyGrounded()) return;

            bool isCrouching = animator != null && animator.GetBool("IsCrouching");

            AudioClip clipToPlay = isCrouching ? data.CrouchStepSound : data.WalkStepSound;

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

            if (data.WalkStepSound != null)
            {
                footstepAudioSource.pitch = Random.Range(0.8f, 0.95f);
                footstepAudioSource.PlayOneShot(data.WalkStepSound);
            }
        }

        // HÀM BỔ TRỢ: Tự động đo khoảng cách từ gót chân xuống sàn
        private bool IsPhysicallyGrounded()
        {
            Vector3 rayStart = transform.position + Vector3.up * 0.1f;
            return Physics.Raycast(rayStart, Vector3.down, 0.3f, groundMask);
        }
    }
}