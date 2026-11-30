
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

        [Header("Crouch Collider Settings")]
        [Tooltip("Tỷ lệ chiều cao collider khi cúi (0.5 = giảm còn 1 nửa chiều cao)")]
        [Range(0.3f, 0.9f)]
        [SerializeField] private float crouchHeightRatio = 0.5f;

        [Tooltip("Tốc độ chuyển đổi co giãn collider mượt mà")]
        [SerializeField] private float crouchTransitionSpeed = 12f;

        [Tooltip("Layer kiểm tra vật cản trên đầu (gầm bàn, trần thấp) khi đứng dậy")]
        [SerializeField] private LayerMask headObstacleMask = ~0;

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

        // Quản lý Collider khi cúi
        private float standingHeight;
        private Vector3 standingCenter;
        private float footBottomY;
        private bool isUnderObstacle;

        public float CurrentAnimatorSpeed { get; private set; }
        public bool IsGrounded => isGrounded;
        public bool HasLastSafePosition => hasLastSafePosition;
        public Vector3 LastSafePosition => lastSafePosition;
        public bool IsCrouching => isDowned || inputReader.IsCrouching || isUnderObstacle;
        public bool IsDowned => isDowned;
        public bool IsStunned => stunTimer > 0f;
        public float SpeedMultiplier => speedMultiplier;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            inputReader = GetComponent<PlayerInputReader>();

            InitializeCrouchCollider();
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnJumpPressed -= HandleJump;
                inputReader.OnJumpPressed += HandleJump;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnJumpPressed -= HandleJump;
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
            if (stunTimer > 0f)
                stunTimer = Mathf.Max(0f, stunTimer - Time.deltaTime);

            if (data == null || controller == null || !controller.enabled)
                return;

            CheckGrounded();
            UpdateCrouchCollider();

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
                else if (IsCrouching)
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
            if (!isActiveAndEnabled || PlayerInteractionLock.IsBusy || isDowned || stunTimer > 0f)
                return;

            if (data != null && isGrounded && !IsCrouching)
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

        #region Crouch Collider Handling
        /// <summary>
        /// Khởi tạo các thông số gốc của CharacterController để tính toán co giãn collider
        /// </summary>
        private void InitializeCrouchCollider()
        {
            if (controller == null) return;

            standingHeight = controller.height;
            standingCenter = controller.center;
            // Tính toán toạ độ Y của đáy bàn chân (giữ cố định không bị lún hay trôi khi cúi)
            footBottomY = standingCenter.y - (standingHeight * 0.5f);

            // Bỏ qua chính layer của Player để tránh raycast tự va chạm với bản thân
            if (headObstacleMask == ~0)
            {
                headObstacleMask &= ~(1 << gameObject.layer);
            }
        }

        /// <summary>
        /// Cập nhật co giãn mượt mà collider của CharacterController khi cúi / đứng
        /// </summary>
        private void UpdateCrouchCollider()
        {
            if (controller == null) return;

            // Kiểm tra xem phía trên đầu có bị vướng vật cản không (gầm bàn, trần nhà)
            CheckHeadObstacle();

            float targetHeight = IsCrouching ? (standingHeight * crouchHeightRatio) : standingHeight;
            float targetCenterY = footBottomY + (targetHeight * 0.5f);

            // Co giãn chiều cao CharacterController mượt mà
            controller.height = Mathf.Lerp(controller.height, targetHeight, Time.deltaTime * crouchTransitionSpeed);

            // Di chuyển tâm Center.Y xuống để giữ đáy bàn chân luôn cố định tiếp đất
            Vector3 center = controller.center;
            center.y = Mathf.Lerp(center.y, targetCenterY, Time.deltaTime * crouchTransitionSpeed);
            controller.center = center;
        }

        /// <summary>
        /// Kiểm tra không gian trên đỉnh đầu: Nếu người chơi đang ở dưới gầm bàn / trần thấp mà nhả nút cúi,
        /// hệ thống vẫn giữ trạng thái cúi để tránh đầu xuyên qua bàn hay bị kẹt collider.
        /// </summary>
        private void CheckHeadObstacle()
        {
            // Nếu người chơi vẫn đang chủ động nhấn nút cúi hoặc đang bị downed thì không cần ép đứng
            if (isDowned || inputReader.IsCrouching)
            {
                isUnderObstacle = false;
                return;
            }

            // Tính vị trí đỉnh đầu theo toạ độ World Space (dùng transform.TransformPoint để tự động tính đúng theo Scale của Player)
            Vector3 currentLocalTop = controller.center + Vector3.up * (controller.height * 0.5f);
            Vector3 standingLocalTop = standingCenter + Vector3.up * (standingHeight * 0.5f);

            Vector3 currentWorldTop = transform.TransformPoint(currentLocalTop);
            Vector3 standingWorldTop = transform.TransformPoint(standingLocalTop);

            float clearanceNeeded = standingWorldTop.y - currentWorldTop.y;

            if (clearanceNeeded > 0.05f)
            {
                float worldRadius = controller.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) * 0.85f;
                Vector3 origin = currentWorldTop - Vector3.up * worldRadius;
                float castDistance = clearanceNeeded + (worldRadius * 0.5f);

                int mask = headObstacleMask & ~(1 << gameObject.layer);

                isUnderObstacle = Physics.SphereCast(
                    origin,
                    worldRadius,
                    Vector3.up,
                    out _,
                    castDistance,
                    mask,
                    QueryTriggerInteraction.Ignore
                );
            }
            else
            {
                isUnderObstacle = false;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
                if (controller == null) return;
            }

            float currentStandingHeight = standingHeight > 0f ? standingHeight : controller.height;
            Vector3 currentStandingCenter = standingCenter != Vector3.zero ? standingCenter : controller.center;

            Vector3 standingWorldTop = transform.TransformPoint(currentStandingCenter + Vector3.up * (currentStandingHeight * 0.5f));
            float worldRadius = controller.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) * 0.85f;

            Gizmos.color = isUnderObstacle ? Color.red : Color.cyan;
            Gizmos.DrawWireSphere(standingWorldTop - Vector3.up * worldRadius, worldRadius);
        }
#endif
        #endregion
    }
}