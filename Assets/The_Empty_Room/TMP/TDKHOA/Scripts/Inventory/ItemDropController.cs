using System;
using System.Collections;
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
        private TER.Player.Networking.PlayerNetworkSync netSync;
        public bool IsDropping { get; private set; }
        public bool HasReleased { get; private set; }

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            toolbarUI = GetComponent<InventoryToolbarUI>();
            animator = GetComponentInChildren<Animator>();
            heldItems = GetComponent<HeldItemController>();
            netSync = GetComponent<TER.Player.Networking.PlayerNetworkSync>();

            // If no drop point was assigned, use the player camera.
            if (dropPoint == null)
            {
                Camera playerCamera =
                    GetComponentInChildren<Camera>();

                if (playerCamera != null)
                    dropPoint = playerCamera.transform;
            }

            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();

            if (GetComponent<ItemThrowController>() == null)
                gameObject.AddComponent<ItemThrowController>();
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
            if (IsDropping || inventory.SelectedItem == null || (heldItems != null && heldItems.IsPickingUp))
                return;

            GetComponent<ItemThrowController>()?.CancelCharge();
            int layer = animator != null && animator.runtimeAnimatorController != null
                ? animator.GetLayerIndex("DropLayer") : -1;
            var coreMovement = GetComponent<TER.Player.Core.PlayerMovementController>();
            bool crouching = coreMovement != null && coreMovement.IsCrouching;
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
            if (netSync != null && netSync.IsSpawned)
            {
                netSync.NotifyStartDropAnimation(crouching);
            }

            dropRoutine = StartCoroutine(AnimateDrop(layer, state, inventory.SelectedItem));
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

            // Server-authoritative drop path for registered NetworkObject prefabs in Multiplayer:
            // Avoids creating local unspawned NetworkObject ghosts on clients.
            bool isNetworked = netSync != null && netSync.IsSpawned;
            if (isNetworked && TER.Player.Networking.PlayerNetworkSync.IsRegisteredNetworkPrefab(pickupPrefab))
            {
                if (!inventory.RemoveSelectedItem(out ItemDefinition removedNetItem))
                    return false;

                netSync.RequestDropNetworkItem(removedNetItem.Id, dropPosition, pickupPrefab.transform.rotation);

                if (toolbarUI != null)
                    toolbarUI.ShowTemporarily();

                Debug.Log($"Requested network drop for item: {removedNetItem.DisplayName}", this);
                return true;
            }

            // Spawn the pickup before removing the inventory
            // item. This prevents item loss when configuration
            // is missing.
            GameObject droppedObject = Instantiate(
                pickupPrefab,
                dropPosition,
                pickupPrefab.transform.rotation);

            if (droppedObject == null) return false;

            // Only remove the item after spawning succeeded.
            if (!inventory.RemoveSelectedItem(
                out ItemDefinition removedItem))
            {
                // Inventory removal failed, so remove the
                // accidentally spawned pickup.
                Destroy(droppedObject);
                return false;
            }

            PlayDropItemSound(removedItem, dropPosition);

            if (isNetworked)
            {
                netSync.NotifyItemDropped(removedItem.Id, dropPosition, pickupPrefab.transform.rotation);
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

            // Auto-discover fallback from registered NetworkPrefabs so new prefab items work without manual list duplication.
            if (TER.Player.Networking.PlayerNetworkSync.TryFindRegisteredItemPrefabById(item.Id, out _, out GameObject netPrefab))
                return netPrefab;

            if (item is TER.Items.BombItemDefinition bombDef && bombDef.bombPrefab != null)
                return bombDef.bombPrefab;

            return null;
        }

        // >>> THÊM HÀM NÀY ĐỂ HELDITEMCONTROLLER LẤY MẪU 3D TỰ ĐỘNG <<<
        public GameObject GetPickupPrefabById(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId)) return null;

            for (int i = 0; i < dropMappings.Count; i++)
            {
                ItemDropMapping mapping = dropMappings[i];
                if (mapping != null && mapping.item != null && mapping.pickupPrefab != null && mapping.item.Id == itemId)
                    return mapping.pickupPrefab;
            }

            if (TER.Player.Networking.PlayerNetworkSync.TryFindRegisteredItemPrefabById(itemId, out _, out GameObject netPrefab))
                return netPrefab;

            return null;
        }

        public LayerMask GroundMask => groundMask;

        public Transform AimPoint => dropPoint != null ? dropPoint : transform;

        public GameObject GetDropPrefab(ItemDefinition item)
        {
            return FindPickupPrefab(item);
        }

        public bool TryResolveDrop(string itemId, out ItemDefinition item, out GameObject prefab)
        {
            item = null;
            prefab = null;
            if (string.IsNullOrWhiteSpace(itemId))
                return false;

            for (int i = 0; i < dropMappings.Count; i++)
            {
                ItemDropMapping mapping = dropMappings[i];
                if (mapping == null || mapping.item == null || mapping.pickupPrefab == null)
                    continue;
                if (mapping.item.Id != itemId)
                    continue;

                item = mapping.item;
                prefab = mapping.pickupPrefab;
                return true;
            }

            if (TER.Player.Networking.PlayerNetworkSync.TryFindRegisteredItemPrefabById(itemId, out item, out prefab))
                return true;

            return false;
        }

        private static void PlayDropItemSound(ItemDefinition item, Vector3 position)
        {
            if (item == null || item.DropItemSound == null || AudioManager.Instance == null)
                return;

            AudioManager.Instance.PlaySFX_3D(item.DropItemSound, position, 1f, AudioType.SFX);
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

        // --- 2 HÀM PHỤ DÀNH RIÊNG CHO ĐỒNG BỘ MẠNG ---
        public void PlayRemoteDropAnimation(bool crouching)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            int layer = animator.GetLayerIndex("DropLayer");
            int state = Animator.StringToHash(crouching ? "DropLayer.DropItem_Crouching" : "DropLayer.DropItem_StandUp");
            if (layer < 0 || !animator.HasState(layer, state)) return;

            if (dropRoutine != null) StopCoroutine(dropRoutine);
            dropRoutine = StartCoroutine(AnimateRemoteDropRoutine(layer, state));
        }

        private IEnumerator AnimateRemoteDropRoutine(int layer, int state)
        {
            IsDropping = true;
            HasReleased = false;
            animator.SetLayerWeight(layer, 1f);
            animator.CrossFadeInFixedTime(state, 0.1f, layer, 0f);
            float deadline = Time.unscaledTime + 1f;
            while (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash != state)
            {
                if (Time.unscaledTime >= deadline) { FinishDrop(layer); yield break; }
                yield return null;
            }
            while (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash == state)
            {
                var info = animator.GetCurrentAnimatorStateInfo(layer);
                if (!HasReleased && info.normalizedTime >= releaseNormalizedTime) HasReleased = true;
                if (info.normalizedTime >= 1f && !animator.IsInTransition(layer)) break;
                yield return null;
            }
            FinishDrop(layer);
        }

        public void SpawnRemoteDroppedItem(string itemId, Vector3 dropPosition, Quaternion dropRotation)
        {
            for (int i = 0; i < dropMappings.Count; i++)
            {
                var m = dropMappings[i];
                if (m != null && m.item != null && m.pickupPrefab != null && m.item.Id == itemId)
                {
                    GameObject obj = Instantiate(m.pickupPrefab, dropPosition, dropRotation);
                    if (obj == null)
                        return;

                    PlayDropItemSound(m.item, dropPosition);
                    if (heldItems != null)
                    {
                        var pickup = obj.GetComponent<TER.Items.ItemPickup>();
                        if (pickup != null) heldItems.RegisterTemplate(pickup);
                    }
                    return;
                }
            }
        }
    }
}
