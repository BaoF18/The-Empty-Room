using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

using ItemDefinition = TER.Items.ItemDefinition;

namespace TER.TDKHOA.Items
{
    [RequireComponent(typeof(Inventory))]
    public class ItemDropController : MonoBehaviour
    {
        /// <summary>
        /// Connects an inventory item definition to the
        /// pickup prefab that should appear on the floor.
        /// </summary>
        [Serializable]
        private class ItemDropMapping
        {
            [Tooltip("The item stored in the inventory.")]
            public ItemDefinition item;

            [Tooltip(
                "The pickup prefab spawned when this item is dropped.")]
            public GameObject pickupPrefab;
        }

        [Header("Drop Position")]

        [Tooltip(
            "Optional drop origin. Usually a transform near the camera.")]
        [SerializeField]
        private Transform dropPoint;

        [Tooltip(
            "How far in front of the player the item appears.")]
        [SerializeField]
        private float forwardDistance = 1.2f;

        [Header("Ground Placement")]

        [Tooltip("Layers that dropped items can land on.")]
        [SerializeField]
        private LayerMask groundMask = ~0;

        [Tooltip("Height above the player used to start the downward raycast.")]
        [SerializeField]
        private float raycastStartHeight = 2f;

        [Tooltip("Maximum distance searched below the raycast origin.")]
        [SerializeField]
        private float raycastDistance = 5f;

        [Tooltip("Small offset that prevents the pickup from clipping into the floor.")]
        [SerializeField]
        private float groundOffset = 0.05f;

        [Header("Item Prefabs")]

        [Tooltip(
            "Maps each ItemDefinition to its pickup prefab.")]
        [SerializeField]
        private List<ItemDropMapping> dropMappings =
            new List<ItemDropMapping>();

        private Inventory inventory;
        private InventoryToolbarUI toolbarUI;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            toolbarUI = GetComponent<InventoryToolbarUI>();

            // If no drop point was assigned, use the player camera.
            if (dropPoint == null)
            {
                Camera playerCamera =
                    GetComponentInChildren<Camera>();

                if (playerCamera != null)
                    dropPoint = playerCamera.transform;
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            // Drop the selected item when G is pressed.
            if (keyboard.gKey.wasPressedThisFrame)
                DropSelectedItem();
        }

        private void DropSelectedItem()
        {
            ItemDefinition selectedItem =
                inventory.SelectedItem;

            // Do nothing when the selected slot is empty.
            if (selectedItem == null)
                return;

            GameObject pickupPrefab =
                FindPickupPrefab(selectedItem);

            // Never remove an item when its prefab
            // cannot be found.
            if (pickupPrefab == null)
            {
                Debug.LogWarning(
                    $"No drop prefab is configured for " +
                    $"item '{selectedItem.Id}'.",
                    this);

                return;
            }

            Transform origin =
                dropPoint != null
                    ? dropPoint
                    : transform;

            if (!TryGetGroundPosition(origin, out Vector3 dropPosition))
            {
                Debug.LogWarning(
                    "Could not find ground in front of the player.",
                    this);
                return;
            }

            // Spawn the pickup before removing the inventory
            // item. This prevents item loss when configuration
            // is missing.
            GameObject droppedObject = Instantiate(
                pickupPrefab,
                dropPosition,
                pickupPrefab.transform.rotation);

            if (droppedObject == null)
                return;

            // Only remove the item after spawning succeeded.
            if (!inventory.RemoveSelectedItem(
                out ItemDefinition removedItem))
            {
                // Inventory removal failed, so remove the
                // accidentally spawned pickup.
                Destroy(droppedObject);
                return;
            }

            // Reveal the inventory UI after dropping.
            if (toolbarUI != null)
                toolbarUI.ShowTemporarily();

            Debug.Log(
                $"Dropped item: {removedItem.DisplayName}",
                this);
        }

        private GameObject FindPickupPrefab(
            ItemDefinition item)
        {
            if (item == null)
                return null;

            for (int i = 0; i < dropMappings.Count; i++)
            {
                ItemDropMapping mapping =
                    dropMappings[i];

                if (mapping == null ||
                    mapping.item == null ||
                    mapping.pickupPrefab == null)
                {
                    continue;
                }

                // Compare IDs so equivalent item-definition
                // references still resolve correctly.
                if (mapping.item.Id == item.Id)
                    return mapping.pickupPrefab;
            }

            return null;
        }

        private bool TryGetGroundPosition(
            Transform origin,
            out Vector3 position)
        {
            Vector3 forward = Vector3.ProjectOnPlane(
                origin.forward,
                Vector3.up).normalized;

            if (forward.sqrMagnitude < 0.001f)
                forward = transform.forward;

            Vector3 rayOrigin =
                transform.position +
                forward * forwardDistance +
                Vector3.up * raycastStartHeight;

            if (Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                raycastDistance,
                groundMask,
                QueryTriggerInteraction.Ignore))
            {
                position = hit.point + hit.normal * groundOffset;
                return true;
            }

            position = default;
            return false;
        }
    }
}
