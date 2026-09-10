using Photon.Pun;
using TER.Player.Core;
using TER.TDKHOA.Input;
using UnityEngine;

namespace TER.TDKHOA.Gameplay
{
    [RequireComponent(typeof(Animator))]
    [RequireComponent(typeof(Modified_PlayerMovementController))]
    public class Modified_PlayerAnimationController : MonoBehaviourPun
    {
        private Animator animator;
        private Modified_PlayerMovementController movementController;
        private Modified_PlayerInputReader inputReader;

        private readonly int speedHash = Animator.StringToHash("Speed");
        private readonly int groundedHash = Animator.StringToHash("IsGrounded");
        private readonly int crouchHash = Animator.StringToHash("IsCrouching");
        private readonly int backwardHash = Animator.StringToHash("IsMovingBackward");
        private readonly int jumpHash = Animator.StringToHash("Jump");

        private void Awake()
        {
            animator = GetComponent<Animator>();
            movementController = GetComponent<Modified_PlayerMovementController>();
            inputReader = GetComponent<Modified_PlayerInputReader>();

            inputReader.OnJumpPressed += TriggerJump;
        }

        private void OnDestroy()
        {
            inputReader.OnJumpPressed -= TriggerJump;
        }

        private void Update()
        {
            if ((photonView != null && !photonView.IsMine)) return;

            float currentAnimSpeed = animator.GetFloat(speedHash);
            animator.SetFloat(speedHash, Mathf.Lerp(currentAnimSpeed, movementController.CurrentAnimatorSpeed, Time.deltaTime * 10f));

            animator.SetBool(groundedHash, movementController.IsGrounded);
            animator.SetBool(crouchHash, movementController.IsCrouching);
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
