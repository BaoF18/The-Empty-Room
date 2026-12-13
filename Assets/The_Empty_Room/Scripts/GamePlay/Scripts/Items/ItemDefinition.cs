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

        [Header("Hold Settings (Auto-Calculated)")]
        [Tooltip("Basic holding style. Leave as Auto to infer from the item's mesh size.")]
        public ItemHoldStyle HoldStyle = ItemHoldStyle.Auto;
        [Range(0f, 1f)]
        [Tooltip("Perceived item weight (0 = very light, 1 = heavy). Drives sway, inertia, bobbing, and equip speed.")]
        public float HoldWeight = 0.3f;
        [Tooltip("Logical front axis of the 3D model when no manual RightHandGrip is present on the prefab.")]
        public ItemForwardAxis ForwardAxis = ItemForwardAxis.PlusZ;

        [Header("Hold Profile (Optional Override)")]
        [Tooltip("Optional manual procedural holding profile. Leave empty to auto-calculate from mesh bounds and Hold Settings.")]
        public ItemHoldProfile HoldProfile;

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
