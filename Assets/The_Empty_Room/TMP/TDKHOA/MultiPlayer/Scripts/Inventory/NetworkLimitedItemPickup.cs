using Photon.Pun;

using TER.Interaction;
using TER.Story;
using UnityEngine;

using LocalInventory = TER.TDKHOA.Items.Inventory;
using PhotonPlayer = Photon.Realtime.Player;

namespace TER.TDKHOA.Multiplayer
{
    [RequireComponent(typeof(PhotonView))]
    public class NetworkLimitedItemPickup :
        TER.Items.ItemPickup,
        IInteractable
    {
        [SerializeField]
        private float maximumPickupDistance = 3f;

        private PhotonView pickupView;
        private bool collectionRequested;
        private bool claimed;

        private void Awake()
        {
            // ItemPickup does not inherit MonoBehaviourPun,
            // so retrieve PhotonView manually.
            pickupView = GetComponent<PhotonView>();
        }

        public new string Prompt
        {
            get
            {
                if (Item == null)
                    return "Pick up";

                return $"Press E - Pick up {Item.DisplayName}";
            }
        }

        public new bool CanInteract(
            InteractionContext context)
        {
            if (Item == null ||
                context == null ||
                context.Player == null ||
                collectionRequested)
            {
                return false;
            }

            LocalInventory inventory =
                context.Player.GetComponent<LocalInventory>();

            return inventory != null && !inventory.IsFull;
        }

        public new void Interact(
            InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            PhotonView playerView =
                context.Player.GetComponent<PhotonView>();

            // Only the client who owns this player may
            // request collection.
            if (playerView == null || !playerView.IsMine)
                return;

            collectionRequested = true;

            pickupView.RPC(
                nameof(RequestCollection),
                RpcTarget.MasterClient,
                PhotonNetwork.LocalPlayer.ActorNumber,
                playerView.ViewID);
        }

        [PunRPC]
        private void RequestCollection(
            int requestingActorNumber,
            int playerViewId)
        {
            if (!PhotonNetwork.IsMasterClient || claimed)
                return;

            PhotonView playerView =
                PhotonView.Find(playerViewId);

            // Confirm that the requesting actor owns the
            // supplied player object.
            if (playerView == null ||
                playerView.OwnerActorNr != requestingActorNumber)
            {
                RejectCollection(requestingActorNumber);
                return;
            }

            float distance = Vector3.Distance(
                playerView.transform.position,
                transform.position);

            if (distance > maximumPickupDistance)
            {
                RejectCollection(requestingActorNumber);
                return;
            }

            LocalInventory inventory =
                playerView.GetComponent<LocalInventory>();

            // The synchronized remote inventory allows the
            // master client to reject a full inventory.
            if (inventory == null || inventory.IsFull)
            {
                RejectCollection(requestingActorNumber);
                return;
            }

            PhotonPlayer requestingPlayer =
                PhotonNetwork.CurrentRoom.GetPlayer(
                    requestingActorNumber);

            if (requestingPlayer == null)
                return;

            // Prevent another client from collecting the same
            // pickup while this request is being processed.
            claimed = true;

            // Grant the item to only the requesting client.
            pickupView.RPC(
                nameof(GrantCollection),
                requestingPlayer,
                playerViewId);

            // The master validated the collection, but it may not control
            // an item that another player dropped. Ask the pickup's current
            // controller to perform the network destruction instead.
            PhotonPlayer destroyAuthority =
                pickupView.Controller ?? PhotonNetwork.MasterClient;

            pickupView.RPC(
                nameof(DestroyNetworkPickup),
                destroyAuthority);
        }

        private void RejectCollection(int actorNumber)
        {
            PhotonPlayer requestingPlayer =
                PhotonNetwork.CurrentRoom.GetPlayer(actorNumber);

            if (requestingPlayer == null)
                return;

            pickupView.RPC(
                nameof(ResetCollectionRequest),
                requestingPlayer);
        }

        [PunRPC]
        private void ResetCollectionRequest()
        {
            collectionRequested = false;
        }

        [PunRPC]
        private void DestroyNetworkPickup(
            PhotonMessageInfo messageInfo)
        {
            // Only a command issued by the master client is trusted.
            if (messageInfo.Sender == null ||
                !messageInfo.Sender.IsMasterClient)
            {
                return;
            }

            // PhotonNetwork.Destroy must run on the client currently
            // controlling this instantiated pickup.
            if (!pickupView.IsMine)
                return;

            PhotonNetwork.Destroy(gameObject);
        }

        [PunRPC]
        private void GrantCollection(int playerViewId)
        {
            PhotonView playerView =
                PhotonView.Find(playerViewId);

            if (playerView == null || !playerView.IsMine)
                return;

            LocalInventory inventory =
                playerView.GetComponent<LocalInventory>();

            if (inventory == null ||
                !inventory.TryAdd(Item))
            {
                Debug.LogWarning(
                    "Could not add the network pickup.",
                    this);

                return;
            }

            // Preserve the existing story-item behavior.
            if (Item.Kind == TER.Items.ItemKind.Story &&
                Item.Story != null)
            {
                StoryInspectUI inspect =
                    playerView.GetComponent<StoryInspectUI>();

                inspect?.Open(Item.Story);
            }

            TER.TDKHOA.Items.InventoryToolbarUI toolbar =
                playerView.GetComponent<
                    TER.TDKHOA.Items.InventoryToolbarUI>();

            toolbar?.ShowTemporarily();
        }
    }
}
