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

        public float MoveForward { get; private set; } 
        public float MoveRight { get; private set; }   
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsCrouching { get; private set; }

        public Vector2 MoveInput => new Vector2(MoveRight, MoveForward);
        public bool IsSprinting => IsRunning;
        public bool IsSensoryHolding { get; private set; }

        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;
        public event Action OnMuteToggleAction;
        public event Action OnFlashlightToggle;
        public event Action OnRadarToggleEvent;

        public event Action OnDropPressed;
        public event Action<int> OnHotbarSelected;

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

        // --- CÁC HÀM LẮNG NGHE INPUT ACTION ---

        public void OnMove(InputValue value)
        {
            if (!IsLocalPlayer || SceneManager.GetActiveScene().name == "Multiplayer") return;
            Vector2 move = value.Get<Vector2>();
            MoveRight = move.x; MoveForward = move.y;
        }

        public void OnLook(InputValue value)
        {
            if (!IsLocalPlayer || SceneManager.GetActiveScene().name == "Multiplayer") return;
            Vector2 look = value.Get<Vector2>();
            MouseX = look.x; MouseY = look.y;
        }

        public void OnSprint(InputValue value)
        {
            if (!IsLocalPlayer || SceneManager.GetActiveScene().name == "Multiplayer") return;
            IsRunning = value.isPressed;
        }

        public void OnCrouch(InputValue value)
        {
            if (!IsLocalPlayer || SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (value.isPressed) IsCrouching = !IsCrouching;
        }

        public void OnJump(InputValue value) { if (IsLocalPlayer && value.isPressed) OnJumpPressed?.Invoke(); }
        public void OnInteract(InputValue value) { if (IsLocalPlayer && value.isPressed) OnInteractPressed?.Invoke(); }
        public void OnCancel(InputValue value) { if (IsLocalPlayer && value.isPressed) OnCancelPressed?.Invoke(); }
        public void OnFlashlight(InputValue value) { if (IsLocalPlayer && value.isPressed) OnFlashlightToggle?.Invoke(); }
        public void OnRadar(InputValue value) { if (IsLocalPlayer && value.isPressed) OnRadarToggleEvent?.Invoke(); }
        public void OnMute(InputValue value) { if (IsLocalPlayer && value.isPressed) OnMuteToggleAction?.Invoke(); }
        public void OnSensory(InputValue value) { if (IsLocalPlayer) IsSensoryHolding = value.isPressed; }
        public void OnDrop(InputValue value) { if (IsLocalPlayer && value.isPressed) OnDropPressed?.Invoke(); }
        public void OnHotbar1(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(0); }
        public void OnHotbar2(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(1); }
        public void OnHotbar3(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(2); }
        public void OnHotbar4(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(3); }
        public void OnHotbar5(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(4); }
        public void OnHotbar6(InputValue value) { if (IsLocalPlayer && value.isPressed) OnHotbarSelected?.Invoke(5); }
    }
}