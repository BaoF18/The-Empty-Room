
using System.Collections;
using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Core
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerInputReader))]
    public class PlayerMovementController : MonoBehaviour
    {
        [SerializeField] private PlayerMovementData data;

        private CharacterController controller;
        private PlayerInputReader inputReader;
        private Vector3 velocity;
        private bool isGrounded;

        private float speedMultiplier = 1f;
        private Coroutine speedBoostRoutine;
        private bool isDowned;
        private float stunTimer;
        private Vector3 lastSafePosition;
        private bool hasLastSafePosition;

        public float CurrentAnimatorSpeed { get; private set; }
        public bool IsGrounded => isGrounded;
        public bool HasLastSafePosition => hasLastSafePosition;
        public Vector3 LastSafePosition => lastSafePosition;
        public bool IsCrouching => isDowned || inputReader.IsCrouching;
        public bool IsDowned => isDowned;
        public bool IsStunned => stunTimer > 0f;
        public float SpeedMultiplier => speedMultiplier;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            inputReader = GetComponent<PlayerInputReader>();
            inputReader.OnJumpPressed += HandleJump;
            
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
            if (stunTimer > 0f)
                stunTimer = Mathf.Max(0f, stunTimer - Time.deltaTime);

            if (data == null || controller == null || !controller.enabled)
                return;

            CheckGrounded();

            if (PlayerInteractionLock.IsBusy || stunTimer > 0f)
            {
                CurrentAnimatorSpeed = 0f;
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

            if (isGrounded)
                RememberSafePosition(transform.position);
        }

        public void RememberSafePosition(Vector3 worldPosition)
        {
            lastSafePosition = worldPosition;
            hasLastSafePosition = true;
        }

        public void ClearFallVelocity()
        {
            velocity.y = 0f;
        }

  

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
                if (isDowned)
                {
                    targetSpeed = Mathf.Min(data.CrouchSpeed, 2.0f);
                    CurrentAnimatorSpeed = 1f;
                }
                else if (inputReader.IsCrouching)
                {
                    targetSpeed = data.CrouchSpeed * speedMultiplier;
                    CurrentAnimatorSpeed = 1f;
                }
                else if (inputReader.IsRunning && moveZ > 0)
                {
                    targetSpeed = data.RunSpeed * speedMultiplier;
                    CurrentAnimatorSpeed = 2f;
                }
                else
                {
                    targetSpeed = data.WalkSpeed * speedMultiplier;
                    CurrentAnimatorSpeed = 1f;
                }
            }

            controller.Move(move * targetSpeed * Time.deltaTime);
        }

        private void HandleJump()
        {
            if (PlayerInteractionLock.IsBusy || isDowned || stunTimer > 0f)
                return;

            if (data != null && isGrounded && !inputReader.IsCrouching)
            {
                velocity.y = Mathf.Sqrt(data.JumpForce * -2f * (data.Gravity * data.GravityMultiplier));
            }
        }

        public void SetDowned(bool downed)
        {
            isDowned = downed;
        }

        public void ApplyStun(float duration)
        {
            if (duration > stunTimer)
                stunTimer = duration;
        }

        public void ApplySpeedBoost(float multiplier, float duration)
        {
            if (speedBoostRoutine != null)
                StopCoroutine(speedBoostRoutine);

            speedBoostRoutine = StartCoroutine(SpeedBoostRoutine(Mathf.Max(1f, multiplier), Mathf.Max(0.1f, duration)));
        }

        private IEnumerator SpeedBoostRoutine(float multiplier, float duration)
        {
            speedMultiplier = multiplier;
            yield return new WaitForSeconds(duration);
            speedMultiplier = 1f;
            speedBoostRoutine = null;
        }

        private void ApplyGravity()
        {
            velocity.y += (data.Gravity * data.GravityMultiplier) * Time.deltaTime;
            controller.Move(velocity * Time.deltaTime);
        }
    }
}