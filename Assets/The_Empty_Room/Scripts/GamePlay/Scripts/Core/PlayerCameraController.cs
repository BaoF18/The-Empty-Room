using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Core
{
    [RequireComponent(typeof(PlayerInputReader))]
    public class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] private PlayerMovementData data;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform motionPivot;

        [Header("Mouse Look")]
        [SerializeField, Range(MouseSensitivitySettings.Min, MouseSensitivitySettings.Max)]
        private float mouseSensitivity = MouseSensitivitySettings.DefaultValue;

        [Header("Head Bob")]
        [SerializeField] private float bobAmountY = 0.035f;
        [SerializeField] private float bobAmountX = 0.02f;
        [SerializeField] private float walkBobFrequency = 9f;
        [SerializeField] private float runBobFrequency = 13f;
        [SerializeField] private float crouchBobScale = 0.45f;
        [SerializeField] private float bobBlendSpeed = 8f;

        [Header("Camera Tilt")]
        [SerializeField] private float maxStrafeTilt = 2.5f;
        [SerializeField] private float turnTilt = 0.25f;
        [SerializeField] private float maxRoll = 4f;
        [SerializeField] private float tiltSmooth = 8f;

        [Header("Focus Look")]
        [SerializeField] private float focusTurnSpeed = 220f;

        [Header("Head Drop Clamp")]
        [Tooltip("Minimum local Y of MotionPivot relative to Player so crawling never clips through the floor.")]
        [SerializeField] private float minPivotLocalY = 0.5f;

        private PlayerInputReader inputReader;
        private PlayerMovementController movement;
        private LookFocusController focus;
        private Vector3 baseLocalPosition;
        private float xRotation;
        private float bobCycle;
        private float bobWeight;
        private float bobScale = 1f;
        private float roll;
        private float appliedSensitivity;
        private Transform headBone;
        private float standingHeadHeight;
        private bool hasStandingHeadHeight;
        private Transform forcedLookTarget;
        private Vector3 forcedLookOffset = new Vector3(0f, 1.55f, 0f);
        private float forcedLookSpeed = 540f;

        public static bool LookLocked { get; set; }

        /// <summary>
        /// True while the camera is forced to track a target (e.g., during a ShadowDiver Jumpscare).
        /// Tracked separately from static LookLocked so UI menus never snapshot a transient jumpscare lock.
        /// </summary>
        public bool IsForcedLooking => forcedLookTarget != null;

        /// <summary>
        /// Locks mouse rotation and smoothly forces the camera to stare at the target transform (e.g., during Jumpscare).
        /// Does not mutate static LookLocked so pause/journal menus cannot accidentally persist a stale lock.
        /// </summary>
        public void StartForcedLookAt(Transform target, Vector3 worldOffset, float turnSpeed = 540f)
        {
            forcedLookTarget = target;
            forcedLookOffset = worldOffset;
            forcedLookSpeed = Mathf.Max(60f, turnSpeed);
        }

        /// <summary>
        /// Releases forced camera look-at and restores normal mouse look control.
        /// </summary>
        public void StopForcedLookAt()
        {
            forcedLookTarget = null;
        }

        private void OnDisable()
        {
            if (forcedLookTarget != null)
            {
                StopForcedLookAt();
            }
        }

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            movement = GetComponent<PlayerMovementController>();

            if (motionPivot == null)
            {
                Debug.LogError("PlayerCameraController is missing Motion Pivot.", this);
                return;
            }

            baseLocalPosition = motionPivot.localPosition;
            CacheHeadBone();
            mouseSensitivity = MouseSensitivitySettings.Current;
            appliedSensitivity = mouseSensitivity;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void LateUpdate()
        {
            if (data == null || motionPivot == null) return;

            SyncMouseSensitivity();

            if (forcedLookTarget != null)
            {
                if (!forcedLookTarget.gameObject.activeInHierarchy)
                {
                    StopForcedLookAt();
                }
                else
                {
                    StepToward(forcedLookTarget.position + forcedLookOffset, forcedLookSpeed);
                    ApplyHeadMotion(0f);
                    return;
                }
            }

            float mouseX = 0f;
            if (!TryApplyFocus() && !PlayerInteractionLock.IsBusy && !LookLocked)
            {
                mouseX = inputReader.MouseX * appliedSensitivity * Time.deltaTime;
                transform.Rotate(Vector3.up * mouseX);

                float mouseY = inputReader.MouseY * appliedSensitivity * Time.deltaTime;
                xRotation -= mouseY;
                //xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, data.UpDownLookLimit);
                xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, 50f);
            }

            ApplyHeadMotion(mouseX);
        }

        private bool TryApplyFocus()
        {
            if (PlayerInteractionLock.IsBusy || LookLocked)
                return false;
            if (inputReader == null || !inputReader.IsLookFocusHolding || inputReader.IsSensoryHolding)
                return false;

            if (focus == null)
                focus = GetComponent<LookFocusController>();
            if (focus == null || !focus.TryGetHoldTarget(out Vector3 point))
                return false;

            StepToward(point);
            return true;
        }

        private void StepToward(Vector3 worldPoint, float customTurnSpeed = -1f)
        {
            float turnRate = customTurnSpeed > 0f ? customTurnSpeed : focusTurnSpeed;
            float step = Mathf.Max(1f, turnRate) * Time.deltaTime;
            Vector3 direction = worldPoint - motionPivot.position;
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);

            if (flat.sqrMagnitude > 0.0001f)
            {
                float targetYaw = Quaternion.LookRotation(flat, Vector3.up).eulerAngles.y;
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, targetYaw, step);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            float minPitch = -data.UpDownLookLimit;
            const float maxPitch = 50f;
            float targetPitch = -Mathf.Atan2(direction.y, flat.magnitude) * Mathf.Rad2Deg;
            targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
            xRotation = Mathf.MoveTowards(xRotation, targetPitch, step);
            xRotation = Mathf.Clamp(xRotation, minPitch, maxPitch);
        }

        private void SyncMouseSensitivity()
        {
            mouseSensitivity = Mathf.Clamp(mouseSensitivity, MouseSensitivitySettings.Min, MouseSensitivitySettings.Max);

            if (!Mathf.Approximately(mouseSensitivity, appliedSensitivity))
            {
                MouseSensitivitySettings.Set(mouseSensitivity);
                appliedSensitivity = mouseSensitivity;
                return;
            }

            if (!Mathf.Approximately(MouseSensitivitySettings.Current, appliedSensitivity))
            {
                mouseSensitivity = MouseSensitivitySettings.Current;
                appliedSensitivity = mouseSensitivity;
            }
        }

        private void ApplyHeadMotion(float mouseX)
        {
            float moveX = inputReader.MoveRight;
            float moveZ = inputReader.MoveForward;
            float inputMagnitude = new Vector2(moveX, moveZ).magnitude;
            if (inputMagnitude > 1f) inputMagnitude = 1f;

            float targetSpeed = 0f;
            if (inputMagnitude > 0.05f && movement != null)
            {
                if (movement.IsCrouching) targetSpeed = data.CrouchSpeed;
                else if (inputReader.IsRunning && moveZ > 0f) targetSpeed = data.RunSpeed;
                else targetSpeed = data.WalkSpeed;
            }

            float speed = inputMagnitude * targetSpeed;

            bool stepping = !PlayerInteractionLock.IsBusy
                && movement != null
                && movement.IsGrounded
                && speed > 0.1f;

            float targetWeight = stepping ? 1f : 0f;
            bobWeight = Mathf.Lerp(bobWeight, targetWeight, bobBlendSpeed * Time.deltaTime);

            if (stepping)
            {
                float speedBlend = Mathf.Clamp01(speed / Mathf.Max(0.01f, data.RunSpeed));
                float frequency = Mathf.Lerp(walkBobFrequency, runBobFrequency, speedBlend);
                bobCycle += frequency * Time.deltaTime;
            }
            else if (bobWeight < 0.01f)
            {
                bobCycle = 0f;
            }

            float targetScale = movement != null && movement.IsCrouching ? crouchBobScale : 1f;
            bobScale = Mathf.Lerp(bobScale, targetScale, bobBlendSpeed * Time.deltaTime);

            Vector3 bob = new Vector3(
                Mathf.Cos(bobCycle * 0.5f) * bobAmountX,
                Mathf.Sin(bobCycle) * bobAmountY,
                0f) * bobWeight * bobScale;

            Vector3 nextPivotPos = baseLocalPosition + bob + new Vector3(0f, HeadDrop(), 0f);
            nextPivotPos.y = Mathf.Max(minPivotLocalY, nextPivotPos.y);
            motionPivot.localPosition = nextPivotPos;

            float targetRoll = 0f;
            if (!PlayerInteractionLock.IsBusy)
            {
                float strafe = moveX * targetSpeed;
                targetRoll = Mathf.Clamp(-strafe / Mathf.Max(0.01f, data.RunSpeed), -1f, 1f) * maxStrafeTilt;
                targetRoll += -mouseX * turnTilt;
                targetRoll = Mathf.Clamp(targetRoll, -maxRoll, maxRoll);
            }

            float tiltT = 1f - Mathf.Exp(-tiltSmooth * Time.deltaTime);
            roll = Mathf.Lerp(roll, targetRoll, tiltT);
            motionPivot.localRotation = Quaternion.Euler(xRotation, 0f, roll);
        }

        /// <summary>
        /// Stores the pivot position again after it is moved out of the character mesh.
        /// </summary>
        public void RecacheMotionPivot()
        {
            if (motionPivot != null)
                baseLocalPosition = motionPivot.localPosition;
        }

        /// <summary>
        /// Forgets the cached head height so the next frame measures the new skeleton.
        /// </summary>
        public void InvalidateHeadCache()
        {
            headBone = null;
            hasStandingHeadHeight = false;
        }

        private void CacheHeadBone()
        {
            if (headBone != null) return;

            Animator animator = GetComponentInChildren<Animator>();
            if (animator == null) return;

            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        }

        private float HeadDrop()
        {
            CacheHeadBone();
            if (headBone == null || motionPivot.parent == null) return 0f;

            float headHeight = motionPivot.parent.InverseTransformPoint(headBone.position).y;
            bool crouched = movement != null && movement.IsCrouching;
            if (!hasStandingHeadHeight && !crouched)
            {
                standingHeadHeight = headHeight;
                hasStandingHeadHeight = true;
            }

            if (!hasStandingHeadHeight) return 0f;
            return headHeight - standingHeadHeight;
        }
    }
}
