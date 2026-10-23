using TER.Story;
using UnityEngine;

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
        public Sprite Icon;
        public SubtitleSequenceDefinition PickupSubtitle;

    }
}
