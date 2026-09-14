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

        public float MoveForward { get; private set; } // W, S
        public float MoveRight { get; private set; }   // A, D
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsCrouching { get; private set; }

        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;
        public event Action OnMuteToggleAction;
        public event Action OnFlashlightToggle;

        // Biến an toàn hỗ trợ test Offline
        private bool IsLocalPlayer => photonView == null || photonView.IsMine;

        private void Start()
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer")
            {
                if (playerCamera != null) playerCamera.SetActive(false);

                if (IsLocalPlayer)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                var camCtrl = GetComponent<TER.Player.Core.PlayerCameraController>();
                if (camCtrl != null) camCtrl.enabled = false;

                var moveCtrl = GetComponent<TER.Player.Core.PlayerMovementController>();
                if (moveCtrl != null) moveCtrl.enabled = false;
            }
            else
            {
                if (playerCamera != null) playerCamera.SetActive(IsLocalPlayer);

                if (IsLocalPlayer)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void Update()
        {
            if (!IsLocalPlayer) return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;

            if (keyboard.mKey.wasPressedThisFrame)
                OnMuteToggleAction?.Invoke();

            if (SceneManager.GetActiveScene().name == "Multiplayer") return;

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
            {
                IsCrouching = !IsCrouching;
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                OnJumpPressed?.Invoke();
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                OnInteractPressed?.Invoke();
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                OnCancelPressed?.Invoke();
            }

            if (keyboard.fKey.wasPressedThisFrame)
            {
                OnFlashlightToggle?.Invoke();
            }
        }
    }
}