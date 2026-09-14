using Photon.Pun;
using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Core
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerInputReader))]
    public class PlayerMovementController : MonoBehaviourPun
    {
        [SerializeField] private PlayerMovementData data;

        private CharacterController controller;
        private PlayerInputReader inputReader;
        private Vector3 velocity;
        private bool isGrounded;

        public float CurrentAnimatorSpeed { get; private set; }
        public bool IsGrounded => isGrounded;
        public bool IsCrouching => inputReader.IsCrouching;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            inputReader = GetComponent<PlayerInputReader>();

            if (photonView == null || photonView.IsMine)
            {
                inputReader.OnJumpPressed += HandleJump;
            }
            else
            {
                if (controller != null)
                {
                    controller.enabled = false;
                }
            }
        }

        private void OnDestroy()
        {
            if (inputReader != null)
            {
                inputReader.OnJumpPressed -= HandleJump;
            }
        }

        private void Update()
        {
            if (photonView != null && !photonView.IsMine) return;

            if (data == null) return;

            CheckGrounded();

            if (PlayerInteractionLock.IsBusy)
            {
                ApplyGravity();
                return;
            }

            HandleMovement();
            ApplyGravity();
        }

        private void CheckGrounded()
        {
            isGrounded = controller.isGrounded;
            if (isGrounded && velocity.y < 0)
            {
                velocity.y = -2f;
            }
        }

        /*
        private void HandleMovement()
        {
            float moveZ = inputReader.MoveForward;
            float moveX = inputReader.MoveRight;

            Vector3 move = transform.right * moveX + transform.forward * moveZ;

            if (move.magnitude > 1f) move.Normalize();

            float targetSpeed = 0f;
            CurrentAnimatorSpeed = 0f;

            if (move.magnitude > 0.05f)
            {
                if (inputReader.IsCrouching)
                {
                    targetSpeed = data.CrouchSpeed;
                    CurrentAnimatorSpeed = 1f;
                }
                else if (inputReader.IsRunning && moveZ > 0)
                {
                    targetSpeed = data.RunSpeed;
                    CurrentAnimatorSpeed = 2f;
                }
                else
                {
                    targetSpeed = data.WalkSpeed;
                    CurrentAnimatorSpeed = 1f;
                }
            }

            controller.Move(move * targetSpeed * Time.deltaTime);
        }*/

        private void HandleMovement()
        {
            // THAY ĐỔI: Dùng Vector2 MoveInput
            float moveZ = inputReader.MoveInput.y; // W, S
            float moveX = inputReader.MoveInput.x; // A, D

            Vector3 move = transform.right * moveX + transform.forward * moveZ;
            if (move.magnitude > 1f) move.Normalize();

            float targetSpeed = 0f;
            CurrentAnimatorSpeed = 0f;

            if (move.magnitude > 0.05f)
            {
                if (inputReader.IsCrouching)
                {
                    targetSpeed = data.CrouchSpeed;
                    CurrentAnimatorSpeed = 1f;
                }
                else if (inputReader.IsSprinting && moveZ > 0) // THAY ĐỔI: Đổi IsRunning thành IsSprinting
                {
                    targetSpeed = data.RunSpeed;
                    CurrentAnimatorSpeed = 2f;
                }
                else
                {
                    targetSpeed = data.WalkSpeed;
                    CurrentAnimatorSpeed = 1f;
                }
            }

            controller.Move(move * targetSpeed * Time.deltaTime);
        }

        private void HandleJump()
        {
            if (photonView != null && !photonView.IsMine) return;

            if (PlayerInteractionLock.IsBusy)
                return;

            if (data != null && isGrounded && !inputReader.IsCrouching)
            {
                velocity.y = Mathf.Sqrt(data.JumpForce * -2f * (data.Gravity * data.GravityMultiplier));
            }
        }

        private void ApplyGravity()
        {
            velocity.y += (data.Gravity * data.GravityMultiplier) * Time.deltaTime;
            controller.Move(velocity * Time.deltaTime);
        }
    }
}