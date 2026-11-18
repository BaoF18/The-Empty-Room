using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Items
{
    public class Inventory : MonoBehaviour
    {
        private readonly List<ItemDefinition> items = new List<ItemDefinition>();

        public IReadOnlyList<ItemDefinition> Items => items;
        public event Action<ItemDefinition> OnItemAdded;
        public static event Action<Inventory, ItemDefinition> OnItemAddedGlobal;

        public void Add(ItemDefinition item)
        {
            if (item == null)
                return;

            items.Add(item);
            Debug.Log($"Inventory + {item.DisplayName}");
            OnItemAdded?.Invoke(item);
            OnItemAddedGlobal?.Invoke(this, item);
        }

        public bool Has(ItemDefinition item)
        {
            return item != null && items.Contains(item);
        }

        public bool HasId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return false;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].Id == id)
                    return true;
            }

            return false;
        }

        public bool Remove(ItemDefinition item)
        {
            if (item == null)
                return false;

            return items.Remove(item);
        }
    }
}
