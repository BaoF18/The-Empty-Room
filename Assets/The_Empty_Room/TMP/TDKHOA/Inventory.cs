using System;
using System.Collections.Generic;
using System.Text;
using ItemDefinition = TER.Items.ItemDefinition;
using UnityEngine;

namespace TER.TDKHOA.Items
{
    public class Inventory : TER.Items.Inventory
    {
        private const string DefaultStorageKey = "TER.TDKHOA.Inventory.V1";
        [SerializeField] private string storageKey = DefaultStorageKey;
        [SerializeField] private List<ItemDefinition> itemCatalog = new List<ItemDefinition>();
        private string lastSnapshot;

        public int SelectedSlot { get; private set; }
        public ItemDefinition SelectedItem => SelectedSlot >= 0 && SelectedSlot < Items.Count
            ? Items[SelectedSlot]
            : null;

        [Serializable]
        private class SaveData
        {
            public List<string> itemIds = new List<string>();
        }

        private void Awake()
        {
            SelectedSlot = 0;
            Load();
            lastSnapshot = CreateSnapshot();
        }

        public void SelectSlot(int index)
        {
            SelectedSlot = Mathf.Clamp(index, 0, 7);
        }

        private void LateUpdate()
        {
            string snapshot = CreateSnapshot();
            if (snapshot == lastSnapshot) return;
            Save();
            lastSnapshot = snapshot;
        }

        public void Save()
        {
            SaveData data = new SaveData();
            for (int i = 0; i < Items.Count; i++)
            {
                ItemDefinition item = Items[i];
                if (item != null && !string.IsNullOrWhiteSpace(item.Id)) data.itemIds.Add(item.Id);
            }
            PlayerPrefs.SetString(StorageKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        public void Load()
        {
            string json = PlayerPrefs.GetString(StorageKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json)) return;

            SaveData data;
            try { data = JsonUtility.FromJson<SaveData>(json); }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"Could not load TDKHOA inventory: {exception.Message}");
                return;
            }

            if (data?.itemIds == null) return;
            for (int i = 0; i < data.itemIds.Count; i++)
            {
                ItemDefinition definition = FindInCatalog(data.itemIds[i]);
                if (definition != null && !HasId(definition.Id)) Add(definition);
            }
            Debug.Log($"TDKHOA inventory loaded: {Items.Count} item(s)");
        }

        [ContextMenu("Clear Saved Inventory")]
        public void ClearSavedInventory()
        {
            PlayerPrefs.DeleteKey(StorageKey);
            PlayerPrefs.Save();
            Debug.Log("TDKHOA saved inventory cleared");
        }

        private ItemDefinition FindInCatalog(string id)
        {
            for (int i = 0; i < itemCatalog.Count; i++)
                if (itemCatalog[i] != null && itemCatalog[i].Id == id) return itemCatalog[i];
            Debug.LogWarning($"TDKHOA inventory item ID '{id}' is not in the catalog.");
            return null;
        }

        private string CreateSnapshot()
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < Items.Count; i++)
                if (Items[i] != null) builder.Append(Items[i].Id).Append('\n');
            return builder.ToString();
        }

        private string StorageKey => string.IsNullOrWhiteSpace(storageKey) ? DefaultStorageKey : storageKey;
    }
}
