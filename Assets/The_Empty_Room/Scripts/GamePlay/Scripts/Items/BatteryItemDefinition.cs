using TER.Flashlight;
using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Vật phẩm Pin (GDD Mục 5.5 - Battery): Hồi 100% pin thiết bị (Đèn pin / Radar).
    /// </summary>
    [CreateAssetMenu(fileName = "NewBatteryItem", menuName = "TER/Items/Battery Item")]
    public class BatteryItemDefinition : ItemDefinition
    {
        public override bool Use(GameObject user)
        {
            if (user == null)
                return false;

            bool recharged = false;

            FlashlightController flashlight = user.GetComponent<FlashlightController>();
            if (flashlight != null)
            {
                flashlight.FillCharge();
                recharged = true;
            }

            RadarSystem radar = user.GetComponent<RadarSystem>();
            if (radar != null)
            {
                radar.FillCharge();
                recharged = true;
            }

            return recharged;
        }
    }
}

