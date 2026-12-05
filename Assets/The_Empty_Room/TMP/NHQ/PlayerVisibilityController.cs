using System;
using System.Collections.Generic;
using TER.Player.Core;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Visibility
{
    public class PlayerVisibilityController : NetworkBehaviour
    {
        [Header("Cấu hình Hiển thị (Kéo các mesh muốn GIẤU vào đây)")]
        [SerializeField] private List<Renderer> bodyPartsToHide = new List<Renderer>();

        [Header("Thành phần cần tắt của người chơi khác")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;

        [Header("Các Script điều khiển (Tắt ở Sảnh & Tắt ở máy người khác)")]
        [SerializeField] private List<MonoBehaviour> controlScripts = new List<MonoBehaviour>();

        [Header("Trạng thái Game")]
        public bool isInLobby = false;

        private readonly NetworkVariable<int> syncedSlotIndex = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>
        /// Unique server-allocated player slot (0..3) used consistently for lobby positioning and map spawns.
        /// </summary>
        public int AssignedSlotIndex => syncedSlotIndex.Value >= 0
            ? syncedSlotIndex.Value
            : (int)((IsSpawned ? OwnerClientId : 0) % 4);

        public static readonly List<PlayerVisibilityController> ActivePlayers = new List<PlayerVisibilityController>(4);

        /// <summary>
        /// Raised whenever a player is added to or removed from <see cref="ActivePlayers"/>.
        /// </summary>
        public static event Action OnActivePlayersChanged;

        private void OnEnable()
        {
            if (!ActivePlayers.Contains(this))
            {
                ActivePlayers.Add(this);
                OnActivePlayersChanged?.Invoke();
            }
        }

        private void OnDisable()
        {
            if (ActivePlayers.Remove(this))
                OnActivePlayersChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            syncedSlotIndex.OnValueChanged -= HandleSlotIndexChanged;
            // Remove immediately on despawn instead of waiting for OnDisable/Destroy so wipe-out checks and team UI stay accurate.
            if (ActivePlayers.Remove(this))
                OnActivePlayersChanged?.Invoke();
        }

        private void Start()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                ApplyVisibility();
            }
        }

        public override void OnNetworkSpawn()
        {
            syncedSlotIndex.OnValueChanged += HandleSlotIndexChanged;

            if (IsServer && TER.Services.SessionManager.Instance != null)
            {
                syncedSlotIndex.Value = TER.Services.SessionManager.Instance.GetOrAllocatePlayerSlot(OwnerClientId);
            }

            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            isInLobby = (sceneName == "Home" || sceneName == "Home 1" || sceneName == "Multiplayer" || sceneName == "Multiplayer 1");

            ApplyVisibility();

            if (isInLobby)
                PlaceInLobbySlot();
        }

        private void HandleSlotIndexChanged(int previousSlot, int newSlot)
        {
            if (isInLobby)
                PlaceInLobbySlot();
        }

        public void SetLobbyState(bool inLobby)
        {
            isInLobby = inLobby;
            if (inLobby)
                PlaceInLobbySlot();
            ApplyVisibility();
        }

        void PlaceInLobbySlot()
        {
            TER.Services.SessionManager.ResolveLobbySlotPose(AssignedSlotIndex, out Vector3 pos, out Quaternion rot);

            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();

            if (cc != null) cc.enabled = true;
        }

        /// <summary>
        /// Replaces the first-person hide list after a character mesh swap.
        /// </summary>
        public void SetBodyPartsToHide(IReadOnlyList<Renderer> parts)
        {
            var copy = new List<Renderer>(parts != null ? parts.Count : 0);
            if (parts != null)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i] != null)
                        copy.Add(parts[i]);
                }
            }

            bodyPartsToHide.Clear();
            bodyPartsToHide.AddRange(copy);
        }

        public void CopyHiddenPartNames(List<string> destination)
        {
            if (destination == null)
                return;

            destination.Clear();
            for (int i = 0; i < bodyPartsToHide.Count; i++)
            {
                if (bodyPartsToHide[i] != null)
                    destination.Add(bodyPartsToHide[i].name);
            }
        }

        public void ApplyVisibility()
        {
            bool isLocal = true;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned)
            {
                isLocal = IsOwner;
            }

            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>(true);
            if (audioListener == null) audioListener = GetComponentInChildren<AudioListener>(true);

            // 1. XỬ LÝ BODY MESH (Ở sảnh hiện hết; Vào trận thì ẩn đầu/thân của mình, hiện full người của đồng đội)
            foreach (Renderer part in bodyPartsToHide)
            {
                if (part != null)
                {
                    if (isInLobby) part.enabled = true;
                    else part.enabled = !isLocal;
                }
            }

            // 2. XỬ LÝ CAMERA & AUDIO
            // QUAN TRỌNG: Phải bật GameObject chứa Camera cho cả đồng đội (nhưng tắt Component Camera và AudioListener)
            // để xương cánh tay (HeldItemController) và Đèn pin của đồng đội có thể xoay theo hướng nhìn!
            if (isInLobby)
            {
                if (playerCamera != null)
                {
                    playerCamera.enabled = false;
                    playerCamera.gameObject.SetActive(false);
                }
                if (audioListener != null) audioListener.enabled = false;
            }
            else
            {
                if (playerCamera != null)
                {
                    playerCamera.gameObject.SetActive(true);
                    playerCamera.enabled = isLocal;
                }
                if (audioListener != null) audioListener.enabled = isLocal;
            }

            // 3. XỬ LÝ SCRIPT ĐIỀU KHIỂN & CÁCH LY SCRIPT CÁ NHÂN
            bool canControl = !isInLobby && isLocal;

            foreach (MonoBehaviour script in controlScripts)
            {
                if (script != null) script.enabled = canControl;
            }

            // Keep PlayerInputReader enabled for the local player even in the lobby (for Mute/Menu),
            // while disabling and disposing InputSystem_Actions on remote player clones.
            var inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
            if (inputReader != null)
            {
                inputReader.enabled = isLocal;
                inputReader.RefreshNetworkInputOwnership();
            }
            ToggleComponent<TER.Player.Core.PlayerMovementController>(canControl);
            ToggleComponent<TER.Player.Core.PlayerCameraController>(canControl);
            ToggleComponent<TER.Player.Animation.PlayerAnimationController>(canControl);
            ToggleComponent<TER.Interaction.PlayerInteractor>(canControl);
            ToggleComponent<TER.Interaction.InteractionPromptUI>(canControl);
            ToggleComponent<TER.Story.StoryInspectUI>(canControl);
            ToggleComponent<TER.Puzzles.PuzzleSession>(canControl);
            ToggleComponent<TER.TDKHOA.Items.InventoryToolbarUI>(canControl);
            ToggleComponent<TER.TDKHOA.Items.InventoryWarningUI>(canControl);
            ToggleComponent<TER.UI.PlayerHealFlashUI>(canControl);
            ToggleComponent<TER.TDKHOA.Items.ItemDropController>(canControl);
            ToggleComponent<TER.TDKHOA.Items.ItemThrowController>(canControl);
            ToggleComponent<TER.Items.PlayerBombHandler>(canControl);
            ToggleComponent<TER.PlayerSystems.SensoryDevice>(canControl);

            var flashlight = GetComponent<TER.Flashlight.FlashlightController>();
            if (flashlight != null) flashlight.SetRemoteMode(!isLocal);

            var radar = GetComponent<TER.Items.RadarSystem>();
            if (radar != null) radar.SetRemoteMode(!isLocal);

            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = isInLobby || isLocal;
            }

            // 4. XỬ LÝ CANVAS CỦA LOCAL / REMOTE PLAYER (HUD MÁU, TÚI ĐỒ, OVERLAY)
            // Chỉ bật các Canvas 2D (ScreenSpaceOverlay / ScreenSpaceCamera) trên Local Player khi vào trận.
            // Các Remote Player tuyệt đối không render Canvas 2D (tránh đè thanh máu, túi đồ của người khác lên màn hình).
            // Riêng Canvas 3D (WorldSpace - như Tên & Voice Icon trên đầu) thì luôn bật để nhìn thấy nhau cả ở Sảnh và trong trận.
            Canvas[] childCanvases = GetComponentsInChildren<Canvas>(true);
            foreach (var c in childCanvases)
            {
                if (c == null) continue;

                if (c.renderMode == RenderMode.WorldSpace)
                {
                    // Luôn hiển thị bảng tên và icon voice chớp tắt trên đầu nhân vật (cả ở Sảnh chờ lẫn trong trận đấu)
                    c.gameObject.SetActive(true);
                }
                else
                {
                    // Screen Space 2D (InventoryCanvas, PlayerHUD_Canvas thanh máu, TextPlayScreenCanvas):
                    if (!isLocal || isInLobby)
                    {
                        c.gameObject.SetActive(false);
                    }
                    else
                    {
                        // Khi vào trận (isLocal && !isInLobby):
                        // Tuyệt đối KHÔNG tự ý bật các Canvas dạng popup/giải đố/jumpscare/phụ đề
                        // (Ví dụ: Khóa số CombinationLockCanvas, StoryInspectCanvas, StorySubtitleCanvas, Jumpscare_Screen...)
                        string canvasName = c.gameObject.name;
                        if (canvasName.Contains("CombinationLock") || 
                            canvasName.Contains("Lock") || 
                            canvasName.Contains("Inspect") || 
                            canvasName.Contains("Puzzle") ||
                            canvasName.Contains("Jumpscare") ||
                            canvasName.Contains("Subtitle"))
                        {
                            c.gameObject.SetActive(false);
                            continue;
                        }

                        c.gameObject.SetActive(true);
                    }
                }
            }

            // Nếu trong scene có InventoryCanvas mồ côi (chưa được gán hoặc bị sót lại từ scene gốc):
            // Luôn ẩn đi để tránh hiển thị đè 6 ô trống vô dụng lên màn hình!
            var sceneCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var sc in sceneCanvases)
            {
                if (sc != null && sc.name.Contains("InventoryCanvas") && sc.transform.parent == null)
                {
                    sc.gameObject.SetActive(false);
                }
            }

            // 5. XỬ LÝ CON TRỎ CHUỘT
            if (isLocal)
            {
                if (isInLobby || PlayerInteractionLock.IsBusy)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        public Camera ViewCamera
        {
            get
            {
                if (playerCamera == null)
                    playerCamera = GetComponentInChildren<Camera>(true);
                return playerCamera;
            }
        }

        /// <summary>
        /// Người chết xem camera này từ vị trí mắt. Ẩn các mesh đầu/thân để không nhìn từ trong hộp sọ.
        /// </summary>
        public void SetSpectatorFirstPerson(bool hideBody)
        {
            if (!hideBody)
            {
                ApplyVisibility();
                return;
            }

            for (int i = 0; i < bodyPartsToHide.Count; i++)
            {
                if (bodyPartsToHide[i] != null)
                    bodyPartsToHide[i].enabled = false;
            }
        }

        private void ToggleComponent<T>(bool state) where T : MonoBehaviour
        {
            T comp = GetComponent<T>();
            if (comp != null) comp.enabled = state;
        }
    }
}