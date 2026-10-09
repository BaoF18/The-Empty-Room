using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TER.TDKHOA.Input
{
    public class Modified_PlayerInputReader : MonoBehaviour
    {
        public float MoveForward { get; private set; }
        public float MoveRight { get; private set; }
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsCrouching { get; private set; }

        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;

        private void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;

            float moveW = keyboard.wKey.isPressed ? 1f : 0f;
            float moveS = keyboard.sKey.isPressed ? 1f : 0f;
            float moveD = keyboard.dKey.isPressed ? 1f : 0f;
            float moveA = keyboard.aKey.isPressed ? 1f : 0f;
            MoveForward = moveW - moveS;
            MoveRight = moveD - moveA;

            Vector2 mouseDelta = mouse.delta.ReadValue();
            MouseX = mouseDelta.x;
            MouseY = mouseDelta.y;
            IsRunning = keyboard.leftShiftKey.isPressed;

            if (keyboard.cKey.wasPressedThisFrame)
                IsCrouching = !IsCrouching;

            if (keyboard.spaceKey.wasPressedThisFrame)
                OnJumpPressed?.Invoke();

            if (keyboard.eKey.wasPressedThisFrame)
                OnInteractPressed?.Invoke();

            if (keyboard.escapeKey.wasPressedThisFrame)
                OnCancelPressed?.Invoke();
        }
    }
}
