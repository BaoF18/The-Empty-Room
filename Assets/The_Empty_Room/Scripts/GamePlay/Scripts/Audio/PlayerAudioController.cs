using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Audio
{
    public class PlayerAudioController : MonoBehaviour
    {
        [SerializeField] private PlayerMovementData data;

        [Header("Ground Check")]
        [Tooltip("Chọn layer của mặt đất để tia Raycast không bắn nhầm vào chính nhân vật")]
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float rayDistance = 0.5f;

        [Header("Âm thanh Đi bộ / Chạy (Walk/Run)")]
        [SerializeField] private AudioClip walkWood;
        [SerializeField] private AudioClip walkConcrete;
        [SerializeField] private AudioClip walkMetal;
        [SerializeField] private AudioClip walkCarpet;
        [SerializeField] private AudioClip walkDefault;

        [Header("Âm thanh Đi khom (Crouch)")]
        [SerializeField] private AudioClip crouchWood;
        [SerializeField] private AudioClip crouchConcrete;
        [SerializeField] private AudioClip crouchMetal;
        [SerializeField] private AudioClip crouchCarpet;
        [SerializeField] private AudioClip crouchDefault;

        [Header("Âm thanh Nhảy (Jump)")]
        [SerializeField] private AudioClip jumpWood;
        [SerializeField] private AudioClip jumpConcrete;
        [SerializeField] private AudioClip jumpMetal;
        [SerializeField] private AudioClip jumpCarpet;
        [SerializeField] private AudioClip jumpDefault;

        private Animator animator;
        private PlayerInputReader inputReader;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            inputReader = GetComponent<PlayerInputReader>();
            if (inputReader == null) inputReader = GetComponentInParent<PlayerInputReader>();
        }

        // ========================================================
        // HÀM 1: BẮN TIA KIỂM TRA CHẤT LIỆU SÀN DƯỚI CHÂN
        // ========================================================
        private string GetCurrentFloorTag()
        {
            Vector3 rayStart = transform.position + Vector3.up * 0.1f;
            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, rayDistance, groundMask))
            {
                return hit.collider.tag;
            }
            return "Untagged"; // Không chạm đất hoặc sàn không có tag
        }

        // ========================================================
        // HÀM 2: GỌI TỪ ANIMATION (ĐI BỘ, CHẠY, ĐI KHOM)
        // ========================================================
        public void PlayFootstep()
        {
            // Kiểm tra có đang cố ý di chuyển không
            bool isIntendingToMove = inputReader != null && (Mathf.Abs(inputReader.MoveForward) > 0.05f || Mathf.Abs(inputReader.MoveRight) > 0.05f);
            if (!isIntendingToMove) return;

            string floorTag = GetCurrentFloorTag();
            bool isCrouching = animator != null && animator.GetBool("IsCrouching");
            AudioClip clipToPlay = null;

            // Phân loại âm thanh dựa trên Tư thế + Chất liệu sàn
            if (isCrouching)
            {
                switch (floorTag)
                {
                    case "Wood": clipToPlay = crouchWood; break;
                    case "Concrete": clipToPlay = crouchConcrete; break;
                    case "Metal": clipToPlay = crouchMetal; break;
                    case "Carpet": clipToPlay = crouchCarpet; break;
                    default: clipToPlay = crouchDefault; break;
                }
            }
            else // Đang đi bộ hoặc chạy
            {
                switch (floorTag)
                {
                    case "Wood": clipToPlay = walkWood; break;
                    case "Concrete": clipToPlay = walkConcrete; break;
                    case "Metal": clipToPlay = walkMetal; break;
                    case "Carpet": clipToPlay = walkCarpet; break;
                    default: clipToPlay = walkDefault; break;
                }
            }

            // Gọi AudioManager phát tiếng (Với Random Pitch nhẹ để nghe không bị nhàm chán)
            if (clipToPlay != null && AudioManager.Instance != null)
            {
                float randomPitch = Random.Range(0.92f, 1.08f);
                AudioManager.Instance.PlaySFX_3D(clipToPlay, transform.position, randomPitch, AudioType.SFX);
            }
        }

        // ========================================================
        // HÀM 3: DÀNH RIÊNG CHO LÚC NHẢY (GỌI TỪ CODE NHẢY CỦA PLAYER)
        // ========================================================
        public void PlayJumpSound()
        {
            string floorTag = GetCurrentFloorTag();
            AudioClip clipToPlay = null;

            // Phân loại tiếng nhảy dựa trên Chất liệu sàn
            switch (floorTag)
            {
                case "Wood": clipToPlay = jumpWood; break;
                case "Concrete": clipToPlay = jumpConcrete; break;
                case "Metal": clipToPlay = jumpMetal; break;
                case "Carpet": clipToPlay = jumpCarpet; break;
                default: clipToPlay = jumpDefault; break;
            }

            if (clipToPlay != null && AudioManager.Instance != null)
            {
                float randomPitch = Random.Range(0.85f, 0.95f); // Tiếng nhảy thường trầm hơn một chút
                AudioManager.Instance.PlaySFX_3D(clipToPlay, transform.position, randomPitch, AudioType.SFX);
            }
        }
    }
}