using System.Collections;
using TER.Interaction;
using TER.Items;
using TER.Story;
using UnityEngine;

namespace TER.Doors
{
    public class DoorInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private ItemDefinition requiredKey;
        [SerializeField] private string requiredFlag;
        [Tooltip("Flag / Signal sẽ được bật khi cửa này mở thành công (dùng để hoàn thành Task hoặc mở khóa sự kiện khác).")]
        [SerializeField] private string openedFlag;
        [SerializeField] private string lockedPrompt;
        [TextArea(1, 3)]
        [SerializeField] private string failMessage;
        [SerializeField] private bool locked = true;
        [SerializeField] private Collider blockingCollider;
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openDuration = 0.8f;

        private bool isOpen;

        public ItemDefinition RequiredKey
        {
            get => requiredKey;
            set => requiredKey = value;
        }

        public string RequiredFlag
        {
            get => requiredFlag;
            set => requiredFlag = value;
        }

        public string OpenedFlag
        {
            get => openedFlag;
            set => openedFlag = value;
        }

        public bool Locked
        {
            get => locked;
            set => locked = value;
        }

        public string Prompt
        {
            get
            {
                if (isOpen)
                    return string.Empty;

                if (locked)
                    return Gate.ResolveLockedPrompt("Nhấn E — Cửa đang khóa");

                return "Nhấn E — Mở cửa";
            }
        }

        private InteractionGate Gate => new InteractionGate
        {
            requiredItem = requiredKey,
            requiredFlag = requiredFlag,
            lockedPrompt = lockedPrompt,
            failMessage = failMessage
        };

        private void Awake()
        {
            if (blockingCollider == null)
                blockingCollider = GetComponent<Collider>();
        }

        public bool CanInteract(InteractionContext context)
        {
            return !isOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (isOpen)
                return;

            InteractionGate gate = Gate;
            if (locked)
            {
                if (!gate.IsSatisfied(context))
                {
                    StoryFeedback.Notify(
                        context,
                        gate.ResolveFailMessage("Cửa đang khóa."));
                    return;
                }

                gate.ConsumeItemIfNeeded(context);
            }

            Open(context);
        }

        public void Unlock()
        {
            locked = false;
        }

        private void Open(InteractionContext context = null)
        {
            isOpen = true;
            locked = false;

            if (!string.IsNullOrEmpty(openedFlag))
            {
                var flags = context != null && context.Flags != null
                    ? context.Flags
                    : TER.Flags.GameFlagStore.FindActiveStore();
                flags?.Set(openedFlag);
            }

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            StartCoroutine(OpenRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            Quaternion start = transform.rotation;
            Quaternion end = start * Quaternion.Euler(0f, 0f, openAngle);
            float duration = Mathf.Max(0.01f, openDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.rotation = Quaternion.Slerp(start, end, t);
                yield return null;
            }

            transform.rotation = end;
        }
    }
}
