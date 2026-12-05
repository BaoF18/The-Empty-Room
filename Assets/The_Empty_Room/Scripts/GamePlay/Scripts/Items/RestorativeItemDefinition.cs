using UnityEngine;
using TER.Player.Systems;

namespace TER.Items
{
    [CreateAssetMenu(fileName = "NewRestorativeItem", menuName = "TER/Items/Restorative Item")]
    public class RestorativeItemDefinition : ItemDefinition
    {
        [Header("Restoration Stats")]
        public float healAmount = 0f;
        public float sanityAmount = 0f;
        [Tooltip("Kept for ScriptableObject compatibility; healing items now activate immediately on E.")]
        public float useDuration = 0f;

        public override bool Use(GameObject user)
        {
            if (user == null) return false;

            var consumer = user.GetComponent<PlayerItemConsumer>();
            if (consumer == null)
            {
                consumer = user.AddComponent<PlayerItemConsumer>();
            }

            // Singleplayer returns true immediately so Inventory removes the item;
            // Multiplayer returns false and removes the item once Server confirms via ConfirmHealItemOwnerRpc.
            return consumer != null && consumer.TryConsumeItem(this);
        }
    }
}