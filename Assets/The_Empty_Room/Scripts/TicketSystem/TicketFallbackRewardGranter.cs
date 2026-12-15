using TER.Interaction;
using TER.Items;
using TER.Player.Networking;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Grants a random combat item (Spear or one of the 3 Bomb types) when the backend gift key pool is exhausted.
    /// Adds directly to the 6-slot inventory if space is available, or safely drops the item in front of the player.
    /// </summary>
    public class TicketFallbackRewardGranter : MonoBehaviour
    {
        [Header("Fallback Reward Pool (Spear / 3 Bomb Types)")]
        [Tooltip("Assign Spear and Normal/Large/Super Bomb ItemDefinitions and their world pickup prefabs.")]
        [SerializeField] private FallbackRewardEntry[] rewardPool;

        [Header("World Drop Settings (When 6-Slot Inventory Is Full)")]
        [SerializeField] private float dropForwardOffset = 0.9f;
        [SerializeField] private float dropGroundClearance = 0.12f;
        [SerializeField] private float groundRaycastHeight = 1.5f;
        [SerializeField] private float groundRaycastDistance = 4.0f;
        [SerializeField] private LayerMask groundLayerMask = ~0;

        public FallbackRewardGrantResult GrantRandomFallbackReward(
            InteractionContext context,
            Vector3 fallbackDropOrigin)
        {
            if (!TrySelectRandomReward(out FallbackRewardEntry selectedEntry))
            {
                Debug.LogWarning("[TicketFallbackRewardGranter] Reward pool is empty or contains no valid entries.");
                return FallbackRewardGrantResult.None;
            }

            ItemDefinition rewardItem = ResolveItemDefinition(selectedEntry);
            string displayName = ResolveRewardDisplayName(rewardItem, selectedEntry.worldPickupPrefab);

            if (TryAddRewardToInventory(context, rewardItem, selectedEntry.worldPickupPrefab))
            {
                return new FallbackRewardGrantResult(
                    wasGranted: true,
                    wasAddedToInventory: true,
                    wasDroppedInWorld: false,
                    rewardItem: rewardItem,
                    displayName: displayName);
            }

            bool droppedInWorld = SpawnRewardPickupInWorld(context, rewardItem, selectedEntry.worldPickupPrefab, fallbackDropOrigin);
            return new FallbackRewardGrantResult(
                wasGranted: droppedInWorld,
                wasAddedToInventory: false,
                wasDroppedInWorld: droppedInWorld,
                rewardItem: rewardItem,
                displayName: displayName);
        }

        private bool TrySelectRandomReward(out FallbackRewardEntry selectedEntry)
        {
            selectedEntry = default;
            if (rewardPool == null || rewardPool.Length == 0)
                return false;

            int totalWeight = 0;
            for (int i = 0; i < rewardPool.Length; i++)
            {
                if (!rewardPool[i].IsValid)
                    continue;

                totalWeight += Mathf.Max(1, rewardPool[i].weight);
            }

            if (totalWeight <= 0)
                return false;

            int roll = Random.Range(0, totalWeight);
            int accumulatedWeight = 0;

            for (int i = 0; i < rewardPool.Length; i++)
            {
                if (!rewardPool[i].IsValid)
                    continue;

                accumulatedWeight += Mathf.Max(1, rewardPool[i].weight);
                if (roll < accumulatedWeight)
                {
                    selectedEntry = rewardPool[i];
                    return true;
                }
            }

            return false;
        }

        private bool TryAddRewardToInventory(
            InteractionContext context,
            ItemDefinition rewardItem,
            GameObject pickupPrefab)
        {
            if (context == null || context.Inventory == null || rewardItem == null)
                return false;

            RegisterHeldVisualTemplate(context.Player, pickupPrefab);

            TER.TDKHOA.Items.Inventory hotbarInventory = context.Inventory as TER.TDKHOA.Items.Inventory;
            if (hotbarInventory != null)
            {
                if (hotbarInventory.IsFull)
                    return false;

                if (!hotbarInventory.TryAdd(rewardItem))
                    return false;
            }
            else if (!context.Inventory.TryAdd(rewardItem))
            {
                return false;
            }

            NotifyPlayerOfInventoryGrant(context.Player);
            return true;
        }

        private bool SpawnRewardPickupInWorld(
            InteractionContext context,
            ItemDefinition rewardItem,
            GameObject pickupPrefab,
            Vector3 fallbackOrigin)
        {
            if (pickupPrefab == null)
            {
                Debug.LogWarning("[TicketFallbackRewardGranter] Cannot drop fallback reward: worldPickupPrefab is missing.");
                return false;
            }

            Vector3 dropPosition = CalculateSafeDropPosition(context != null ? context.Player : null, fallbackOrigin);
            Quaternion dropRotation = pickupPrefab.transform.rotation;

            PlayerNetworkSync networkSync = context != null && context.Player != null
                ? context.Player.GetComponent<PlayerNetworkSync>()
                : null;

            if (networkSync != null && networkSync.IsSpawned && rewardItem != null && !string.IsNullOrWhiteSpace(rewardItem.Id))
            {
                networkSync.RequestDropNetworkItem(rewardItem.Id, dropPosition, dropRotation);
                return true;
            }

            GameObject spawnedPickup = Instantiate(pickupPrefab, dropPosition, dropRotation);
            RegisterHeldVisualTemplate(context != null ? context.Player : null, spawnedPickup);
            return true;
        }

        private Vector3 CalculateSafeDropPosition(GameObject player, Vector3 fallbackOrigin)
        {
            Vector3 candidate = player != null
                ? player.transform.position + player.transform.forward * dropForwardOffset
                : fallbackOrigin;

            Vector3 rayOrigin = candidate + Vector3.up * groundRaycastHeight;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, groundRaycastDistance, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point + Vector3.up * dropGroundClearance;
            }

            return candidate + Vector3.up * dropGroundClearance;
        }

        private static ItemDefinition ResolveItemDefinition(FallbackRewardEntry entry)
        {
            if (entry.itemDefinition != null)
                return entry.itemDefinition;

            if (entry.worldPickupPrefab != null)
            {
                ItemPickup pickup = entry.worldPickupPrefab.GetComponent<ItemPickup>();
                if (pickup != null)
                    return pickup.Item;
            }

            return null;
        }

        private static string ResolveRewardDisplayName(ItemDefinition item, GameObject prefab)
        {
            if (item != null && !string.IsNullOrWhiteSpace(item.DisplayName))
                return item.DisplayName;

            return prefab != null ? prefab.name : "Supply Item";
        }

        private static void RegisterHeldVisualTemplate(GameObject player, GameObject pickupSource)
        {
            if (player == null || pickupSource == null)
                return;

            ItemPickup pickup = pickupSource.GetComponent<ItemPickup>();
            if (pickup == null)
                return;

            TER.TDKHOA.Items.HeldItemController heldController =
                player.GetComponent<TER.TDKHOA.Items.HeldItemController>();
            heldController?.RegisterTemplate(pickup);
        }

        private static void NotifyPlayerOfInventoryGrant(GameObject player)
        {
            if (player == null)
                return;

            TER.TDKHOA.Items.HeldItemController heldController =
                player.GetComponent<TER.TDKHOA.Items.HeldItemController>();
            heldController?.PlayPickupAnimation();

            TER.TDKHOA.Items.InventoryToolbarUI toolbarUi =
                player.GetComponent<TER.TDKHOA.Items.InventoryToolbarUI>();
            toolbarUi?.ShowTemporarily();
        }
    }
}
