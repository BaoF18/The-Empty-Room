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
        [SerializeField] private string lockedPrompt;
        [TextArea(1, 3)]
        [SerializeField] private string failMessage;
        [SerializeField] private bool locked = true;
        [SerializeField] private Collider blockingCollider;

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

            Open();
        }

        public void Unlock()
        {
            locked = false;
        }

        private void Open()
        {
            isOpen = true;
            locked = false;

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            transform.rotation *= Quaternion.Euler(0f, 0f, 90f);
        }
    }
}
