using Photon.Pun;
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TER.Player.Input
{
    public class PlayerInputReader : MonoBehaviourPun, InputSystem_Actions.IPlayerActions
    {
        [Header("Lobby Settings")]
        public GameObject playerCamera;

        private InputSystem_Actions inputActions;

        public Vector2 MoveInput { get; private set; }
        public Vector2 LookInput { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsSensoryHolding { get; private set; }

        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;
        public event Action OnMuteToggleAction;
        public event Action OnFlashlightToggle;
        public event Action OnAttackEvent;
        public event Action OnRadarToggleEvent;

        private void Awake()
        {
            inputActions = new InputSystem_Actions();
            inputActions.Player.SetCallbacks(this);
        }

        private void OnEnable()
        {
            if (photonView.IsMine) inputActions.Player.Enable();
        }

        private void OnDisable()
        {
            if (photonView.IsMine) inputActions.Player.Disable();
        }

        private void Start()
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer")
            {
                if (playerCamera != null) playerCamera.SetActive(false);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                var camCtrl = GetComponent("PlayerCameraController") as MonoBehaviour;
                if (camCtrl != null) camCtrl.enabled = false;

                var moveCtrl = GetComponent("PlayerMovementController") as MonoBehaviour;
                if (moveCtrl != null) moveCtrl.enabled = false;
            }
            else
            {
                if (playerCamera != null) playerCamera.SetActive(photonView.IsMine);
                if (photonView.IsMine)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void Update()
        {
        }


        public void OnMove(InputAction.CallbackContext context) { MoveInput = context.ReadValue<Vector2>(); }
        public void OnLook(InputAction.CallbackContext context) { LookInput = context.ReadValue<Vector2>(); }

        public void OnSprint(InputAction.CallbackContext context)
        {
            if (context.started) IsSprinting = true;
            else if (context.canceled) IsSprinting = false;
        }

        public void OnCrouch(InputAction.CallbackContext context)
        {
            if (context.started) IsCrouching = !IsCrouching;
        }

        public void OnJump(InputAction.CallbackContext context) { if (context.started) OnJumpPressed?.Invoke(); }
        public void OnInteract(InputAction.CallbackContext context) { if (context.started) OnInteractPressed?.Invoke(); }
        public void OnAttack(InputAction.CallbackContext context) { if (context.started) OnAttackEvent?.Invoke(); }
        public void OnRadar(InputAction.CallbackContext context) { if (context.started) OnRadarToggleEvent?.Invoke(); }
        public void OnFlashlight(InputAction.CallbackContext context) { if (context.started) OnFlashlightToggle?.Invoke(); }
        public void OnMute(InputAction.CallbackContext context) { if (context.started) OnMuteToggleAction?.Invoke(); }
        public void OnCancel(InputAction.CallbackContext context) { if (context.started) OnCancelPressed?.Invoke(); }

        public void OnSensory(InputAction.CallbackContext context)
        {
            if (context.started) IsSensoryHolding = true;
            else if (context.canceled) IsSensoryHolding = false;
        }

        public void OnPrevious(InputAction.CallbackContext context) { }
        public void OnNext(InputAction.CallbackContext context) { }
        public void OnSwitchScreen(InputAction.CallbackContext context) { }
    }

}

