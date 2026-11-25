using System;
using TER.TDKHOA.Items;
using Unity.Netcode;
using UnityEngine;

namespace TER.Radar
{
    public enum RadarScreen
    {
        Menu,
        Distance,
        Map
    }

    /// <summary>
    /// Màn radar đang chọn, nằm trên player nên không mất khi máy trên tay bị tắt lúc nhặt hoặc thả.
    /// </summary>
    public sealed class RadarScreenState : MonoBehaviour
    {
        public RadarScreen Current { get; private set; } = RadarScreen.Menu;

        public event Action<RadarScreen> Changed;

        public bool TrySelect(RadarScreen screen)
        {
            if (!IsLocalHolder())
                return false;

            HeldItemController held = GetComponent<HeldItemController>();
            string requiredId = held != null && !string.IsNullOrWhiteSpace(held.RadarItemId)
                ? held.RadarItemId
                : "R1";

            Inventory inventory = GetComponent<Inventory>();
            TER.Items.ItemDefinition selected = inventory != null ? inventory.SelectedItem : null;
            if (selected == null || selected.Id != requiredId)
                return false;

            Current = screen;
            Changed?.Invoke(Current);
            return true;
        }

        private bool IsLocalHolder()
        {
            NetworkObject netObj = GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
                return netObj.IsOwner;

            return true;
        }
    }
}
