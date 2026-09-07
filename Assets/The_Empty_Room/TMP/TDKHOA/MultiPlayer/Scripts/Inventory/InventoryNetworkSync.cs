using System.Collections.Generic;
using Photon.Pun;
using TER.TDKHOA.Items;
using UnityEngine;

namespace TER.TDKHOA.Multiplayer
{
    [RequireComponent(
        typeof(Inventory),
        typeof(InventoryCatalog),
        typeof(PhotonView))]
    public class InventoryNetworkSync :
        MonoBehaviourPun,
        IPunObservable
    {
        private Inventory inventory;
        private InventoryCatalog catalog;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            catalog = GetComponent<InventoryCatalog>();
        }

        public void OnPhotonSerializeView(
            PhotonStream stream,
            PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                int count = Mathf.Min(
                    inventory.Items.Count,
                    Inventory.MaxItems);

                string[] ids = new string[count];

                for (int i = 0; i < count; i++)
                {
                    ids[i] = inventory.Items[i] != null
                        ? inventory.Items[i].Id
                        : string.Empty;
                }

                stream.SendNext(ids);
                stream.SendNext(inventory.SelectedSlot);
            }
            else
            {
                string[] ids =
                    (string[])stream.ReceiveNext();

                List<TER.Items.ItemDefinition> items =
                    new List<TER.Items.ItemDefinition>();

                for (int i = 0;
                     i < ids.Length &&
                     items.Count < Inventory.MaxItems;
                     i++)
                {
                    TER.Items.ItemDefinition item =
                        catalog.Find(ids[i]);

                    if (item != null)
                        items.Add(item);
                }

                inventory.ReplaceItems(items);
                inventory.SelectSlot(
                    (int)stream.ReceiveNext());
            }
        }
    }
}