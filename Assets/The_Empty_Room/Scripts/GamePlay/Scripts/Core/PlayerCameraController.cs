using Photon.Pun;
using TER.Player.Data;
using TER.Player.Input;
using UnityEngine;

namespace TER.Player.Core
{
    [RequireComponent(typeof(PlayerInputReader))]
    public class PlayerCameraController : MonoBehaviourPun
    {
        [SerializeField] private PlayerMovementData data;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform motionPivot;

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

        private PlayerInputReader inputReader;
        private PlayerMovementController movement;
        private Vector3 baseLocalPosition;
        private float xRotation;
        private float bobCycle;
        private float bobWeight;
        private float bobScale = 1f;
        private float roll;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            movement = GetComponent<PlayerMovementController>();

            if (photonView != null && !photonView.IsMine)
            {
                if (cameraTransform != null)
                    cameraTransform.gameObject.SetActive(false);
                return;
            }

            if (motionPivot == null)
            {
                Debug.LogError("PlayerCameraController is missing Motion Pivot.", this);
                return;
            }

            baseLocalPosition = motionPivot.localPosition;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void LateUpdate()
        {
            if (photonView != null && !photonView.IsMine) return;
            if (data == null || motionPivot == null) return;

            float mouseX = 0f;
            if (!PlayerInteractionLock.IsBusy)
            {
                mouseX = inputReader.MouseX * data.MouseSensitivity * Time.deltaTime;
                transform.Rotate(Vector3.up * mouseX);

                float mouseY = inputReader.MouseY * data.MouseSensitivity * Time.deltaTime;
                xRotation -= mouseY;
                xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, data.UpDownLookLimit);
            }

            ApplyHeadMotion(mouseX);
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

            motionPivot.localPosition = baseLocalPosition + bob;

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
    }
}
