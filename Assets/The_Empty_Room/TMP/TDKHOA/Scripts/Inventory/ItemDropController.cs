using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Photon.Pun;

using ItemDefinition = TER.Items.ItemDefinition;

namespace TER.TDKHOA.Items
{
    [RequireComponent(typeof(Inventory))]
    public class ItemDropController : MonoBehaviourPun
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

            [Tooltip("The pickup prefab spawned when this item is dropped.")]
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

        [Tooltip("Maps each ItemDefinition to its pickup prefab.")]
        [SerializeField]
        private List<ItemDropMapping> dropMappings = new List<ItemDropMapping>();

        private Inventory inventory;
        private InventoryToolbarUI toolbarUI;

        [Header("Drop Animation")]
        [SerializeField, Range(0f, 1f)] private float releaseNormalizedTime = 0.5f;
        private Animator animator;
        private HeldItemController heldItems;
        private Coroutine dropRoutine;

        private TER.Player.Input.PlayerInputReader inputReader;

        public bool IsDropping { get; private set; }
        public bool HasReleased { get; private set; }

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            toolbarUI = GetComponent<InventoryToolbarUI>();
            animator = GetComponentInChildren<Animator>();
            heldItems = GetComponent<HeldItemController>();

            // If no drop point was assigned, use the player camera.
            if (dropPoint == null)
            {
                Camera playerCamera =
                    GetComponentInChildren<Camera>();

                if (playerCamera != null)
                    dropPoint = playerCamera.transform;
            }

            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
        }

        private void OnEnable()
        {
            if (inputReader != null) inputReader.OnDropPressed += BeginDrop;
        }

        private void OnDisable()
        {
            // Nhớ gọi lại code cũ của hàm OnDisable
            if (inputReader != null) inputReader.OnDropPressed -= BeginDrop;

            if (dropRoutine != null) StopCoroutine(dropRoutine);
            dropRoutine = null;
            IsDropping = false;
            HasReleased = false;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                int layer = animator.GetLayerIndex("DropLayer");
                if (layer >= 0) animator.SetLayerWeight(layer, 0f);
            }
        }

        /*
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            // Drop the selected item when G is pressed.
            if (keyboard.gKey.wasPressedThisFrame)
                BeginDrop();
        }
        */

        private void BeginDrop()
        {
            if (photonView != null && PhotonNetwork.InRoom && !photonView.IsMine) return;

            if (IsDropping || inventory.SelectedItem == null || (heldItems != null && heldItems.IsPickingUp))
                return;
            int layer = animator != null && animator.runtimeAnimatorController != null
                ? animator.GetLayerIndex("DropLayer") : -1;
            var movement = GetComponent<TER.TDKHOA.Gameplay.Modified_PlayerMovementController>();
            bool crouching = movement != null && movement.IsCrouching;
            int state = Animator.StringToHash(crouching
                ? "DropLayer.DropItem_Crouching" : "DropLayer.DropItem_StandUp");
            if (layer < 0 || !animator.HasState(layer, state))
            {
                Debug.LogWarning("Drop requires DropLayer with DropItem_StandUp and DropItem_Crouching states.", this);
                return;
            }
            if (FindPickupPrefab(inventory.SelectedItem) == null)
            {
                Debug.LogWarning($"No drop prefab is configured for item '{inventory.SelectedItem.Id}'.", this);
                return;
            }

            if (photonView != null && PhotonNetwork.InRoom)
            {
                photonView.RPC(nameof(RPC_PlayDropAnimationVisuals), RpcTarget.Others, state);
            }
            dropRoutine = StartCoroutine(AnimateDrop(layer, state, inventory.SelectedItem));
        }

        [PunRPC]
        private void RPC_PlayDropAnimationVisuals(int stateHash)
        {
            int layer = animator != null ? animator.GetLayerIndex("DropLayer") : -1;
            if (layer >= 0)
            {
                animator.SetLayerWeight(layer, 1f);
                animator.CrossFadeInFixedTime(stateHash, 0.1f, layer, 0f);

                StartCoroutine(ResetDropLayerVisuals(layer));
            }
        }

        private IEnumerator ResetDropLayerVisuals(int layer)
        {
            yield return new WaitForSeconds(1.5f);
            animator.SetLayerWeight(layer, 0f);
        }

        private IEnumerator AnimateDrop(int layer, int state, ItemDefinition item)
        {
            IsDropping = true;
            HasReleased = false;
            animator.SetLayerWeight(layer, 1f);
            animator.CrossFadeInFixedTime(state, 0.1f, layer, 0f);
            float deadline = Time.unscaledTime + 1f;
            // Wait until the destination state becomes current before reading its time.
            while (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash != state)
            {
                if (Time.unscaledTime >= deadline) { FinishDrop(layer); yield break; }
                yield return null;
            }
            bool releaseAttempted = false;
            while (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash == state)
            {
                var info = animator.GetCurrentAnimatorStateInfo(layer);
                if (!releaseAttempted && info.normalizedTime >= releaseNormalizedTime)
                {
                    releaseAttempted = true;
                    // A slot change must never cause a different item to be dropped.
                    if (inventory.SelectedItem != item) { FinishDrop(layer); yield break; }
                    HasReleased = DropSelectedItem();
                }
                if (info.normalizedTime >= 1f && !animator.IsInTransition(layer))
                    break;
                yield return null;
            }
            FinishDrop(layer);
        }

        private void FinishDrop(int layer)
        {
            animator.SetLayerWeight(layer, 0f);
            IsDropping = false;
            HasReleased = false;
            dropRoutine = null;
        }

        /*
        private void OnDisable()
        {
            if (dropRoutine != null) StopCoroutine(dropRoutine);
            dropRoutine = null;
            IsDropping = false;
            HasReleased = false;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                int layer = animator.GetLayerIndex("DropLayer");
                if (layer >= 0) animator.SetLayerWeight(layer, 0f);
            }
        }*/

        private bool DropSelectedItem()
        {
            ItemDefinition selectedItem =
                inventory.SelectedItem;

            // Do nothing when the selected slot is empty.
            if (selectedItem == null)
                return false;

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

                return false;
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
                return false;
            }

            // Spawn the pickup before removing the inventory
            // item. This prevents item loss when configuration
            // is missing.
            /*GameObject droppedObject = Instantiate(
                pickupPrefab,
                dropPosition,
                pickupPrefab.transform.rotation);*/

            GameObject droppedObject;

            if (PhotonNetwork.InRoom)
            {
                droppedObject = PhotonNetwork.Instantiate(pickupPrefab.name, dropPosition, pickupPrefab.transform.rotation);
            }
            else
            {
                droppedObject = Instantiate(pickupPrefab, dropPosition, pickupPrefab.transform.rotation);
            }

            if (droppedObject == null) return false;

            // Only remove the item after spawning succeeded.
            if (!inventory.RemoveSelectedItem(
                out ItemDefinition removedItem))
            {
                // Inventory removal failed, so remove the
                // accidentally spawned pickup.
                //Destroy(droppedObject);

                if (PhotonNetwork.InRoom) PhotonNetwork.Destroy(droppedObject);
                else Destroy(droppedObject);
                return false;
            }

            // Reveal the inventory UI after dropping.
            if (toolbarUI != null)
                toolbarUI.ShowTemporarily();

            Debug.Log(
                $"Dropped item: {removedItem.DisplayName}",
                this);
            return true;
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
