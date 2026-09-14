using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TER.Player.Input; // Gọi hệ thống Input mới

using ItemDefinition = TER.Items.ItemDefinition;

namespace TER.TDKHOA.Items
{
    [RequireComponent(typeof(Inventory))]
    public class ItemDropController : MonoBehaviour
    {
        [Serializable]
        private class ItemDropMapping
        {
            public ItemDefinition item;
            public GameObject pickupPrefab;
        }

        [Header("Drop Position")]
        [SerializeField] private Transform dropPoint;
        [SerializeField] private float forwardDistance = 1.2f;

        [Header("Ground Placement")]
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float raycastStartHeight = 2f;
        [SerializeField] private float raycastDistance = 5f;
        [SerializeField] private float groundOffset = 0.05f;

        [Header("Item Prefabs")]
        [SerializeField] private List<ItemDropMapping> dropMappings = new List<ItemDropMapping>();

        private Inventory inventory;
        private InventoryToolbarUI toolbarUI;
        [Header("Drop Animation")]
        [SerializeField, Range(0f, 1f)] private float releaseNormalizedTime = 0.5f;
        private Animator animator;
        private HeldItemController heldItems;
        private Coroutine dropRoutine;

        private PlayerInputReader inputReader; // Khai báo máy đọc Input

        public bool IsDropping { get; private set; }
        public bool HasReleased { get; private set; }

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            toolbarUI = GetComponent<InventoryToolbarUI>();
            animator = GetComponentInChildren<Animator>();
            heldItems = GetComponent<HeldItemController>();

            // Tìm máy đọc Input trên nhân vật
            inputReader = GetComponentInParent<PlayerInputReader>();

            if (dropPoint == null)
            {
                Camera playerCamera = GetComponentInChildren<Camera>();
                if (playerCamera != null) dropPoint = playerCamera.transform;
            }
        }

        // Bật/tắt lắng nghe phím vứt đồ
        private void OnEnable()
        {
            if (inputReader != null) inputReader.OnDropPressed += BeginDrop;
        }

        private void OnDisable()
        {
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

        private void BeginDrop()
        {
            if (IsDropping || inventory.SelectedItem == null || (heldItems != null && heldItems.IsPickingUp))
                return;
            int layer = animator != null && animator.runtimeAnimatorController != null
                ? animator.GetLayerIndex("DropLayer") : -1;
            var movement = GetComponent<TER.Player.Core.PlayerMovementController>();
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
            dropRoutine = StartCoroutine(AnimateDrop(layer, state, inventory.SelectedItem));
        }

        private IEnumerator AnimateDrop(int layer, int state, ItemDefinition item)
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
            bool releaseAttempted = false;
            while (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash == state)
            {
                var info = animator.GetCurrentAnimatorStateInfo(layer);
                if (!releaseAttempted && info.normalizedTime >= releaseNormalizedTime)
                {
                    releaseAttempted = true;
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

        private bool DropSelectedItem()
        {
            ItemDefinition selectedItem = inventory.SelectedItem;
            if (selectedItem == null) return false;

            GameObject pickupPrefab = FindPickupPrefab(selectedItem);
            if (pickupPrefab == null) return false;

            Transform origin = dropPoint != null ? dropPoint : transform;

            if (!TryGetGroundPosition(origin, out Vector3 dropPosition)) return false;

            GameObject droppedObject = Instantiate(pickupPrefab, dropPosition, pickupPrefab.transform.rotation);
            if (droppedObject == null) return false;

            if (!inventory.RemoveSelectedItem(out ItemDefinition removedItem))
            {
                Destroy(droppedObject);
                return false;
            }

            if (toolbarUI != null) toolbarUI.ShowTemporarily();

            return true;
        }

        private GameObject FindPickupPrefab(ItemDefinition item)
        {
            if (item == null) return null;
            for (int i = 0; i < dropMappings.Count; i++)
            {
                ItemDropMapping mapping = dropMappings[i];
                if (mapping == null || mapping.item == null || mapping.pickupPrefab == null) continue;
                if (mapping.item.Id == item.Id) return mapping.pickupPrefab;
            }
            return null;
        }

        private bool TryGetGroundPosition(Transform origin, out Vector3 position)
        {
            Vector3 forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = transform.forward;

            Vector3 rayOrigin = transform.position + forward * forwardDistance + Vector3.up * raycastStartHeight;

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, raycastDistance, groundMask, QueryTriggerInteraction.Ignore))
            {
                position = hit.point + hit.normal * groundOffset;
                return true;
            }

            position = default;
            return false;
        }
    }
}