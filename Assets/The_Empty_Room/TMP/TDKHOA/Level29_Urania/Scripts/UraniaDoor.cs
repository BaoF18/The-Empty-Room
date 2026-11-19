using System.Collections;
using UnityEngine;
using TER.Interaction;
using TER.Items;
using TER.Story;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Script điều khiển cánh cửa phòng Urania (WoodDoor.001 / Door.001).
    /// Hoàn toàn độc lập, không sửa đổi DoorInteractable gốc của dự án.
    /// 
    /// Tiến trình cốt truyện theo từng mốc:
    /// - Mốc 1 (Mission 2): Cửa bị khóa chặt. Khi người chơi nhấn [E] kiểm tra cửa -> Gửi signal 'signal.urania.door_checked' để hoàn thành Mission 2.
    /// - Mốc 2 (Sau khi mở két lấy chìa khóa): Dù đã có chìa khóa, cửa VẪN KHÓA nếu chưa nói chuyện với Urania trong Conversation 3.
    /// - Mốc 3 (Mission 7): Sau khi chọn option "Tiếp tục" trong Conversation 3 -> Cửa cho phép dùng chìa khóa mở bung ra -> Gửi signal 'signal.urania.escaped' để hoàn thành Mission 7.
    /// </summary>
    public class UraniaDoor : MonoBehaviour, IInteractable
    {
        [Header("Door Rotation & Animation")]
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openDuration = 0.8f;
        [SerializeField] private Collider blockingCollider;

        [Header("Điều kiện 1: Chìa khóa (Key Requirement)")]
        [Tooltip("Vật phẩm chìa khóa (ItemDefinition). Nếu để trống sẽ kiểm tra theo keyItemId.")]
        [SerializeField] private ItemDefinition requiredKey;

        [Tooltip("ID của chìa khóa trong túi đồ (Ví dụ: Key_Door_IronSafe)")]
        [SerializeField] private string keyItemId = "Key_Door_IronSafe";

        [Tooltip("Xóa chìa khóa khỏi túi đồ sau khi mở cửa thành công")]
        [SerializeField] private bool consumeKey = false;

        [Header("Điều kiện 2: Lựa chọn từ Conversation 3 (Choice Requirement)")]
        [Tooltip("Signal nhận được khi kết thúc Conversation 3 và chọn option Tiếp tục")]
        [SerializeField] private string requiredChoiceSignal = "signal.urania.choice_continue";

        [Tooltip("Kênh sự kiện nhiệm vụ. Tự động tìm trong scene nếu để trống.")]
        [SerializeField] private MissionEventChannel missionEventChannel;

        [Header("Tín hiệu nhiệm vụ (Mission Signals)")]
        [Tooltip("Signal hoàn thành Mission 02 khi người chơi kiểm tra cửa lần đầu")]
        [SerializeField] private string mission2Signal = "signal.urania.door_checked";

        [Tooltip("Signal hoàn thành Mission 07 khi mở cửa thoát hiểm thành công")]
        [SerializeField] private string escapeSignal = "signal.urania.escaped";

        [Header("Thông báo cho người chơi (Feedback Messages)")]
        [TextArea(1, 3)]
        [SerializeField] private string noKeyMessage = "Cửa đã bị khóa chặt từ bên ngoài... Có lẽ mình nên nói chuyện với cô gái đằng kia trước.";

        [TextArea(1, 3)]
        [SerializeField] private string needTalkToUraniaMessage = "Bạn đã có chìa khóa, nhưng Urania đang nhìn bạn với ánh mắt đầy lo lắng... Hãy nói chuyện với cô ấy trước khi quyết định mở cửa!";

        [TextArea(1, 3)]
        [SerializeField] private string unlockedMessage = "Bạn đã dùng chìa khóa mở cánh cửa và bước tiếp vào hành lang...";

        [Header("Âm thanh (Audio)")]
        [SerializeField] private AudioClip unlockAudio;
        [SerializeField] private AudioClip lockedJiggleAudio;
        [SerializeField] private AudioSource audioSource;

        // Trạng thái cửa
        [SerializeField] private bool locked = true;
        private bool isOpen = false;
        private bool permanentlyLocked = false;
        private Quaternion closedRotation;
        private Quaternion openRotation;

        private bool hasReceivedChoiceSignal = false;
        private bool hasSentMission2Signal = false;
        private bool hasSentEscapeSignal = false;

        public bool Locked
        {
            get => locked;
            set => locked = value;
        }

        public bool IsOpen => isOpen;
        public bool IsPermanentlyLocked => permanentlyLocked;

        public string Prompt
        {
            get
            {
                if (isOpen || permanentlyLocked)
                    return string.Empty;

                bool hasKey = CheckHasKey(null);
                bool hasChoice = CheckHasChoiceSignal(null);

                if (!hasKey)
                    return "Nhấn [E] — Cửa đang khóa";

                if (!hasChoice)
                    return "Nhấn [E] — Cần nói chuyện với Urania trước";

                return "Nhấn [E] — Dùng chìa khóa mở cửa thoát hiểm";
            }
        }

        private void Awake()
        {
            // Thiết lập layer Door theo quy tắc của game
            int doorLayer = LayerMask.NameToLayer("Door");
            if (doorLayer != -1)
            {
                gameObject.layer = doorLayer;
                if (blockingCollider != null)
                    blockingCollider.gameObject.layer = doorLayer;
            }

            if (blockingCollider == null)
                blockingCollider = GetComponent<Collider>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            // Lưu góc xoay đóng / mở
            closedRotation = transform.rotation;
            openRotation = closedRotation * Quaternion.Euler(0f, 0f, openAngle);

            // Lắng nghe tín hiệu từ MissionEventChannel
            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised += HandleSignalRaised;
            }
        }

        private void OnDestroy()
        {
            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised -= HandleSignalRaised;
            }
        }

        private void HandleSignalRaised(string signal)
        {
            if (!string.IsNullOrEmpty(signal) && signal == requiredChoiceSignal)
            {
                hasReceivedChoiceSignal = true;
                Debug.Log($"<color=green>[UraniaDoor] Đã nhận tín hiệu '{signal}' từ Conversation 3! Cửa đã sẵn sàng mở bằng chìa khóa.</color>");
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            return !isOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (isOpen || permanentlyLocked)
                return;

            bool hasKey = CheckHasKey(context);
            bool hasChoice = CheckHasChoiceSignal(context);

            // GIAI ĐOẠN 1: Chưa có chìa khóa -> Báo khóa và gửi signal Mission 2
            if (!hasKey)
            {
                TrySendMission2Signal(context);
                PlaySound(lockedJiggleAudio);
                StoryFeedback.Notify(context, noKeyMessage);
                return;
            }

            // GIAI ĐOẠN 2: Có chìa khóa nhưng CHƯA chọn "Tiếp tục" trong Conversation 3
            if (!hasChoice)
            {
                PlaySound(lockedJiggleAudio);
                StoryFeedback.Notify(context, needTalkToUraniaMessage);
                Debug.Log("<color=yellow>[UraniaDoor] Người chơi đã có chìa khóa nhưng chưa chọn 'Tiếp tục' trong hội thoại với Urania. Cửa chưa thể mở!</color>");

                // Đảm bảo Urania dừng tuần tra và ra đứng chặn cửa tại Stop Point
                var stopTrigger = FindFirstObjectByType<UraniaStopPointTrigger>();
                if (stopTrigger != null)
                {
                    stopTrigger.TeleportUraniaToStopPoint();
                }

                return;
            }

            // GIAI ĐOẠN 3: ĐÃ CÓ CHÌA KHÓA + ĐÃ CHỌN "TIẾP TỤC" -> MỞ CỬA THOÁT HIỂM!
            UnlockAndOpenDoor(context);
        }

        private void UnlockAndOpenDoor(InteractionContext context)
        {
            if (consumeKey)
            {
                ConsumeKey(context);
            }

            PlaySound(unlockAudio);
            StoryFeedback.Notify(context, unlockedMessage);

            AutoUnlockAndOpen();
            SendEscapeSignal(context);

            Debug.Log("<color=green>[UraniaDoor] Mở khóa thành công! Đã thỏa mãn cả chìa khóa và lựa chọn Tiếp tục từ Urania.</color>");
        }

        /// <summary>
        /// Mở cửa bung ra tự động (hỗ trợ gọi từ trigger của Urania hoặc puzzle)
        /// </summary>
        public void AutoUnlockAndOpen()
        {
            isOpen = true;
            locked = false;

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(openRotation, false));
        }

        /// <summary>
        /// Tự động đóng và khóa lại cửa
        /// </summary>
        public void AutoCloseAndLock()
        {
            isOpen = false;
            locked = true;

            if (blockingCollider != null)
                blockingCollider.enabled = true;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(closedRotation, true));
        }

        /// <summary>
        /// Tự động đóng sập và khóa vĩnh viễn cửa, không cho tương tác lại nữa
        /// </summary>
        public void LockPermanently(float duration = -1f)
        {
            isOpen = false;
            locked = true;
            permanentlyLocked = true;

            if (blockingCollider != null)
                blockingCollider.enabled = true;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(closedRotation, true, duration));
        }

        public void Unlock()
        {
            locked = false;
        }

        public void AllowOpenWithKey()
        {
            hasReceivedChoiceSignal = true;
        }

        public bool CheckHasKey(InteractionContext context)
        {
            var inv = context?.Inventory;
            if (inv == null && context?.Player != null)
            {
                inv = context.Player.GetComponent<TER.Items.Inventory>();
            }
            if (inv == null)
            {
                inv = FindFirstObjectByType<TER.Items.Inventory>();
            }

            if (inv != null)
            {
                if (requiredKey != null && inv.Has(requiredKey))
                    return true;

                if (!string.IsNullOrEmpty(keyItemId) && inv.HasId(keyItemId))
                    return true;

                if (inv.Items != null)
                {
                    foreach (var it in inv.Items)
                    {
                        if (it == null) continue;
                        if (requiredKey != null && it == requiredKey) return true;
                        if (!string.IsNullOrEmpty(keyItemId) && (it.Id == keyItemId || it.name.Equals(keyItemId, System.StringComparison.OrdinalIgnoreCase))) return true;
                        if (it.name.IndexOf("key", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            it.DisplayName.IndexOf("chìa khóa", System.StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }

            // Kiểm tra cờ flag trong GameFlagStore (dự phòng)
            var flags = context?.Flags ?? TER.Flags.GameFlagStore.FindActiveStore();
            if (flags != null)
            {
                if (flags.Has("key_obtained") || flags.Has("has_door_key") || flags.Has("signal.urania.safe_opened"))
                    return true;
            }

            return false;
        }

        public bool CheckHasChoiceSignal(InteractionContext context)
        {
            if (hasReceivedChoiceSignal)
                return true;

            var flags = context?.Flags ?? TER.Flags.GameFlagStore.FindActiveStore();
            if (flags != null && !string.IsNullOrEmpty(requiredChoiceSignal))
            {
                if (flags.Has(requiredChoiceSignal))
                {
                    hasReceivedChoiceSignal = true;
                    return true;
                }
            }

            return false;
        }

        private void ConsumeKey(InteractionContext context)
        {
            var inv = context?.Inventory ?? FindFirstObjectByType<TER.Items.Inventory>();
            if (inv == null) return;

            if (requiredKey != null && inv.Has(requiredKey))
            {
                inv.Remove(requiredKey);
                return;
            }

            if (inv.Items != null)
            {
                for (int i = 0; i < inv.Items.Count; i++)
                {
                    var it = inv.Items[i];
                    if (it == null) continue;
                    if (!string.IsNullOrEmpty(keyItemId) && (it.Id == keyItemId || it.name.Equals(keyItemId, System.StringComparison.OrdinalIgnoreCase)))
                    {
                        inv.Remove(it);
                        return;
                    }
                }
            }
        }

        private void TrySendMission2Signal(InteractionContext context)
        {
            if (hasSentMission2Signal || string.IsNullOrEmpty(mission2Signal))
                return;

            hasSentMission2Signal = true;

            if (missionEventChannel != null)
                missionEventChannel.Raise(mission2Signal);

            var flags = context?.Flags ?? TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(mission2Signal);

            var manager = FindFirstObjectByType<MissionManager>();
            manager?.ReceiveSignal(mission2Signal);

            Debug.Log($"<color=cyan>[UraniaDoor] Đã gửi signal '{mission2Signal}' hoàn thành Mission 02 (Khám phá xung quanh)!</color>");
        }

        private void SendEscapeSignal(InteractionContext context = null)
        {
            if (hasSentEscapeSignal || string.IsNullOrEmpty(escapeSignal))
                return;

            hasSentEscapeSignal = true;

            if (missionEventChannel != null)
                missionEventChannel.Raise(escapeSignal);

            var flags = context?.Flags ?? TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(escapeSignal);

            var manager = FindFirstObjectByType<MissionManager>();
            manager?.ReceiveSignal(escapeSignal);

            Debug.Log($"<color=cyan>[UraniaDoor] Đã gửi signal '{escapeSignal}' hoàn thành Mission 07 (Thoát khỏi phòng Urania)!</color>");
        }

        private IEnumerator RotateDoorRoutine(Quaternion targetRotation, bool isClosing, float customDuration = -1f)
        {
            Quaternion startRotation = transform.rotation;
            float duration = customDuration > 0f ? customDuration : Mathf.Max(0.01f, openDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.rotation = Quaternion.Slerp(startRotation, targetRotation, t);
                yield return null;
            }

            transform.rotation = targetRotation;
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null) return;

            if (audioSource != null)
                audioSource.PlayOneShot(clip);
            else
                AudioSource.PlayClipAtPoint(clip, transform.position);
        }
    }
}
