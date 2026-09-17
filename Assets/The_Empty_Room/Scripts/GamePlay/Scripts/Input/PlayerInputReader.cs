using Photon.Pun;
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TER.Player.Input
{
    // Kế thừa IPlayerActions để hứng toàn bộ sự kiện từ file Generate của Unity
    public class PlayerInputReader : MonoBehaviourPun, InputSystem_Actions.IPlayerActions
    {
        [Header("Lobby Settings")]
        public GameObject playerCamera;

        // --- HỆ THỐNG INPUT MỚI ---
        private InputSystem_Actions inputActions;

        // --- BIẾN LƯU TRỮ TRỤC LIÊN TỤC (DÀNH CHO CHẠY & XOAY CAM) ---
        public float MoveForward { get; private set; }
        public float MoveRight { get; private set; }
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsCrouching { get; private set; }

        // Cờ cho thiết bị quan sát (SensoryDevice)
        public bool IsSensoryHolding { get; private set; }

        // --- CÁC SỰ KIỆN NÚT BẤM (BUTTON EVENTS) ---
        public event Action OnJumpPressed;
        public event Action OnInteractPressed;
        public event Action OnCancelPressed;
        public event Action OnMuteToggleAction;
        public event Action OnFlashlightTogglePressed;

        // Cụm phím gom từ các hệ thống khác về
        public event Action OnDropPressed;        // Nhả đồ
        public event Action OnRadarTogglePressed; // Bật tắt Radar
        public event Action OnAttackPressed;      // Tấn công / Dùng đồ
        public event Action OnPreviousPressed;    // Lăn chuột / Phím 1
        public event Action OnNextPressed;        // Lăn chuột / Phím 2

        public event Action OnMenuPressed;

        // Biến an toàn: Chỉ nhận lệnh nếu là nhân vật của chính máy tính đang chơi
        private bool IsLocalPlayer => photonView == null || photonView.IsMine;

        private void Awake()
        {
            if (!IsLocalPlayer) return;

            // Khởi tạo bộ Input và đăng ký script này làm nơi xử lý các nút bấm
            inputActions = new InputSystem_Actions();
            inputActions.Player.SetCallbacks(this);
        }

        private void OnEnable()
        {
            if (!IsLocalPlayer || inputActions == null) return;
            inputActions.Enable(); // Bật cầu dao Input
        }

        private void OnDisable()
        {
            if (!IsLocalPlayer || inputActions == null) return;
            inputActions.Disable(); // Tắt cầu dao Input
        }

        private void Start()
        {
            // Xử lý Lobby/Game như logic cũ của ông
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

            // Đọc trục di chuyển (WASD) và xoay Camera (Chuột) liên tục mỗi frame
            if (SceneManager.GetActiveScene().name != "Multiplayer")
            {
                Vector2 moveData = inputActions.Player.Move.ReadValue<Vector2>();
                MoveRight = moveData.x;
                MoveForward = moveData.y;

                Vector2 lookData = inputActions.Player.Look.ReadValue<Vector2>();
                MouseX = lookData.x;
                MouseY = lookData.y;
            }
        }

        // ==========================================================
        // THỰC THI INTERFACE TỪ BẢNG NEW INPUT SYSTEM 
        // (Tất cả Action trong bảng phải có mặt ở đây)
        // ==========================================================

        public void OnMove(InputAction.CallbackContext context) { /* Xử lý mượt hơn bằng ReadValue trong Update */ }
        public void OnLook(InputAction.CallbackContext context) { /* Xử lý mượt hơn bằng ReadValue trong Update */ }

        public void OnSprint(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) IsRunning = true;
            if (context.canceled) IsRunning = false; // Nhả phím Shift thì ngừng chạy
        }

        public void OnCrouch(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) IsCrouching = !IsCrouching; // Bấm 1 cái đổi trạng thái (Toggle)
        }

        public void OnJump(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnJumpPressed?.Invoke();
        }

        public void OnInteract(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnInteractPressed?.Invoke();
        }

        public void OnAttack(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnAttackPressed?.Invoke();
        }

        public void OnPrevious(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnPreviousPressed?.Invoke();
        }

        public void OnNext(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnNextPressed?.Invoke();
        }

        public void OnDrop(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnDropPressed?.Invoke();
        }

        public void OnRadarToggle(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnRadarTogglePressed?.Invoke();
        }

        public void OnSensoryHold(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) IsSensoryHolding = true;   // Khi đè phím T
            if (context.canceled) IsSensoryHolding = false; // Khi nhả phím T
        }

        public void OnFlashlightToggle(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnFlashlightTogglePressed?.Invoke(); 
        }

        public void OnCancel(InputAction.CallbackContext context)
        {
            if (context.started) OnCancelPressed?.Invoke(); 
        }

        public void OnMuteToggle(InputAction.CallbackContext context)
        {
            if (context.started) OnMuteToggleAction?.Invoke(); 
        }

        public void OnSettingMenu(UnityEngine.InputSystem.InputAction.CallbackContext context)
        {
            if (context.performed)
            {
                OnMenuPressed?.Invoke();
            }
        }

        public void OnSwitchScreen(InputAction.CallbackContext context) { /* Chưa dùng tới */ }
    }
}