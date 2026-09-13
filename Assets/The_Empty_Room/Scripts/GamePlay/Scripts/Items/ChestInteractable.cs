using TER.Interaction;
using TER.Story;
using UnityEngine;

namespace TER.Items
{
    public class ChestInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private InteractionGate requirement;
        [SerializeField] private LootDrop lootDrop;
        [SerializeField] private bool locked = true;
        [SerializeField] private string openPrompt = "Nhấn E — Mở hòm";
        [SerializeField] private string openedPrompt = "Đã mở";

        private bool opened;

        public InteractionGate Requirement
        {
            get => requirement;
            set => requirement = value;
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
                if (opened || (lootDrop != null && lootDrop.IsReleased))
                    return openedPrompt;

                if (locked)
                    return requirement.ResolveLockedPrompt("Nhấn E — Hòm đang khóa");

                return string.IsNullOrEmpty(openPrompt) ? "Nhấn E — Mở hòm" : openPrompt;
            }
        }

        private void Awake()
        {
            if (lootDrop == null)
                lootDrop = GetComponent<LootDrop>();
        }

        public bool CanInteract(InteractionContext context)
        {
            if (opened)
                return false;

            return lootDrop == null || !lootDrop.IsReleased;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            if (locked)
            {
                if (!requirement.IsSatisfied(context))
                {
                    StoryFeedback.Notify(
                        context,
                        requirement.ResolveFailMessage("Hòm đang khóa."));
                    return;
                }

                requirement.ConsumeItemIfNeeded(context);
            }

            opened = true;
            locked = false;
            lootDrop?.Release();
        }
    }
}
