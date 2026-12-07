using System.Collections;
using TER.Flags;
using TER.Interaction;
using TER.Items;
using TER.Story;
using UnityEngine;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Controls the Urania room exit door across three story stages:
    /// 1. No key -> stays locked and emits the door-checked mission signal.
    /// 2. Key obtained, before "Continue" choice -> stays locked and triggers Urania's stop-point confrontation.
    /// 3. Key obtained + "Continue" choice -> unlocks, swings open, and emits the escape signal.
    /// </summary>
    public class UraniaDoor : MonoBehaviour, IInteractable
    {
        [Header("Door Rotation & Animation")]
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openDuration = 0.8f;
        [SerializeField] private Collider blockingCollider;

        [Header("Key Requirement")]
        [SerializeField] private ItemDefinition requiredKey;
        [SerializeField] private string keyItemId = "Key_Door_IronSafe";
        [SerializeField] private bool consumeKey = false;

        [Header("Story & Signal Wiring")]
        [SerializeField] private string requiredChoiceSignal = "signal.urania.choice_continue";
        [SerializeField] private MissionEventChannel missionEventChannel;
        [SerializeField] private UraniaStopPointTrigger stopPointTrigger;
        [SerializeField] private string mission2Signal = "signal.urania.door_checked";
        [SerializeField] private string escapeSignal = "signal.urania.escaped";

        [Header("Feedback Messages")]
        [TextArea(1, 3)]
        [SerializeField] private string noKeyMessage = "Cửa đã bị khóa chặt từ bên ngoài... Có lẽ mình nên nói chuyện với cô gái đằng kia trước.";
        [TextArea(1, 3)]
        [SerializeField] private string needTalkToUraniaMessage = "Bạn đã có chìa khóa, nhưng Urania đang nhìn bạn với ánh mắt đầy lo lắng... Hãy nói chuyện với cô ấy trước khi quyết định mở cửa!";
        [TextArea(1, 3)]
        [SerializeField] private string unlockedMessage = "Bạn đã dùng chìa khóa mở cánh cửa và bước tiếp vào hành lang...";

        [Header("Audio")]
        [SerializeField] private AudioClip unlockAudio;
        [SerializeField] private AudioClip lockedJiggleAudio;
        [SerializeField] private AudioSource audioSource;

        [SerializeField] private bool locked = true;

        private bool isOpen;
        private bool permanentlyLocked;
        private Quaternion closedRotation;
        private Quaternion openRotation;
        private Coroutine rotateRoutine;

        private bool hasReceivedChoiceSignal;
        private bool hasSentMission2Signal;
        private bool hasSentEscapeSignal;

        private Inventory cachedInventory;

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

                if (!CheckHasKey(null))
                    return "Nhấn [E] — Cửa đang khóa";

                if (!CheckHasChoiceSignal(null))
                    return "Nhấn [E] — Cần nói chuyện với Urania trước";

                return "Nhấn [E] — Dùng chìa khóa mở cửa thoát hiểm";
            }
        }

        private void Awake()
        {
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

            closedRotation = transform.rotation;
            openRotation = closedRotation * Quaternion.Euler(0f, 0f, openAngle);

            if (missionEventChannel != null)
                missionEventChannel.OnSignalRaised += HandleSignalRaised;
        }

        private void OnDestroy()
        {
            if (missionEventChannel != null)
                missionEventChannel.OnSignalRaised -= HandleSignalRaised;
        }

        private void HandleSignalRaised(string signal)
        {
            if (!string.IsNullOrEmpty(signal) && signal == requiredChoiceSignal)
                hasReceivedChoiceSignal = true;
        }

        public bool CanInteract(InteractionContext context)
        {
            return !isOpen && !permanentlyLocked;
        }

        public void Interact(InteractionContext context)
        {
            if (isOpen || permanentlyLocked)
                return;

            // Stage 1: No key yet -> notify and emit door-checked signal once.
            if (!CheckHasKey(context))
            {
                if (!hasSentMission2Signal)
                {
                    hasSentMission2Signal = true;
                    UraniaSignalUtility.Emit(mission2Signal, missionEventChannel, context?.Flags);
                }

                PlaySound(lockedJiggleAudio);
                StoryFeedback.Notify(context, noKeyMessage);
                return;
            }

            // Stage 2: Has key, but has not chosen "Continue" yet -> keep locked and ensure Urania blocks the door.
            if (!CheckHasChoiceSignal(context))
            {
                PlaySound(lockedJiggleAudio);
                StoryFeedback.Notify(context, needTalkToUraniaMessage);
                ResolveStopPointTrigger()?.TeleportUraniaToStopPoint();
                return;
            }

            // Stage 3: Has key and chose "Continue" -> unlock, open, and emit escape signal once.
            if (consumeKey)
                ConsumeKey(context);

            PlaySound(unlockAudio);
            StoryFeedback.Notify(context, unlockedMessage);
            AutoUnlockAndOpen();

            if (!hasSentEscapeSignal)
            {
                hasSentEscapeSignal = true;
                UraniaSignalUtility.Emit(escapeSignal, missionEventChannel, context?.Flags);
            }
        }

        public void AutoUnlockAndOpen()
        {
            isOpen = true;
            locked = false;
            SetBlockingColliderEnabled(false);
            StartRotation(openRotation);
        }

        public void AutoCloseAndLock()
        {
            isOpen = false;
            locked = true;
            SetBlockingColliderEnabled(true);
            StartRotation(closedRotation);
        }

        public void LockPermanently(float duration = -1f)
        {
            isOpen = false;
            locked = true;
            permanentlyLocked = true;
            SetBlockingColliderEnabled(true);
            StartRotation(closedRotation, duration);
        }

        public void Unlock() => locked = false;
        public void AllowOpenWithKey() => hasReceivedChoiceSignal = true;

        public bool CheckHasKey(InteractionContext context)
        {
            Inventory inv = ResolveInventory(context);
            if (inv != null)
            {
                if (requiredKey != null && inv.Has(requiredKey))
                    return true;

                if (!string.IsNullOrEmpty(keyItemId) && inv.HasId(keyItemId))
                    return true;

                if (inv.Items != null)
                {
                    for (int i = 0; i < inv.Items.Count; i++)
                    {
                        if (MatchesKeyItem(inv.Items[i]))
                            return true;
                    }
                }
            }

            GameFlagStore flags = UraniaSignalUtility.ResolveFlagStore(context?.Flags);
            return flags != null &&
                   (flags.Has("key_obtained") || flags.Has("has_door_key") || flags.Has("signal.urania.safe_opened"));
        }

        public bool CheckHasChoiceSignal(InteractionContext context)
        {
            if (hasReceivedChoiceSignal)
                return true;

            GameFlagStore flags = UraniaSignalUtility.ResolveFlagStore(context?.Flags);
            if (flags != null && !string.IsNullOrEmpty(requiredChoiceSignal) && flags.Has(requiredChoiceSignal))
            {
                hasReceivedChoiceSignal = true;
                return true;
            }

            return false;
        }

        private bool MatchesKeyItem(ItemDefinition item)
        {
            if (item == null)
                return false;

            if (requiredKey != null && item == requiredKey)
                return true;

            if (!string.IsNullOrEmpty(keyItemId) &&
                (item.Id == keyItemId || item.name.Equals(keyItemId, System.StringComparison.OrdinalIgnoreCase)))
                return true;

            if (item.name.IndexOf("key", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return !string.IsNullOrEmpty(item.DisplayName) &&
                   item.DisplayName.IndexOf("chìa khóa", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ConsumeKey(InteractionContext context)
        {
            Inventory inv = ResolveInventory(context);
            if (inv == null)
                return;

            if (requiredKey != null && inv.Has(requiredKey))
            {
                inv.Remove(requiredKey);
                return;
            }

            if (inv.Items == null || string.IsNullOrEmpty(keyItemId))
                return;

            for (int i = 0; i < inv.Items.Count; i++)
            {
                ItemDefinition item = inv.Items[i];
                if (item != null &&
                    (item.Id == keyItemId || item.name.Equals(keyItemId, System.StringComparison.OrdinalIgnoreCase)))
                {
                    inv.Remove(item);
                    return;
                }
            }
        }

        private void SetBlockingColliderEnabled(bool enabledState)
        {
            if (blockingCollider != null)
                blockingCollider.enabled = enabledState;
        }

        private void StartRotation(Quaternion targetRotation, float customDuration = -1f)
        {
            if (rotateRoutine != null)
                StopCoroutine(rotateRoutine);

            rotateRoutine = StartCoroutine(RotateDoorRoutine(targetRotation, customDuration));
        }

        private IEnumerator RotateDoorRoutine(Quaternion targetRotation, float customDuration)
        {
            Quaternion startRotation = transform.rotation;
            float duration = customDuration > 0f ? customDuration : Mathf.Max(0.01f, openDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                transform.rotation = Quaternion.Slerp(startRotation, targetRotation, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }

            transform.rotation = targetRotation;
            rotateRoutine = null;
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null)
                return;

            if (audioSource != null)
                audioSource.PlayOneShot(clip);
            else
                AudioSource.PlayClipAtPoint(clip, transform.position);
        }

        private Inventory ResolveInventory(InteractionContext context)
        {
            if (context?.Inventory != null)
            {
                cachedInventory = context.Inventory;
                return cachedInventory;
            }

            if (cachedInventory == null)
            {
                cachedInventory = context?.Player != null
                    ? context.Player.GetComponent<Inventory>()
                    : null;

                if (cachedInventory == null)
                    cachedInventory = FindFirstObjectByType<Inventory>();
            }

            return cachedInventory;
        }

        private UraniaStopPointTrigger ResolveStopPointTrigger()
        {
            if (stopPointTrigger == null)
            {
                stopPointTrigger = transform.root.GetComponentInChildren<UraniaStopPointTrigger>(true)
                    ?? FindFirstObjectByType<UraniaStopPointTrigger>();
            }

            return stopPointTrigger;
        }
    }
}
