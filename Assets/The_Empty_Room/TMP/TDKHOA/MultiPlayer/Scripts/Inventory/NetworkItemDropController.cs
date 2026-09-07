using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;

using ItemDefinition = TER.Items.ItemDefinition;
using LocalInventory = TER.TDKHOA.Items.Inventory;

namespace TER.TDKHOA.Multiplayer
{
    [RequireComponent(
        typeof(LocalInventory),
        typeof(PhotonView))]
    public class NetworkItemDropController : MonoBehaviourPun
    {
        [Serializable]
        private class ItemDropMapping
        {
            [Tooltip("The item stored in the inventory.")]
            public ItemDefinition item;

            [Tooltip(
                "Path inside a Resources folder, without extension.")]
            public string photonPrefabPath;
        }

        [Header("Drop Position")]

        [SerializeField]
        private Transform dropPoint;

        [SerializeField]
        private float forwardDistance = 1.2f;

        [Header("Ground Placement")]

        [SerializeField]
        private LayerMask groundMask = ~0;

        [SerializeField]
        private float raycastStartHeight = 2f;

        [SerializeField]
        private float raycastDistance = 5f;

        [SerializeField]
        private float groundOffset = 0.05f;

        [Header("Photon Pickup Prefabs")]

        [SerializeField]
        private List<ItemDropMapping> dropMappings =
            new List<ItemDropMapping>();

        private LocalInventory inventory;
        private TER.TDKHOA.Items.InventoryToolbarUI toolbarUI;

        private void Awake()
        {
            inventory = GetComponent<LocalInventory>();

            toolbarUI =
                GetComponent<
                    TER.TDKHOA.Items.InventoryToolbarUI>();

            // Only the owning client should read input.
            if (!photonView.IsMine)
            {
                enabled = false;
                return;
            }

            // Use the local player camera when no custom
            // drop point was assigned.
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

            if (keyboard.gKey.wasPressedThisFrame)
                DropSelectedItem();
        }

        private void DropSelectedItem()
        {
            ItemDefinition selectedItem =
                inventory.SelectedItem;

            if (selectedItem == null)
                return;

            string prefabPath =
                FindPhotonPrefabPath(selectedItem);

            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                Debug.LogWarning(
                    $"No Photon drop prefab is configured " +
                    $"for item '{selectedItem.Id}'.",
                    this);

                return;
            }

            Transform origin =
                dropPoint != null
                    ? dropPoint
                    : transform;

            if (!TryGetGroundPosition(origin, out Vector3 position))
            {
                Debug.LogWarning(
                    "Could not find ground in front of the player.",
                    this);
                return;
            }

            GameObject droppedObject;

            try
            {
                // Photon creates the pickup on every client.
                droppedObject = PhotonNetwork.Instantiate(
                    prefabPath,
                    position,
                    Quaternion.identity);
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    $"Could not spawn '{prefabPath}': " +
                    exception.Message,
                    this);

                return;
            }

            // Do not remove the inventory item unless
            // Photon successfully created the pickup.
            if (droppedObject == null)
                return;

            if (!inventory.RemoveSelectedItem(
                out ItemDefinition removedItem))
            {
                PhotonNetwork.Destroy(droppedObject);
                return;
            }

            toolbarUI?.ShowTemporarily();

            Debug.Log(
                $"Dropped network item: " +
                $"{removedItem.DisplayName}",
                this);
        }

        private string FindPhotonPrefabPath(
            ItemDefinition item)
        {
            for (int i = 0; i < dropMappings.Count; i++)
            {
                ItemDropMapping mapping =
                    dropMappings[i];

                if (mapping == null ||
                    mapping.item == null)
                {
                    continue;
                }

                if (mapping.item.Id == item.Id)
                    return mapping.photonPrefabPath;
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
