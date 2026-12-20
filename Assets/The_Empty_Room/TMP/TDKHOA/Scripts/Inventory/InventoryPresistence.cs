using System;
using System.Collections.Generic;
using System.Text;
using TER.TDKHOA.Items;
using UnityEngine;
using ItemDefinition = TER.Items.ItemDefinition;

[RequireComponent(
    typeof(Inventory),
    typeof(InventoryCatalog))]
public class InventoryPresistence : MonoBehaviour
{
    private const string DefaultStorageKey =
        "TER.TDKHOA.Inventory.V1";

    [SerializeField]
    private string storageKey = DefaultStorageKey;

    private Inventory inventory;
    private InventoryCatalog catalog;
    private string lastSnapshot;

    [Serializable]
    private class SaveData
    {
        public List<string> itemIds = new List<string>();
    }

    private string StorageKey => TER.SaveSystem.SaveAccountScope.ScopedPrefsKey(
        string.IsNullOrWhiteSpace(storageKey)
            ? DefaultStorageKey
            : storageKey);

    private void Awake()
    {
        inventory = GetComponent<Inventory>();
        catalog = GetComponent<InventoryCatalog>();
    }
    private void Start()
    {
        Load();
        lastSnapshot = CreateSnapshot();
    }

    private void LateUpdate()
    {
        string snapshot = CreateSnapshot();

        if (snapshot == lastSnapshot)
            return;

        Save();
        lastSnapshot = snapshot;
    }
    public void Save()
    {
        SaveData data = new SaveData();

        int count = Mathf.Min(
            inventory.Items.Count,
            Inventory.MaxItems);

        for (int i = 0; i < count; i++)
        {
            ItemDefinition item = inventory.Items[i];

            if (item != null &&
                !string.IsNullOrWhiteSpace(item.Id))
            {
                data.itemIds.Add(item.Id);
            }
        }

        PlayerPrefs.SetString(
            StorageKey,
            JsonUtility.ToJson(data));

        PlayerPrefs.Save();
        lastSnapshot = CreateSnapshot();
    }

    public void Load()
    {
        string json = PlayerPrefs.GetString(
            StorageKey,
            string.Empty);

        if (string.IsNullOrWhiteSpace(json))
            return;

        SaveData data;

        try
        {
            data = JsonUtility.FromJson<SaveData>(json);
        }
        catch (ArgumentException exception)
        {
            Debug.LogWarning(
                $"Could not load TDKHOA inventory: " +
                exception.Message,
                this);

            return;
        }

        if (data?.itemIds == null)
            return;

        inventory.ClearInventory();

        for (int i = 0;
             i < data.itemIds.Count && !inventory.IsFull;
             i++)
        {
            ItemDefinition definition =
                catalog.Find(data.itemIds[i]);

            if (definition != null &&
                !inventory.HasId(definition.Id))
            {
                inventory.TryAdd(definition);
            }
        }

        lastSnapshot = CreateSnapshot();

        Debug.Log(
            $"TDKHOA inventory loaded: " +
            $"{inventory.Items.Count} item(s)",
            this);
    }

    [ContextMenu("Clear Saved Inventory")]
    public void ClearSavedInventory()
    {
        PlayerPrefs.DeleteKey(StorageKey);
        PlayerPrefs.Save();

        inventory.ClearInventory();
        lastSnapshot = CreateSnapshot();

        Debug.Log(
            "TDKHOA saved inventory cleared",
            this);
    }

    private string CreateSnapshot()
    {
        StringBuilder builder = new StringBuilder();

        int count = Mathf.Min(
            inventory.Items.Count,
            Inventory.MaxItems);

        builder
            .Append(inventory.SelectedSlot)
            .Append('|');

        for (int i = 0; i < count; i++)
        {
            builder
                .Append(
                    inventory.Items[i] != null
                        ? inventory.Items[i].Id
                        : string.Empty)
                .Append('|');
        }

        return builder.ToString();
    }
}
