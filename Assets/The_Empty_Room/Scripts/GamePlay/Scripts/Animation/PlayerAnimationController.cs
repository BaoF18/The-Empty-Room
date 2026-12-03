
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Animation
{
    [RequireComponent(typeof(Animator))]
    [RequireComponent(typeof(PlayerMovementController))]
    public class PlayerAnimationController : MonoBehaviour
    {
        private Animator animator;
        private PlayerMovementController movementController;
        private PlayerInputReader inputReader;

        private readonly int speedHash = Animator.StringToHash("Speed");
        private readonly int groundedHash = Animator.StringToHash("IsGrounded");
        private readonly int crouchHash = Animator.StringToHash("IsCrouching");
        private readonly int jumpHash = Animator.StringToHash("Jump");
        private readonly int backwardHash = Animator.StringToHash("IsMovingBackward");
        private readonly int downedHash = Animator.StringToHash("IsDowned");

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

            float currentAnimSpeed = animator.GetFloat(speedHash);
            animator.SetFloat(speedHash, Mathf.Lerp(currentAnimSpeed, movementController.CurrentAnimatorSpeed, Time.deltaTime * 10f));

            animator.SetBool(groundedHash, movementController.IsGrounded);
            animator.SetBool(crouchHash, movementController.IsCrouching);
            animator.SetBool(backwardHash, inputReader.MoveForward < -0.1f);
            animator.SetBool(downedHash, movementController.IsDowned);
        }

        private void TriggerJump()
        {
            if (movementController.IsGrounded && !movementController.IsCrouching && !movementController.IsDowned)
            {
                animator.SetTrigger(jumpHash);
            }
        }
    }
}