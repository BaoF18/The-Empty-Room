using System;
using UnityEngine;
using UnityEngine.InputSystem; // Thêm namespace này

namespace TER.Player.Input
{
    public class PlayerInputReader : MonoBehaviour
    {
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

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            // Kiểm tra thiết bị có sẵn không (tránh crash)
            if (keyboard == null || mouse == null) return;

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
        }
    }
}