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

        public static readonly List<PlayerVisibilityController> ActivePlayers = new List<PlayerVisibilityController>(4);

        private void OnEnable()
        {
            if (!ActivePlayers.Contains(this))
                ActivePlayers.Add(this);
        }

        private void OnDisable()
        {
            ActivePlayers.Remove(this);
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
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            isInLobby = (sceneName == "Home" || sceneName == "Multiplayer");

            ApplyVisibility();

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
            int maxPlayers = 4;
            ulong ownerId = IsSpawned ? OwnerClientId : 0;
            int playerIndex = (int)(ownerId % (ulong)maxPlayers);
            float spacing = 2f;
            float xPos = (playerIndex * spacing) - ((maxPlayers - 1) * spacing / 2f);

            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.position = new Vector3(xPos, 0f, 0f);
            transform.rotation = Quaternion.Euler(0, 180, 0);

            if (cc != null) cc.enabled = true;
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

            //ToggleComponent<TER.Player.Input.PlayerInputReader>(canControl);
            ToggleComponent<TER.Player.Core.PlayerMovementController>(canControl);
            ToggleComponent<TER.Player.Core.PlayerCameraController>(canControl);
            ToggleComponent<TER.Player.Animation.PlayerAnimationController>(canControl);
            ToggleComponent<TER.Interaction.PlayerInteractor>(canControl);
            ToggleComponent<TER.Interaction.InteractionPromptUI>(canControl);
            ToggleComponent<TER.Story.StoryInspectUI>(canControl);
            ToggleComponent<TER.Puzzles.PuzzleSession>(canControl);
            ToggleComponent<TER.TDKHOA.Items.InventoryToolbarUI>(canControl);
            ToggleComponent<TER.TDKHOA.Items.ItemDropController>(canControl);
            ToggleComponent<TER.TDKHOA.Items.ItemThrowController>(canControl);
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

            // 4. XỬ LÝ CANVAS TÚI ĐỒ & GIAO DIỆN CỦA LOCAL / REMOTE PLAYER
            // Chỉ bật Canvas túi đồ trên Local Player khi vào trận (không ở trong sảnh Lobby).
            Canvas[] childCanvases = GetComponentsInChildren<Canvas>(true);
            foreach (var c in childCanvases)
            {
                if (c != null && c.name.Contains("InventoryCanvas"))
                {
                    c.gameObject.SetActive(canControl);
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

        private void ToggleComponent<T>(bool state) where T : MonoBehaviour
        {
            T comp = GetComponent<T>();
            if (comp != null) comp.enabled = state;
        }
    }
}