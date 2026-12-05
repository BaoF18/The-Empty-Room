using System.Collections.Generic;
using TER.Player.Input;
using UnityEngine;
using ItemDefinition = TER.Items.ItemDefinition;

namespace TER.TDKHOA.Items
{
    public class Inventory : TER.Items.Inventory
    {
        public const int MaxItems = 6;

        public int SelectedSlot { get; private set; }
        public ItemDefinition SelectedItem => SelectedSlot >= 0 && SelectedSlot < Items.Count
            ? Items[SelectedSlot]
            : null;
        public bool IsFull => Items.Count >= MaxItems;
        public int RemainingSlots =>
            Mathf.Max(0, MaxItems - Items.Count);

        private PlayerInputReader inputReader;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnSlotSelected += HandleSlotKeyPressed;
                inputReader.OnUseItemPressed += UseSelectedItem;
            }
            OnItemAdded += HandleItemAdded;
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnSlotSelected -= HandleSlotKeyPressed;
                inputReader.OnUseItemPressed -= UseSelectedItem;
            }
            OnItemAdded -= HandleItemAdded;
        }

        private void HandleItemAdded(ItemDefinition item)
        {
            // Tự động cầm lên tay nếu người chơi đang trống tay (SelectedSlot == -1)
            if (SelectedSlot == -1 && Items.Count > 0)
            {
                SelectSlot(Items.Count - 1);
            }
        }

        private void HandleSlotKeyPressed(int index)
        {
            var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && survival.IsCompletelyDead)
                return;

            if (SelectedSlot == index)
            {
                SelectSlot(-1); 
            }
            else
            {
                SelectSlot(index);
            }
        }

        public override bool CanAdd(ItemDefinition item)
        {
            return base.CanAdd(item) && !IsFull;
        }

        public override bool TryAdd(ItemDefinition item)
        {
            return base.TryAdd(item);
        }
        public void SelectSlot(int index)
        {
            if (index == -1)
            {
                SelectedSlot = -1;
            }
            else
            {
                SelectedSlot = Mathf.Clamp(index, 0, MaxItems - 1);
            }
        }
        public void ClearInventory()
        {
            while (Items.Count > 0)
                Remove(Items[Items.Count - 1]);

            SelectedSlot = -1;
        }

        public void ReplaceItems(IEnumerable<ItemDefinition> newItems)
        {
            ClearInventory();
            if (newItems == null) return;

            foreach(ItemDefinition item in newItems)
            {
                if (IsFull) break;

                TryAdd(item);
            }
            ValidateSelectedSlot();
        }

        private void ValidateSelectedSlot()
        {
            if (SelectedSlot == -1) return;
            SelectedSlot = Mathf.Clamp(SelectedSlot, 0, MaxItems - 1);
        }
        /// <summary>
        /// Polymorphism
        /// </summary>
        public void UseSelectedItem()
        {
            if (TER.Player.Core.PlayerInteractionLock.IsBusy)
                return;

            var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            ItemDefinition itemToUse = SelectedItem;
            if (itemToUse == null) return;

            // Dùng chính GameObject đang gắn Inventory thay vì FindGameObjectWithTag (tránh dùng nhầm lên Host trong Multiplayer)
            GameObject player = this.gameObject;

            // 2. Use the item on the player
            bool wasUsed = itemToUse.Use(player);

            // 3. Delete the item from inventory if it was used successfully
            if (wasUsed && itemToUse.ConsumedOnUse)
            {
                RemoveSelectedItem(out _);
            }
        }


        public bool RemoveSelectedItem(
    out ItemDefinition removedItem)
        {
            // Remember the selected item before removing it.
            removedItem = SelectedItem;

            // The selected slot is empty.
            if (removedItem == null)
                return false;

            // Remove() is inherited from TER.Items.Inventory.
            if (!Remove(removedItem))
            {
                removedItem = null;
                return false;
            }

            // Keep the selected slot within the remaining items.
            // If the inventory is empty, return to slot zero.
            if (Items.Count == 0)
            {
                SelectedSlot = -1;
            }
            else
            {
                SelectedSlot = Mathf.Clamp(
                    SelectedSlot,
                    0,
                    Items.Count - 1);
            }

            return true;
        }
    }
}
