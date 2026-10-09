using TER.Story;
using TER.TDKHOA.NPC;
using UnityEngine;
using UnityEngine.Serialization;

namespace TER.Items
{
    [CreateAssetMenu(fileName = "ItemDefinition", menuName = "TER/Items/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        public string Id;
        public string DisplayName;
        public ItemKind Kind = ItemKind.Loot;
        public bool ConsumedOnUse;
        public StoryEntryDefinition Story;

        
        [Header("Pickup")]
        public SubtitleSequenceDefinition PickupSubtitle;


        [Header("NPC Dialogue")]
        [FormerlySerializedAs("Emotion")]
        public NPCDialogueState State = NPCDialogueState.None;

    }
}
