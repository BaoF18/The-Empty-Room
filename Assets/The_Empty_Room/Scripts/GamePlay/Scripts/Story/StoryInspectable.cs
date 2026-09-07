using TER.Interaction;
using TER.Radar;
using UnityEngine;

namespace TER.Story
{
    public class StoryInspectable : MonoBehaviour, IInteractable
    {
        [SerializeField] private StoryEntryDefinition story;

        public StoryEntryDefinition Story
        {
            get => story;
            set
            {
                story = value;
                ApplyRadarPing();
            }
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
            StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
            inspect?.Open(story);
        }
    }
}
