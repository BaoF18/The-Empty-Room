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
                TER.TDKHOA.Items.HeldItemController held =
                    context.Player.GetComponent<TER.TDKHOA.Items.HeldItemController>();
                held?.RegisterTemplate(this);
                context.Inventory.Add(item);
                held?.PlayPickupAnimation();
            }

            PlayPickupSubtitle(context);

            if (item.Kind == ItemKind.Story && item.Story != null)
            {
                StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
                inspect?.Open(item.Story);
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
            if (item != null && item.Id == RadarHoldGate.DefaultItemId)
            {
                RadarPing existing = GetComponent<RadarPing>();
                if (existing != null)
                    Destroy(existing);
                return;
            }

            RadarPing ping = GetComponent<RadarPing>();
            if (ping == null)
                ping = gameObject.AddComponent<RadarPing>();

            if (item == null)
                return;

            ping.Label = item.DisplayName;
            if (item.Kind == ItemKind.Key)
                ping.Category = RadarCategory.Key;
            else if (item.Kind == ItemKind.Story)
                ping.Category = RadarCategory.Story;
            else
                ping.Category = RadarCategory.Item;
        }
    }
}
