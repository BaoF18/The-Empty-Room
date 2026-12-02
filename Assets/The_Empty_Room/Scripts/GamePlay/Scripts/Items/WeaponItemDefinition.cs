using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Extends ItemDefinition for items designed for combat (e.g., Bats, Tasers).
    /// Inherits base properties like DisplayName and Icon, adding combat-specific stats.
    /// </summary>
    [CreateAssetMenu(fileName = "NewWeaponItem", menuName = "TER/Items/Weapon Item")]
    public class WeaponItemDefinition : ItemDefinition
    {
        [Header("Combat Stats")]
        [Tooltip("Amount of health to deduct. Set to 0 if it's a stun-only weapon (e.g., Flashbang).")]
        public float damageAmount = 25f;

        [Tooltip("Duration in seconds the target remains stunned. Set to 0 for raw damage weapons.")]
        public float stunDuration = 3f;

        [Header("Audio & VFX")]
        [Tooltip("Sound effect played upon successful physical impact with a valid target.")]
        public AudioClip impactSound;

        [Tooltip("VFX prefab spawned when this thrown weapon disappears on impact.")]
        public GameObject disappearVfxPrefab;

        [Tooltip("Seconds before the spawned disappear VFX instance is destroyed.")]
        [Min(0.1f)]
        public float disappearVfxLifetime = 3f;

        private void OnEnable()
        {
            // Automatically assign the correct Kind from Kiet's enum mapping
            Kind = ItemKind.ItemAttack;
        }

        public override bool Use(GameObject user)
        {
            // Typically, melee combat relies on Animation Events and Hitboxes (DamageDealer),
            // not directly from clicking "Use" in the inventory. 
            // However, this can be extended for throwables or ranged weapons.
            Debug.Log($"[{DisplayName}] is equipped and ready for combat.");
            return true;
        }
    }
}