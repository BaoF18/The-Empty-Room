using TER.Story;
using UnityEngine;

namespace TER.TDKHOA.NPC
{
    [CreateAssetMenu(
        fileName = "NPCDialogueResponse",
        menuName = "TER/NPC/Dialogue/Response Definition")]
    public class NPCDialogueResponseDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private StoryEntryDefinition story;
        [SerializeField] private NPCDialogueState state = NPCDialogueState.None;

        public string Id => id;
        public StoryEntryDefinition Story => story;
        public NPCDialogueState State => state;

        public bool IsConfigured => story != null &&
            !string.IsNullOrWhiteSpace(story.Body);
    }
}
