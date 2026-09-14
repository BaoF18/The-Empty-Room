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

        private PlayerInputReader inputReader;
        private float xRotation = 0f;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();

            if (photonView != null && !photonView.IsMine)
            {
                if (cameraTransform != null)
                {
                    cameraTransform.gameObject.SetActive(false);
                }
                return;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void LateUpdate()
        {
            if (photonView != null && !photonView.IsMine) return;

            if (data == null || cameraTransform == null) return;
            if (PlayerInteractionLock.IsBusy) return;

            float mouseX = inputReader.MouseX * data.MouseSensitivity * Time.deltaTime;
            transform.Rotate(Vector3.up * mouseX);

            float mouseY = inputReader.MouseY * data.MouseSensitivity * Time.deltaTime;
            xRotation -= mouseY;

            xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, data.UpDownLookLimit);
            cameraTransform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        }
    }
}