using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;

namespace TER.TDKHOA.Pangea
{
    /// <summary>
    /// Gắn vào GameObject của Pangea (hoặc NPC Pangea model).
    /// Kế thừa IInteractable:
    /// - Khi người chơi lại gần bấm E -> Mở PangeaChatUI, khóa di chuyển, mở chuột.
    /// - Khi thoát hội thoại -> Trả lại quyền điều khiển cho Player.
    /// </summary>
    public class PangeaNPCInteraction : MonoBehaviour, IInteractable
    {
        [Header("References")]
        [SerializeField] private PangeaChatUI chatUI;
        [SerializeField] private PangeaConfig config;
        [SerializeField] private Transform lookTarget;

        [Header("Interaction Settings")]
        [SerializeField] private string interactionPrompt = "Trò chuyện với Pangea";
        [SerializeField] private bool canInteract = true;

        // Implement thuộc tính của interface IInteractable
        public string Prompt => $"Nhấn E — {interactionPrompt}";

        private InteractionContext activeContext;
        private bool isInteracting = false;
        private PlayerInputReader cachedInputReader;

        private void Awake()
        {
            // 1. Tự động tìm PangeaChatUI nếu chưa gán trong Inspector
            if (chatUI == null)
            {
                chatUI = FindFirstObjectByType<PangeaChatUI>(FindObjectsInactive.Include);
            }

            // 2. DỌN DẸP SCRIPT NPC CŨ (Urania):
            // Tránh việc PlayerInteractor.GetComponentInParent<IInteractable>() nhặt trúng NPCInteraction cũ
            var oldInteractions = GetComponentsInChildren<TER.TDKHOA.NPC.NPCInteraction>(true);
            foreach (var old in oldInteractions)
            {
                Debug.Log($"[PANGEA] Tự động gỡ bỏ NPCInteraction cũ trên {old.gameObject.name} để nhường tương tác cho Pangea.", this);
                Destroy(old);
            }
            var parentOld = GetComponentsInParent<TER.TDKHOA.NPC.NPCInteraction>(true);
            foreach (var old in parentOld)
            {
                Debug.Log($"[PANGEA] Tự động gỡ bỏ NPCInteraction cũ trên {old.gameObject.name} để nhường tương tác cho Pangea.", this);
                Destroy(old);
            }

            if (lookTarget == null)
            {
                lookTarget = transform;
            }
        }

        private void Start()
        {
            if (chatUI != null)
            {
                chatUI.OnExitRequested += EndInteraction;
                Debug.Log("[PANGEA] PangeaNPCInteraction đã kết nối thành công với PangeaChatUI.", this);
            }
            else
            {
                Debug.LogWarning("[PANGEA] Không tìm thấy PangeaChatUI trong Scene! Hãy chắc chắn PangeaChatCanvas đã có mặt trong Hierarchy.", this);
            }
        }

        private void OnDestroy()
        {
            if (chatUI != null)
            {
                chatUI.OnExitRequested -= EndInteraction;
            }
            if (isInteracting)
            {
                LockPlayerControls(false);
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            if (chatUI == null)
            {
                chatUI = FindFirstObjectByType<PangeaChatUI>(FindObjectsInactive.Include);
            }
            return canInteract && !isInteracting && chatUI != null;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            Debug.Log("[PANGEA] Người chơi bấm E - Bắt đầu trò chuyện với PANGEA!", this);

            activeContext = context;
            isInteracting = true;

            // Tìm và lưu PlayerInputReader của nhân vật để khóa triệt để toàn bộ phím gameplay
            if (context != null && context.Player != null)
            {
                cachedInputReader = context.Player.GetComponent<PlayerInputReader>();
                if (cachedInputReader == null)
                {
                    cachedInputReader = context.Player.GetComponentInChildren<PlayerInputReader>();
                }
            }
            if (cachedInputReader == null)
            {
                cachedInputReader = FindFirstObjectByType<PlayerInputReader>();
            }

            // Khóa toàn bộ phím gameplay (Space, C, WASD, 1-6...), mở chuột để thao tác UI
            LockPlayerControls(true);

            // Mở UI Chatbox với dữ liệu lịch sử đã lưu
            var history = PangeaChatHistory.Instance != null ? PangeaChatHistory.Instance.Messages : null;
            string greeting = config != null ? config.DefaultGreeting : "Chào ngươi, Kaine.";

            chatUI.Open(history, greeting);

            // Quay mặt về phía người chơi nếu có gán lookTarget
            if (lookTarget != null && context != null && context.Player != null)
            {
                Vector3 dir = (context.Player.transform.position - lookTarget.position);
                dir.y = 0;
                if (dir != Vector3.zero)
                {
                    lookTarget.rotation = Quaternion.LookRotation(dir);
                }
            }
        }

        public void EndInteraction()
        {
            if (!isInteracting) return;

            isInteracting = false;

            if (chatUI != null)
            {
                chatUI.Close();
            }

            // Phục hồi lại trạng thái điều khiển bình thường cho Player
            LockPlayerControls(false);
            activeContext = null;
            cachedInputReader = null;
        }

        private void LockPlayerControls(bool lockState)
        {
            // 1. Quản lý con trỏ chuột: Mở chuột để tự do di chuyển click UI, không bị khóa
            Cursor.lockState = lockState ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = lockState;

            // 2. KHÓA TRIỆT ĐỂ MỌI PHÍM GAMEPLAY CỦA PLAYER:
            // Khi tắt PlayerInputReader, Action Map tắt hoàn toàn:
            // - Bấm Space không nhảy và không phát tiếng dậm chân/nhảy
            // - Bấm C không quỳ
            // - Bấm WASD/Shift không di chuyển/chạy
            // - Bấm 1-6 không đổi slot trang bị
            // - Bấm phím đánh/thả đồ/đèn pin đều bị chặn
            if (cachedInputReader != null)
            {
                cachedInputReader.enabled = !lockState;
            }

            // 3. Khóa góc nhìn camera và báo bận hệ thống
            PlayerCameraController.LookLocked = lockState;
            PlayerInteractionLock.SetBusy(lockState);
        }
    }
}
