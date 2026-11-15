using TER.Player.Core;
using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Vật phẩm Tăng tốc (GDD Mục 5.5 - Speed Boost): Tăng tốc độ di chuyển trong 15 giây.
    /// </summary>
    [CreateAssetMenu(fileName = "NewSpeedBoostItem", menuName = "TER/Items/Speed Boost Item")]
    public class SpeedBoostItemDefinition : ItemDefinition
    {
        [Header("Speed Boost Settings (GDD 5.5)")]
        public float speedMultiplier = 1.5f;
        public float durationSeconds = 15f;

        public override bool Use(GameObject user)
        {
            if (user == null)
                return false;

            PlayerMovementController movement = user.GetComponent<PlayerMovementController>();
            if (movement == null)
                return false;

            movement.ApplySpeedBoost(speedMultiplier, durationSeconds);
            return true;
        }
    }
}

