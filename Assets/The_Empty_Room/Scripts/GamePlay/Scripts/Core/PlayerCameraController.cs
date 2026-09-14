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

        [Header("Cinemachine Setup")]
        [SerializeField] private Transform cameraRoot;
        [SerializeField] private GameObject virtualCamera;

        private PlayerInputReader inputReader;
        private float xRotation = 0f;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();

            // CHỈ BẬT MÁY QUAY NẾU ĐÂY LÀ NHÂN VẬT CỦA MÌNH
            if (!photonView.IsMine)
            {
                if (virtualCamera != null) virtualCamera.SetActive(false);
                return;
            }

            // Bật Máy ảo lên. Đạo diễn (Cinemachine Brain ngoài Scene) sẽ tự động bắt sóng!
            if (virtualCamera != null) virtualCamera.SetActive(true);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void LateUpdate()
        {
            if (!photonView.IsMine) return;
            if (data == null || cameraRoot == null) return;
            // if (PlayerInteractionLock.IsBusy) return; // Mở lại dòng này nếu ông có dùng khóa tương tác

            // 1. Xoay TRÁI/PHẢI (Xoay toàn bộ thân hình)
            float mouseX = inputReader.LookInput.x * data.MouseSensitivity * Time.deltaTime;
            transform.Rotate(Vector3.up * mouseX);

            // 2. Xoay LÊN/XUỐNG (Chỉ vặn cái cổ CameraRoot)
            float mouseY = inputReader.LookInput.y * data.MouseSensitivity * Time.deltaTime;
            xRotation -= mouseY;
            xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, data.UpDownLookLimit);
            cameraRoot.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        }
    }
}