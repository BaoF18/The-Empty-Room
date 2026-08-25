using UnityEngine;

namespace TER.Story
{
    [CreateAssetMenu(fileName = "StoryEntry", menuName = "TER/Story/Story Entry")]
    public class StoryEntryDefinition : ScriptableObject
    {
        public string Title;
        [TextArea(4, 12)]
        public string Body;
        public AudioClip Voice;
    }
}
