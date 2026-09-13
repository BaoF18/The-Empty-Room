using TER.Interaction;
using TER.Story;
using UnityEngine;
using TDKHOAInventory = TER.TDKHOA.Items.Inventory;

public class LimiteditemPickup : TER.Items.ItemPickup, IInteractable
{
    [SerializeField] private bool destroyWhenCollected = true;

    public new string Prompt
    {
        get
        {
            if (Item == null)
                return "Pick up";

            return $"press E - Pick up {Item.DisplayName}";
        }
    }

    public new bool CanInteract(InteractionContext context)
    {
        return Item != null &&
            context != null &&
            context.Inventory != null;
    }

    public new void Interact(
            InteractionContext context)
    {
        if (!CanInteract(context))
            return;

        TDKHOAInventory inventory =
            context.Player.GetComponent<TDKHOAInventory>();

        if (inventory == null)
        {
            Debug.LogWarning(
                "TDKHOA Inventory was not found.",
                context.Player);

            return;
        }

        if (!inventory.TryAdd(Item))
        {
            Debug.Log("Inventory is full.", inventory);
            return;
        }

        context.Player.GetComponent<TER.TDKHOA.Items.HeldItemController>()?.PlayPickupAnimation();

        if (Item.Kind == TER.Items.ItemKind.Story &&
            Item.Story != null)
        {
            StoryInspectUI inspect =
                context.Player.GetComponent<StoryInspectUI>();

            inspect?.Open(Item.Story);
        }

        if (destroyWhenCollected)
            Destroy(gameObject);
    }
}
