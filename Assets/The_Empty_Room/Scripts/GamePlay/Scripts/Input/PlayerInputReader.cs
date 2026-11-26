
using System;
using TER.Radar;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Unity.Netcode;

namespace TER.Player.Input
{
    // Kế thừa IPlayerActions để hứng toàn bộ sự kiện từ file Generate của Unity
    public class PlayerInputReader : MonoBehaviour, InputSystem_Actions.IPlayerActions
    {
        [Header("Lobby Settings")]
        public GameObject playerCamera;
        public GameObject playerHealthHUD;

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

        // Giữ Alt trong một LookFocusZone thì camera quay về điểm nhìn.
        public bool IsLookFocusHolding { get; private set; }

        public bool IsInteractHeld { get; private set; }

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
        public event Func<bool> TryConsumeAttackForThrow;
        public event Action OnAttackReleased;
        public event Action OnUseItemPressed;     // Húp đồ

        public event Action OnMenuPressed;

        public event Action<int> OnSlotSelected;

        // --- SINGLEPLAYER UI / TAB EVENT ---
        public event Action OnTabPressed;

        public static event Action<PlayerInputReader> OnLocalPlayerReady;

        // Biến an toàn: Chỉ nhận lệnh nếu là nhân vật của chính máy tính đang chơi
        private bool IsLocalPlayer
        {
            get
            {
                var netObj = GetComponent<Unity.Netcode.NetworkObject>();
                // Nếu đang chơi Online, chỉ nhận lệnh nếu mình là Chủ của nhân vật này
                if (netObj != null && netObj.IsSpawned)
                {
                    return netObj.IsOwner;
                }
                // Nếu chơi Offline (Test Level), luôn là của mình
                return true;
            }
        }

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
            IsLookFocusHolding = false;
            if (!IsLocalPlayer || inputActions == null) return;
            inputActions.Disable(); // Tắt cầu dao Input
        }

        private void Start()
        {
            // Xử lý Lobby/Game như logic cũ của ông
            if (SceneManager.GetActiveScene().name == "Multiplayer")
            {
                if (playerCamera != null) playerCamera.SetActive(false);
                if (playerHealthHUD != null) playerHealthHUD.SetActive(false);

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

            var netObj = GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsOwner)
            {
                // Nếu chơi Online và đây là nhân vật của mình -> Báo cáo!
                OnLocalPlayerReady?.Invoke(this);
            }
            else if (netObj == null && IsLocalPlayer)
            {
                // Nếu chơi Offline -> Báo cáo!
                OnLocalPlayerReady?.Invoke(this);
            }

            else
            {
                if (playerCamera != null) playerCamera.SetActive(IsLocalPlayer);
                if (playerHealthHUD != null) playerHealthHUD.SetActive(IsLocalPlayer);

                if (IsLocalPlayer)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void Update()
        {
            if (!IsLocalPlayer || inputActions == null)
            {
                IsInteractHeld = false;
                return;
            }

            bool inLobby = SceneManager.GetActiveScene().name == "Multiplayer";
            IsInteractHeld = !inLobby && inputActions.Player.Interact.IsPressed();

            if (!inLobby)
            {
                Vector2 moveData = inputActions.Player.Move.ReadValue<Vector2>();
                MoveRight = moveData.x;
                MoveForward = moveData.y;

                Vector2 lookData = inputActions.Player.Look.ReadValue<Vector2>();
                MouseX = lookData.x;
                MouseY = lookData.y;
                IsLookFocusHolding = ReadLookFocusHeld();

                // Singleplayer Tab input
                if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
                {
                    OnTabPressed?.Invoke();
                }
            }
            else
            {
                IsLookFocusHolding = false;
            }
        }

        private static bool ReadLookFocusHeld()
        {
            if (Cursor.lockState != CursorLockMode.Locked)
                return false;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return false;

            return keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
        }


        public void OnMove(InputAction.CallbackContext context) {  }
        public void OnLook(InputAction.CallbackContext context) {  }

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
        public void OnUseItem(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;
            if (context.started) OnUseItemPressed?.Invoke();
        }


        // Shared use-item input, including the NPC green cube command.
        public bool WasUseItemPressedThisFrame()
        {
            return isActiveAndEnabled && IsLocalPlayer && inputActions != null &&
                SceneManager.GetActiveScene().name != "Multiplayer" &&
                inputActions.Player.Attack.enabled &&
                inputActions.Player.Attack.WasPressedThisFrame();
        }

        /// <summary>
        /// Checks if Tab key was pressed this frame in Singleplayer mode.
        /// </summary>
        public bool WasTabPressedThisFrame()
        {
            if (!IsLocalPlayer || SceneManager.GetActiveScene().name == "Multiplayer") return false;
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.tabKey.wasPressedThisFrame;
        }

        public void OnAttack(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer") return;

            if (context.started)
            {
                if (IsMouseButton(context) && ConsumeAttackForThrow())
                    return;

                OnAttackPressed?.Invoke();
            }
            else if (context.canceled)
            {
                OnAttackReleased?.Invoke();
            }
        }

        private static bool IsMouseButton(InputAction.CallbackContext context)
        {
            return context.control != null && context.control.device is Mouse;
        }

        private bool ConsumeAttackForThrow()
        {
            if (TryConsumeAttackForThrow == null)
                return false;

            foreach (Func<bool> handler in TryConsumeAttackForThrow.GetInvocationList())
            {
                if (handler())
                    return true;
            }

            return false;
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

        public void OnSlot1(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(0);
        }
        public void OnSlot2(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(1);
        }
        public void OnSlot3(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(2);
        }
        public void OnSlot4(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(3);
        }
        public void OnSlot5(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(4);
        }
        public void OnSlot6(InputAction.CallbackContext context)
        {
            if (SceneManager.GetActiveScene().name != "Multiplayer" && context.started) OnSlotSelected?.Invoke(5);
        }

        public void OnSwitchScreen(InputAction.CallbackContext context) { }

        public void OnRadarScreenDistance(InputAction.CallbackContext context)
        {
            SelectRadarScreen(context, RadarScreen.Distance);
        }

        public void OnRadarScreenMap(InputAction.CallbackContext context)
        {
            SelectRadarScreen(context, RadarScreen.Map);
        }

        public void OnRadarScreenMenu(InputAction.CallbackContext context)
        {
            SelectRadarScreen(context, RadarScreen.Menu);
        }

        private void SelectRadarScreen(InputAction.CallbackContext context, RadarScreen screen)
        {
            if (SceneManager.GetActiveScene().name == "Multiplayer")
                return;
            if (!context.started)
                return;

            RadarScreenState state = GetComponent<RadarScreenState>();
            if (state == null)
                state = gameObject.AddComponent<RadarScreenState>();
            state.TrySelect(screen);
        }
    }
}