using TER.Player.Core;
using Photon.Pun;
using TER.Player.Data;
using TER.TDKHOA.Input;
using UnityEngine;

namespace TER.TDKHOA.Gameplay
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Modified_PlayerInputReader))]
    public class Modified_PlayerMovementController : MonoBehaviourPun
    {
        [SerializeField] private PlayerMovementData data;

        private CharacterController controller;
        private Modified_PlayerInputReader inputReader;
        private Vector3 velocity;
        private bool isGrounded;

        public float CurrentAnimatorSpeed { get; private set; }
        public bool IsGrounded => isGrounded;
        public bool IsCrouching => inputReader.IsCrouching;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            inputReader = GetComponent<Modified_PlayerInputReader>();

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
            if ((photonView != null && !photonView.IsMine)) return;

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

        private void HandleMovement()
        {
            // Lấy cả 2 trục
            float moveZ = inputReader.MoveForward; // W, S
            float moveX = inputReader.MoveRight;   // A, D

            // Tạo vector kết hợp bước tới và bước ngang (Strafe)
            Vector3 move = transform.right * moveX + transform.forward * moveZ;

            // Chống lỗi đi chéo (W+A) nhanh hơn đi thẳng
            if (move.magnitude > 1f) move.Normalize();

            float targetSpeed = 0f;
            CurrentAnimatorSpeed = 0f;

            // Nếu người chơi có đẩy phím
            if (move.magnitude > 0.05f)
            {
                if (inputReader.IsCrouching)
                {
                    targetSpeed = data.CrouchSpeed;
                    CurrentAnimatorSpeed = 1f; // Chạy blend tree ngồi lết
                }
                else if (inputReader.IsRunning && moveZ > 0) // Chỉ cho chạy nhanh khi đang tiến tới (W)
                {
                    targetSpeed = data.RunSpeed;
                    CurrentAnimatorSpeed = 2f; // Chạy clip Fast Run
                }
                else
                {
                    targetSpeed = data.WalkSpeed;
                    CurrentAnimatorSpeed = 1f; // Chạy clip Walking
                }
            }

            controller.Move(move * targetSpeed * Time.deltaTime);
        }

        private void HandleJump()
        {
            if ((photonView != null && !photonView.IsMine)) return;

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