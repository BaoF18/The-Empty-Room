using TER.Player.Core;
using Photon.Pun;
using TER.Player.Data;
using TER.TDKHOA.Input;
using UnityEngine;

namespace TER.TDKHOA.Gameplay
{
    [RequireComponent(typeof(Modified_PlayerInputReader))]
    public class Modified_PlayerCameraController : MonoBehaviourPun
    {
        [SerializeField] private PlayerMovementData data;
        [SerializeField] private Transform cameraTransform; // Kéo Main Camera vào đây

        private Modified_PlayerInputReader inputReader;
        private float xRotation = 0f;

        private void Awake()
        {
            inputReader = GetComponent<Modified_PlayerInputReader>();

            if ((photonView != null && !photonView.IsMine))
            {
                if (cameraTransform != null)
                {
                    cameraTransform.gameObject.SetActive(false);
                }
                return; 
            }

            // Khóa con trỏ chuột vào giữa màn hình và ẩn nó đi
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // Bắt buộc dùng LateUpdate cho Camera để tránh giật hình (Jitter)
        private void LateUpdate()
        {
            if ((photonView != null && !photonView.IsMine)) return;

            if (data == null || cameraTransform == null) return;
            if (PlayerInteractionLock.IsBusy) return;

            // 1. Xoay TRÁI/PHẢI (Tác động lên toàn bộ cơ thể nhân vật)
            float mouseX = inputReader.MouseX * data.MouseSensitivity * Time.deltaTime;
            transform.Rotate(Vector3.up * mouseX);

            // 2. Ngước LÊN/XUỐNG (Chỉ tác động lên cái Cổ / Camera)
            float mouseY = inputReader.MouseY * data.MouseSensitivity * Time.deltaTime;
            xRotation -= mouseY;

            // Khóa góc ngước để không bị gãy cổ (lật ngược đầu ra sau)
            xRotation = Mathf.Clamp(xRotation, -data.UpDownLookLimit, data.UpDownLookLimit);
            cameraTransform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        }
    }
}