using System;
using TER.Interaction;
using TER.Radar;
using TER.Story;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items
{
    public class ItemPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private ItemDefinition item;
        [SerializeField] private bool addToInventory = true;
        [SerializeField] private bool destroyOnPickup = true;
        [SerializeField] private SubtitleSequenceDefinition pickupSubtitle;

        [Header("Pickup Notification")]
        [Tooltip("Enable loot feed HUD notification (similar to coin pickup)")]
        [SerializeField] private bool showPickupNotification = true;
        [Tooltip("Amount of items acquired displayed in the UI")]
        [SerializeField] private int pickupAmount = 1;

        /// <summary>
        /// Static event fired whenever any item is picked up via ItemPickup.
        /// Parameters: (string key, int amount, Sprite icon, string displayName)
        /// Matches the signature expected by CurrencyPickupNotificationUI.
        /// </summary>
        public static event Action<string, int, Sprite, string> OnItemPickedUp;
        public static event Action<ItemDefinition, int> OnAnyItemPickedUp;

        public bool AddToInventory => addToInventory;

        public ItemDefinition Item
        {
            get => item;
            set
            {
                item = value;
                EnsureRadarPing();
            }
        }

        public string Prompt
        {
            get
            {
                if (item == null)
                    return "Nhặt";

                if (!addToInventory)
                    return $"Nhấn E — {item.DisplayName}";

                return $"Nhấn E — Nhặt {item.DisplayName}";
            }
        }

        private void Awake()
        {
            EnsureRadarPing();
        }

        public bool CanInteract(InteractionContext context)
        {
            return item != null && context != null && (!addToInventory || context.Inventory != null);
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            if (addToInventory)
            {
                TER.TDKHOA.Items.Inventory hotbar = context.Inventory as TER.TDKHOA.Items.Inventory;
                if (hotbar != null && hotbar.IsFull)
                {
                    if (context.Player != null)
                    {
                        var warningUi = context.Player.GetComponentInChildren<TER.TDKHOA.Items.InventoryWarningUI>(true);
                        warningUi?.ShowInventoryFullWarning();
                        var toolbarUi = context.Player.GetComponent<TER.TDKHOA.Items.InventoryToolbarUI>();
                        toolbarUi?.ShowTemporarily();
                    }
                    return;
                }

                TER.TDKHOA.Items.HeldItemController held =
                    context.Player.GetComponent<TER.TDKHOA.Items.HeldItemController>();
                held?.RegisterTemplate(this);

                if (hotbar != null)
                {
                    if (!hotbar.TryAdd(item))
                        return;
                }
                else
                {
                    context.Inventory.Add(item);
                }

                held?.PlayPickupAnimation();
            }

            PlayPickupSubtitle(context);

            if (item.Kind == ItemKind.Story && item.Story != null)
            {
                StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
                inspect?.Open(item.Story);
            }

            // Emit HUD notification using the shared notification feed
            if (showPickupNotification && item != null)
            {
                Sprite icon = item.Icon;
                string displayName = !string.IsNullOrEmpty(item.DisplayName) ? item.DisplayName : "Vật phẩm";

                OnItemPickedUp?.Invoke("Player_Coins", pickupAmount, icon, displayName);
                OnAnyItemPickedUp?.Invoke(item, pickupAmount);
            }

            if (destroyOnPickup)
            {
                NetworkObject no = GetComponent<NetworkObject>();
                if (no != null && no.IsSpawned)
                {
                    if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    {
                        no.Despawn(true);
                    }
                    else
                    {
                        gameObject.SetActive(false);
                    }
                }
                else
                {
                    Destroy(gameObject);
                }
            }
        }

        private void PlayPickupSubtitle(InteractionContext context)
        {
            SubtitleSequenceDefinition sequence = pickupSubtitle;
            if (sequence == null && item != null)
                sequence = item.PickupSubtitle;
            if (sequence != null)
                StoryFeedback.Play(context, sequence);
        }

        private void EnsureRadarPing()
        {
            bool showOnRadar = item != null && (item.ShowOnRadar || item.ImportantOnRadar);
            if (item == null || !showOnRadar || item.Id == RadarHoldGate.DefaultItemId)
            {
                RadarPing existing = GetComponent<RadarPing>();
                if (existing != null)
                    Destroy(existing);
                return;
            }

            RadarPing ping = GetComponent<RadarPing>();
            if (ping == null)
                ping = gameObject.AddComponent<RadarPing>();

            ping.Label = item.DisplayName;
            ping.PinWhenOffscreen = item.ImportantOnRadar;
            if (item.Kind == ItemKind.Key)
                ping.Category = RadarCategory.Key;
            else if (item.Kind == ItemKind.Story)
                ping.Category = RadarCategory.Story;
            else
                ping.Category = RadarCategory.Item;
        }
    }
}
