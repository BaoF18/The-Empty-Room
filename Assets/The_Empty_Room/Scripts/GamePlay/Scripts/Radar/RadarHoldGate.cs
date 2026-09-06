using TER.Items;
using UnityEngine;

namespace TER.Radar
{
    public static class RadarHoldGate
    {
        public const string DefaultItemId = "radar_device";

        public static bool IsHoldingRadar(string itemId = null)
        {
            string id = string.IsNullOrWhiteSpace(itemId) ? DefaultItemId : itemId;

            TER.TDKHOA.Items.Inventory hotbar =
                Object.FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();
            if (hotbar == null)
                return false;

            ItemDefinition selected = hotbar.SelectedItem;
            return selected != null && selected.Id == id;
        }
    }
}
