using System;
using UnityEngine;
using TER.MiniGame.SafeKeypad.UI;
using TER.MiniGame.SafeKeypad.Interaction;
using TER.Story;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Gắn lên Két Sắt (cùng cấp SafeInteractable) hoặc Canvas Keypad (cùng cấp SafeKeypadUI).
    /// - Khi người chơi tương tác với két sắt làm UI Keypad bật lên.
    /// - Khi người chơi đóng UI Keypad lại -> Tự động gửi signal hoàn thành Objective 2 của Mission 3!
    /// </summary>
    public class UraniaSafeKeypadSignal : MonoBehaviour
    {
        [Header("Giao diện Keypad UI")]
        [Tooltip("Kéo SafeKeypadUI vào đây. Nếu để trống sẽ tự động tìm trên GameObject hoặc trong Scene.")]
        [SerializeField] private SafeKeypadUI keypadUI;

        [Tooltip("Kéo SafeInteractable vào đây (tùy chọn).")]
        [SerializeField] private SafeInteractable safeInteractable;

        [Header("Cấu hình Tín hiệu Nhiệm vụ (Objective 2 - Mission 3)")]
        [Tooltip("Signal gửi đi khi đóng UI Keypad két sắt (Mặc định: signal.urania.safe_keypad_closed)")]
        [SerializeField] private string completionSignal = "signal.urania.safe_keypad_closed";

        [Tooltip("Kênh sự kiện nhiệm vụ. Tự động tìm trong scene nếu để trống.")]
        [SerializeField] private MissionEventChannel missionEventChannel;

        [Tooltip("Chỉ gửi signal 1 lần đầu tiên đóng UI")]
        [SerializeField] private bool triggerOnce = true;

        [Header("Thông báo phản hồi (Feedback)")]
        [TextArea(1, 3)]
        [SerializeField] private string hintMessage = "Két sắt yêu cầu mã bảo mật 4 chữ số... Mình cần tìm manh mối mật mã quanh căn phòng.";

        private bool hasTriggered = false;
        private bool wasOpen = false;

        private void Awake()
        {
            // Tự động tìm component SafeKeypadUI nếu chưa gán
            if (keypadUI == null)
            {
                keypadUI = GetComponent<SafeKeypadUI>() ?? GetComponentInChildren<SafeKeypadUI>(true);
            }
            if (keypadUI == null)
            {
                keypadUI = FindFirstObjectByType<SafeKeypadUI>(FindObjectsInactive.Include);
            }

            // Tự động tìm SafeInteractable nếu chưa gán
            if (safeInteractable == null)
            {
                safeInteractable = GetComponent<SafeInteractable>() ?? GetComponentInParent<SafeInteractable>();
            }

            // Lắng nghe sự kiện đóng từ UI
            if (keypadUI != null)
            {
                keypadUI.OnCloseRequested += HandleCloseRequested;
            }
        }

        private void OnDestroy()
        {
            if (keypadUI != null)
            {
                keypadUI.OnCloseRequested -= HandleCloseRequested;
            }
        }

        private void Update()
        {
            if (keypadUI == null) return;

            // Cơ chế nhận diện fallback: Theo dõi trạng thái IsOpen
            if (keypadUI.IsOpen)
            {
                wasOpen = true;
            }
            else if (wasOpen)
            {
                // UI vừa mới chuyển từ mở sang đóng!
                wasOpen = false;
                TriggerCompletion();
            }
        }

        private void HandleCloseRequested()
        {
            TriggerCompletion();
        }

        /// <summary>
        /// Gửi tín hiệu hoàn thành Objective 2 của Mission 3
        /// </summary>
        public void TriggerCompletion()
        {
            if (triggerOnce && hasTriggered)
                return;

            hasTriggered = true;

            // 1. Gửi tín hiệu qua MissionEventChannel
            if (missionEventChannel != null)
            {
                missionEventChannel.Raise(completionSignal);
            }

            // 2. Lưu trạng thái vào GameFlagStore
            var flags = TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(completionSignal);

            // 3. Gửi trực tiếp tới MissionManager
            var missionManager = FindFirstObjectByType<MissionManager>();
            missionManager?.ReceiveSignal(completionSignal);

            // 4. Hiển thị gợi ý cho người chơi
            if (!string.IsNullOrEmpty(hintMessage))
            {
                StoryFeedback.Notify(null, hintMessage);
            }

            Debug.Log($"<color=cyan>[UraniaSafeKeypadSignal] Người chơi đã đóng UI két sắt -> Đã phát signal '{completionSignal}' hoàn thành Objective 2 của Mission 03!</color>");
        }
    }
}

