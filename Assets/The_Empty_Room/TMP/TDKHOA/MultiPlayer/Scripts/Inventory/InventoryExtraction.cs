using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

using ItemDefinition = TER.Items.ItemDefinition;
using ItemPickup = TER.Items.ItemPickup;
using LocalInventory = TER.TDKHOA.Items.Inventory;

namespace TER.TDKHOA.Multiplayer
{
    [RequireComponent(
        typeof(LocalInventory),
        typeof(PhotonView))]
    public class InventoryExtraction : MonoBehaviourPun
    {
        [Serializable]
        private class ItemPrefabMapping
        {
            public ItemDefinition item;
            public string prefabName = string.Empty;
        }

        [SerializeField]
        private List<ItemPrefabMapping> itemPrefabMappings =
            new List<ItemPrefabMapping>();

        private readonly Dictionary<string, string>
            prefabNamesByItemId =
                new Dictionary<string, string>();

        private LocalInventory inventory;

        private void Awake()
        {
            inventory = GetComponent<LocalInventory>();
            BuildPrefabNameLookup();
        }

        public List<string> GetAllItemPrefabNames()
        {
            List<string> names =
                new List<string>(inventory.Items.Count);

            for (int i = 0;
                 i < inventory.Items.Count;
                 i++)
            {
                ItemDefinition item = inventory.Items[i];

                if (item == null)
                    continue;

                if (prefabNamesByItemId.TryGetValue(
                    item.Id,
                    out string prefabName))
                {
                    names.Add(prefabName);
                }
                else
                {
                    Debug.LogError(
                        $"No prefab name is configured for " +
                        $"inventory item '{item.Id}'.",
                        this);
                }
            }

            return names;
        }

        public void ClearInventory()
        {
            inventory.ClearInventory();
        }

        [PunRPC]
        public void RpcRequestInventoryExtraction()
        {
            List<string> myItems =
                GetAllItemPrefabNames();

            ClearInventory();

            photonView.RPC(
                "RpcReceiveItems",
                RpcTarget.MasterClient,
                (object)myItems.ToArray());
        }

        private void BuildPrefabNameLookup()
        {
            prefabNamesByItemId.Clear();

            for (int i = 0;
                 i < itemPrefabMappings.Count;
                 i++)
            {
                ItemPrefabMapping mapping = 
                    itemPrefabMappings[i];

                if (mapping.item == null ||
                    string.IsNullOrWhiteSpace(mapping.item.Id) ||
                    string.IsNullOrWhiteSpace(mapping.prefabName))
                {
                    continue;
                }

                prefabNamesByItemId[mapping.item.Id] =
                    mapping.prefabName;
            }

            ItemPickup[] pickups =
                FindObjectsByType<ItemPickup>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);

            for (int i = 0; i < pickups.Length; i++)
            {
                ItemPickup pickup = pickups[i];

                if (pickup.Item == null ||
                    prefabNamesByItemId.ContainsKey(
                        pickup.Item.Id))
                {
                    continue;
                }

                prefabNamesByItemId[pickup.Item.Id] =
                    pickup.gameObject.name
                        .Replace("(Clone)", string.Empty)
                        .TrimEnd();
            }
        }
    }
}