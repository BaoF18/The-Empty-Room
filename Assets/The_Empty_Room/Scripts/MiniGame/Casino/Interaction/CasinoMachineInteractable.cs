using TER.Interaction;
using UnityEngine;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Gắn lên chiếc máy Casino Bar-777 3D trong thế giới.
    /// Tích hợp trực tiếp với hệ thống Raycast IInteractable của game.
    /// Cho phép bạn thoải mái tắt SetActive(false) GameObject CanvasCasino từ trước khi nhấn Play.
    /// Khi ngắm vào máy -> Hiện Prompt [E] Chơi Bar-777.
    /// Khi nhấn E -> Đánh thức CanvasCasino (SetActive true) và mở game.
    /// </summary>
    public class CasinoMachineInteractable : MonoBehaviour, IInteractable
    {
        [Header("Tích hợp Casino Game")]
        [Tooltip("Kéo trực tiếp GameObject CanvasCasino vào đây (thoải mái tắt SetActive false trong Editor)")]
        [SerializeField] private GameObject casinoCanvasRoot;

        [Tooltip("Script CasinoGame (sẽ tự động lấy từ casinoCanvasRoot nếu chưa gán)")]
        [SerializeField] private CasinoGame casinoGame;

        [Header("Giao diện tương tác")]
        [Tooltip("Dòng chữ nhắc lệnh của hệ thống Raycast")]
        [SerializeField] private string interactPrompt = "E - Play";

        [Tooltip("UI Prompt tùy chỉnh (ô chữ nhật màu đen bọc nút E-Play nếu có)")]
        [SerializeField] private GameObject customBlackBoxPromptUI;

        public string Prompt => interactPrompt;

        private void Awake()
        {
            ResolveReferences();

            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(false);
            }

            // Cảnh báo nếu máy chưa có Collider (Raycast sẽ bị xuyên qua)
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning($"[CasinoMachineInteractable] '{gameObject.name}' chưa có Collider! Hãy thêm BoxCollider để tia Raycast của người chơi có thể bắn trúng máy.");
            }
        }

        private void Start()
        {
            // Nếu bạn đã tắt SetActive(false) CanvasCasino từ ngoài Editor:
            // Đánh thức nhẹ 1 frame lúc start để CasinoGame nạp dữ liệu & bật nhạc 3D ngoài đời, sau đó tắt lại
            if (casinoCanvasRoot != null && !casinoCanvasRoot.activeSelf)
            {
                casinoCanvasRoot.SetActive(true);
                ResolveReferences();
                casinoCanvasRoot.SetActive(false);
            }
        }

        private void ResolveReferences()
        {
            if (casinoCanvasRoot != null && casinoGame == null)
            {
                casinoGame = casinoCanvasRoot.GetComponentInChildren<CasinoGame>(true);
            }

            if (casinoGame != null && casinoCanvasRoot == null)
            {
                casinoCanvasRoot = casinoGame.gameObject;
            }

            if (casinoGame == null && casinoCanvasRoot == null)
            {
                casinoGame = GetComponentInChildren<CasinoGame>(true);
                if (casinoGame == null)
                {
                    casinoGame = FindObjectOfType<CasinoGame>(true);
                }
                if (casinoGame != null)
                {
                    casinoCanvasRoot = casinoGame.gameObject;
                }
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            // Nếu có tham chiếu Canvas GameObject: kiểm tra xem Canvas đang mở hay đóng
            if (casinoCanvasRoot != null)
            {
                return !casinoCanvasRoot.activeSelf;
            }

            if (casinoGame != null)
            {
                return !casinoGame.IsGameOpen;
            }

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(false);
            }

            // 1. Đánh thức GameObject CanvasCasino dậy
            if (casinoCanvasRoot != null)
            {
                casinoCanvasRoot.SetActive(true);
            }

            // 2. Lấy lại tham chiếu CasinoGame nếu chưa có
            if (casinoGame == null && casinoCanvasRoot != null)
            {
                casinoGame = casinoCanvasRoot.GetComponentInChildren<CasinoGame>(true);
            }

            // 3. Mở giao diện chơi game
            if (casinoGame != null)
            {
                casinoGame.OpenGame();
            }
        }

        /// <summary>
        /// Cho phép bật/tắt ô chữ nhật nền đen tùy chỉnh khi người chơi rà tia raycast vào/ra
        /// </summary>
        public void SetCustomPromptVisible(bool visible)
        {
            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(visible);
            }
        }
    }
}
