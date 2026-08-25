using System;
using UnityEngine;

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
            // Trục di chuyển
            MoveForward = UnityEngine.Input.GetAxis("Vertical");
            MoveRight = UnityEngine.Input.GetAxis("Horizontal");

            // Trục chuột
            MouseX = UnityEngine.Input.GetAxis("Mouse X");
            MouseY = UnityEngine.Input.GetAxis("Mouse Y");

            // Đè Shift để chạy
            IsRunning = UnityEngine.Input.GetKey(KeyCode.LeftShift);

            // Bấm C để Khom/Đứng
            if (UnityEngine.Input.GetKeyDown(KeyCode.C))
            {
                IsCrouching = !IsCrouching;
            }

            // Bấm Space để Nhảy
            if (UnityEngine.Input.GetKeyDown(KeyCode.Space))
            {
                OnJumpPressed?.Invoke();
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.E))
            {
                OnInteractPressed?.Invoke();
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                OnCancelPressed?.Invoke();
            }
        }
    }
}