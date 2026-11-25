using TER.Items;
using Unity.Netcode;
using UnityEngine;

namespace TER.Radar
{
    public static class RadarHoldGate
    {
        public const string DefaultItemId = "radar_device";

        public static bool IsHoldingRadar(Component context, string itemId = null)
        {
            if (context == null || !IsLocalHolder(context))
                return false;

            string id = string.IsNullOrWhiteSpace(itemId) ? DefaultItemId : itemId;
            TER.TDKHOA.Items.Inventory hotbar =
                context.GetComponentInParent<TER.TDKHOA.Items.Inventory>();
            if (hotbar == null)
                return false;

            ItemDefinition selected = hotbar.SelectedItem;
            return selected != null && selected.Id == id;
        }

        private static bool IsLocalHolder(Component context)
        {
            NetworkObject netObj = context.GetComponentInParent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
                return netObj.IsOwner;

            return context.GetComponentInParent<TER.TDKHOA.Items.Inventory>() != null;
        }
    }
}
