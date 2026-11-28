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

        [Header("Radar")]
        [Tooltip("Bật thì vật phẩm này hiện trên radar khi còn nằm dưới đất.")]
        public bool ShowOnRadar = false;

        [Tooltip("Bật thì ra khỏi tầm radar vẫn hiện ở mép và xoay về phía vật phẩm.")]
        public bool ImportantOnRadar = false;

        [Header("Pickup")]
        public Sprite Icon;
        public SubtitleSequenceDefinition PickupSubtitle;

        [Header("Drop")]
        [Tooltip("Tiếng 3D phát khi prefab được đặt xuống sàn. Để trống thì im lặng. Âm lượng theo Master × SFX trong Setting.")]
        public AudioClip DropItemSound;

        /// <summary>
        /// Base virtual method for item usage. 
        /// Let the item itself decide how it affects the user (Polymorphism).
        /// </summary>
        /// <param name="user">The GameObject using this item (usually the Player).</param>
        /// <returns>True if the item was successfully used, false otherwise.</returns>
        public virtual bool Use(GameObject user)
        {
            // Base items like raw crafting materials or loot do nothing when clicked
            Debug.Log($"[{DisplayName}] has no usable effect.");
            return false;
        }
    }
}
