using TER.Interaction;
using TER.Items;
using TER.Radar;
using UnityEngine;

namespace TER.Story
{
    public class StoryInspectable : MonoBehaviour, IInteractable
    {
        [SerializeField] private StoryEntryDefinition story;
        [SerializeField] private ItemDefinition addToInventory;
        [SerializeField] private bool hideRadarAfterRead = true;

        public StoryEntryDefinition Story
        {
            get => story;
            set
            {
                story = value;
                ApplyRadarPing();
            }
        }

        public ItemDefinition AddToInventory
        {
            get => addToInventory;
            set => addToInventory = value;
        }

        public string Prompt => "Nhấn E — Đọc";

        private void Awake()
        {
            ApplyRadarPing();
        }

        private void ApplyRadarPing()
        {
            RadarPing ping = GetComponent<RadarPing>();
            if (ping == null)
                ping = gameObject.AddComponent<RadarPing>();

            ping.Category = RadarCategory.Story;
            ping.Label = story != null && !string.IsNullOrEmpty(story.Title)
                ? story.Title
                : "Story";
        }

        public bool CanInteract(InteractionContext context)
        {
            return story != null && context != null && context.Player != null;
        }

        public void Interact(InteractionContext context)
        {
            if (addToInventory != null && context != null && context.Inventory != null)
            {
                if (!context.Inventory.Has(addToInventory))
                    context.Inventory.Add(addToInventory);
            }

            StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
            inspect?.Open(story);

            if (hideRadarAfterRead)
            {
                RadarPing ping = GetComponent<RadarPing>();
                if (ping != null)
                    ping.enabled = false;
            }
        }
    }
}
