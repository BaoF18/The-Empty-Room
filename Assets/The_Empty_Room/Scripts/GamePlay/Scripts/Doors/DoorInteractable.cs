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
        [SerializeField] private bool locked = true;
        [SerializeField] private Collider blockingCollider;

        [Header("Dialogue")]
        [SerializeField] private DialogueLine lockedDialogue = new DialogueLine
        {
            title = "Cửa khóa",
            body = "Cửa đang khóa. Cần chìa hoặc mở khóa trước."
        };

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
                    return "Nhấn E — Mở cửa (đang khóa)";

                return "Nhấn E — Mở cửa";
            }
        }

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

            if (locked && !CanUnlock(context))
            {
                DialogueLine line = lockedDialogue.HasContent
                    ? lockedDialogue
                    : new DialogueLine
                    {
                        title = "Cửa khóa",
                        body = "Cửa đang khóa. Cần chìa hoặc mở khóa trước."
                    };
                Dialogue.Show(context, line);
                return;
            }

            Open();
        }

        public void Unlock()
        {
            locked = false;
        }

        private bool CanUnlock(InteractionContext context)
        {
            if (!string.IsNullOrEmpty(requiredFlag) &&
                context.Flags != null &&
                context.Flags.Has(requiredFlag))
            {
                return true;
            }

            if (requiredKey != null &&
                context.Inventory != null &&
                context.Inventory.Has(requiredKey))
            {
                if (requiredKey.ConsumedOnUse)
                    context.Inventory.Remove(requiredKey);

                return true;
            }

            return false;
        }

        private void Open()
        {
            isOpen = true;
            locked = false;

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            transform.rotation *= Quaternion.Euler(0f, 0f, 90f);
            Debug.Log("Door opened");
        }
    }
}
