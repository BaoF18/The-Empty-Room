using Photon.Pun;
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TER.Player.Input
{
    public class PlayerInputReader : MonoBehaviourPun
    {
        [Header("Lobby Settings")]
        public GameObject playerCamera;

        // Phím di chuyển
        public float MoveForward { get; private set; } // W, S
        public float MoveRight { get; private set; }   // A, D

        // Chuột
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }

        // Nút bấm trạng thái
        public bool IsRunning { get; private set; }
        public bool IsCrouching { get; private set; }

        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;
        public event Action OnMuteToggleAction;
        public event Action OnFlashlightToggle;

        private void Start()
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer")
            {
                // 1. Tắt camera cá nhân trên đầu nhân vật
                if (playerCamera != null) playerCamera.SetActive(false);

                // 2. Ép nhả chuột ở sảnh chờ để bấm nút UI
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                // 3. Tắt các script thừa đang cản trở (Tránh lỗi mất chuột do file Camera tự khóa lại)
                var camCtrl = GetComponent("PlayerCameraController") as MonoBehaviour;
                if (camCtrl != null) camCtrl.enabled = false;

                var moveCtrl = GetComponent("PlayerMovementController") as MonoBehaviour;
                if (moveCtrl != null) moveCtrl.enabled = false;
            }
            else
            {
                // Ở trong game TestMaze -> Bật camera cá nhân
                if (playerCamera != null) playerCamera.SetActive(photonView.IsMine);

                // Khóa chuột lại để xoay góc nhìn 3D (chỉ khóa máy của mình)
                if (photonView.IsMine)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void Update()
        {
            if (!photonView.IsMine) return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            // Kiểm tra thiết bị có sẵn không (tránh crash)
            if (keyboard == null || mouse == null) return;

            if (keyboard.mKey.wasPressedThisFrame)
            {
                OnMuteToggleAction?.Invoke();
            }

            if (SceneManager.GetActiveScene().name == "Multiplayer") return;

            // 1. Trục di chuyển (W/S, A/D)
            float moveW = keyboard.wKey.isPressed ? 1f : 0f;
            float moveS = keyboard.sKey.isPressed ? 1f : 0f;
            float moveD = keyboard.dKey.isPressed ? 1f : 0f;
            float moveA = keyboard.aKey.isPressed ? 1f : 0f;

            MoveForward = moveW - moveS;
            MoveRight = moveD - moveA;

            // 2. Trục chuột (Delta)
            Vector2 mouseDelta = mouse.delta.ReadValue();
            MouseX = mouseDelta.x;
            MouseY = mouseDelta.y;

            // 3. Đè Shift để chạy
            IsRunning = keyboard.leftShiftKey.isPressed;

            // 4. Bấm C để Khom/Đứng
            if (keyboard.cKey.wasPressedThisFrame)
            {
                IsCrouching = !IsCrouching;
            }

            // 5. Bấm Space để Nhảy
            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                OnJumpPressed?.Invoke();
            }

            // 6. Bấm E để Tương tác
            if (keyboard.eKey.wasPressedThisFrame)
            {
                OnInteractPressed?.Invoke();
            }

            // 7. Bấm Escape để Hủy
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                OnCancelPressed?.Invoke();
            }

            // 9. Bấm F để bật/tắt đèn pin
            if (keyboard.fKey.wasPressedThisFrame)
            {
                OnFlashlightToggle?.Invoke();
            }

            // 8. Bấm phím M để bật/tắt Micro (Đã sửa theo chuẩn Input System mới)
            if (keyboard.mKey.wasPressedThisFrame)
            {
                OnMuteToggleAction?.Invoke();
            }
        }
    }
}