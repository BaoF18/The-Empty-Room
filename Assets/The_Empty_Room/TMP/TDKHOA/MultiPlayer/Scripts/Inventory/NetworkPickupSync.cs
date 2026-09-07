using System.Collections.Generic;
using Photon.Pun;
using TER.Items;
using UnityEngine;

namespace TER.TDKHOA.Multiplayer
{
    [RequireComponent(typeof(PhotonView))]
    public class NetworkPickupSync : MonoBehaviourPun
    {
        private readonly HashSet<string> known = new HashSet<string>();

        private void Start()
        {
            if (!photonView.IsMine) return;
            foreach (ItemPickup pickup in FindObjectsByType<ItemPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                known.Add(GetKey(pickup.transform));
        }

        private void LateUpdate()
        {
            if (!photonView.IsMine || !PhotonNetwork.InRoom) return;
            List<string> removed = null;
            foreach (string key in known)
                if (FindPickup(key) == null) (removed ??= new List<string>()).Add(key);
            if (removed == null) return;
            foreach (string key in removed)
            {
                known.Remove(key);
                photonView.RPC(nameof(RemovePickup), RpcTarget.OthersBuffered, key);
            }
        }

        [PunRPC]
        private void RemovePickup(string key)
        {
            ItemPickup pickup = FindPickup(key);
            if (pickup != null) Destroy(pickup.gameObject);
        }

        private static ItemPickup FindPickup(string key)
        {
            foreach (ItemPickup pickup in FindObjectsByType<ItemPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (GetKey(pickup.transform) == key) return pickup;
            return null;
        }

        private static string GetKey(Transform target)
        {
            string key = target.GetSiblingIndex().ToString();
            for (Transform current = target.parent; current != null; current = current.parent)
                key = current.GetSiblingIndex() + "/" + key;
            return target.gameObject.scene.buildIndex + ":" + key;
        }
    }
}
