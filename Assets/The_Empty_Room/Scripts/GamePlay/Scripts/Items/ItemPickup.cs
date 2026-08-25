using TER.Interaction;
using TER.Story;
using UnityEngine;

namespace TER.Items
{
    public class ItemPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private ItemDefinition item;
        [SerializeField] private bool destroyOnPickup = true;

        public ItemDefinition Item
        {
            get => item;
            set => item = value;
        }

        public string Prompt
        {
            get
            {
                if (item == null)
                    return "Nhặt";

                return $"Nhấn E — Nhặt {item.DisplayName}";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            return item != null && context != null && context.Inventory != null;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            context.Inventory.Add(item);

            if (item.Kind == ItemKind.Story && item.Story != null)
            {
                StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
                inspect?.Open(item.Story);
            }

            if (destroyOnPickup)
                Destroy(gameObject);
        }
    }
}
