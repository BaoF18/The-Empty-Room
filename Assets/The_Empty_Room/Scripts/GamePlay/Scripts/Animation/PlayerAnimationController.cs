using Photon.Pun;
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Animation
{
    [RequireComponent(typeof(Animator))]
    [RequireComponent(typeof(PlayerMovementController))]
    public class PlayerAnimationController : MonoBehaviourPun
    {
        private Animator animator;
        private PlayerMovementController movementController;
        private PlayerInputReader inputReader;

        private readonly int speedHash = Animator.StringToHash("Speed");
        private readonly int groundedHash = Animator.StringToHash("IsGrounded");
        private readonly int crouchHash = Animator.StringToHash("IsCrouching");
        private readonly int jumpHash = Animator.StringToHash("Jump");

        // Thêm biến kích hoạt animation đi lùi từ bạn của ông
        private readonly int backwardHash = Animator.StringToHash("IsMovingBackward");

        private void Awake()
        {
            animator = GetComponent<Animator>();
            movementController = GetComponent<PlayerMovementController>();
            inputReader = GetComponent<PlayerInputReader>();

            inputReader.OnJumpPressed += TriggerJump;
        }

        private void OnDestroy()
        {
            inputReader.OnJumpPressed -= TriggerJump;
        }

        private void Update()
        {
            if (photonView != null && !photonView.IsMine) return;

            float currentAnimSpeed = animator.GetFloat(speedHash);
            animator.SetFloat(speedHash, Mathf.Lerp(currentAnimSpeed, movementController.CurrentAnimatorSpeed, Time.deltaTime * 10f));

            animator.SetBool(groundedHash, movementController.IsGrounded);
            animator.SetBool(crouchHash, movementController.IsCrouching);

            // Xử lý hoạt ảnh đi lùi
            animator.SetBool(backwardHash, inputReader.MoveForward < -0.1f);
        }

        private void TriggerJump()
        {
            if (movementController.IsGrounded && !movementController.IsCrouching)
            {
                animator.SetTrigger(jumpHash);
            }
        }
    }
}