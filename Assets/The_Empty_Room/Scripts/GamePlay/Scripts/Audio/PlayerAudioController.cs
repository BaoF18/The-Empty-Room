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

        [Header("Âm thanh Đáp đất (Landing)")]
        [SerializeField] private AudioClip landWood;
        [SerializeField] private AudioClip landConcrete;
        [SerializeField] private AudioClip landMetal;
        [SerializeField] private AudioClip landCarpet;
        [SerializeField] private AudioClip landDefault;

        private Animator animator;
        private PlayerInputReader inputReader;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            inputReader = GetComponent<PlayerInputReader>();
            if (inputReader == null) inputReader = GetComponentInParent<PlayerInputReader>();
        }

        // ========================================================
        // HÀM 1: GỌI TỪ ANIMATION EVENT CỦA HOẠT ẢNH ĐI BỘ/CHẠY
        // ========================================================
        public void PlayFootstep()
        {
            bool isMovingLocally = inputReader != null && inputReader.enabled && (Mathf.Abs(inputReader.MoveForward) > 0.05f || Mathf.Abs(inputReader.MoveRight) > 0.05f);
            bool isMovingRemotely = animator != null && animator.GetFloat("Speed") > 0.15f;
            if (!isMovingLocally && !isMovingRemotely) return;

            Vector3 rayStart = transform.position + Vector3.up * 0.1f;
            if (!Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, rayDistance, groundMask)) return;

            string floorTag = hit.collider.tag;
            bool isCrouching = animator != null && animator.GetBool("IsCrouching");
            AudioClip clipToPlay = null;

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
            else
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

            if (clipToPlay != null && AudioManager.Instance != null)
            {
                float randomPitch = Random.Range(0.92f, 1.08f);
                AudioManager.Instance.PlaySFX_3D(clipToPlay, transform.position, randomPitch, AudioType.SFX);
            }
        }

        // ========================================================
        // HÀM 2: GỌI TỪ ANIMATION EVENT LÚC DẬM NHẢY (FRAME 0)
        // ========================================================
        public void PlayJumpSound()
        {
            Vector3 rayStart = transform.position + Vector3.up * 0.1f;
            string floorTag = "Untagged"; 

            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 2.0f, groundMask))
            {
                floorTag = hit.collider.tag;
            }

            AudioClip clipToPlay = null;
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
                float randomPitch = Random.Range(0.85f, 0.95f);
                AudioManager.Instance.PlaySFX_3D(clipToPlay, transform.position, randomPitch, AudioType.SFX);
            }
        }

        // ========================================================
        // HÀM 3: GỌI TỪ ANIMATION EVENT LÚC ĐÁP ĐẤT (FRAME CHẠM ĐẤT)
        // ========================================================
        public void PlayLandingSound()
        {
            Vector3 rayStart = transform.position + Vector3.up * 0.1f;
            string floorTag = "Untagged"; 

            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 8.0f, groundMask))
            {
                floorTag = hit.collider.tag;
            }

            AudioClip clipToPlay = null;
            switch (floorTag)
            {
                case "Wood": clipToPlay = landWood; break;
                case "Concrete": clipToPlay = landConcrete; break;
                case "Metal": clipToPlay = landMetal; break;
                case "Carpet": clipToPlay = landCarpet; break;
                default: clipToPlay = landDefault; break;
            }

            if (clipToPlay != null && AudioManager.Instance != null)
            {
                float randomPitch = Random.Range(0.85f, 1.05f);
                AudioManager.Instance.PlaySFX_3D(clipToPlay, transform.position, randomPitch, AudioType.SFX);
            }
        }
    }
}