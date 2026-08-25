using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    public class StoryInspectable : MonoBehaviour, IInteractable
    {
        [SerializeField] private StoryEntryDefinition story;

        public StoryEntryDefinition Story
        {
            get => story;
            set => story = value;
        }

        public string Prompt => "Nhấn E — Đọc";

        public bool CanInteract(InteractionContext context)
        {
            return story != null && context != null && context.Player != null;
        }

        public void Interact(InteractionContext context)
        {
            StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
            inspect?.Open(story);
        }
    }
}
