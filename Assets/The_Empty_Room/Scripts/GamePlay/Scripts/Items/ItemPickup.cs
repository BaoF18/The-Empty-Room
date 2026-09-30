using TER.Interaction;
using TER.Radar;
using TER.Story;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime; 
using ExitGames.Client.Photon;

namespace TER.Items
{
    public class ItemPickup : MonoBehaviourPun, IInteractable, IOnEventCallback
    {
        [SerializeField] private ItemDefinition item;
        [SerializeField] private bool addToInventory = true;
        [SerializeField] private bool destroyOnPickup = true;
        [SerializeField] private SubtitleSequenceDefinition pickupSubtitle;

        private const byte DESTROY_ITEM_EVENT_CODE = 199;

        public ItemDefinition Item
        {
            get => item;
            set
            {
                item = value;
                EnsureRadarPing();
            }
        }

        public string Prompt
        {
            get
            {
                if (item == null)
                    return "Nhặt";

                if (!addToInventory)
                    return $"Nhấn E — {item.DisplayName}";

                return $"Nhấn E — Nhặt {item.DisplayName}";
            }
        }

        private void Awake()
        {
            EnsureRadarPing();
        }

        private void OnEnable() { PhotonNetwork.AddCallbackTarget(this); }
        private void OnDisable() { PhotonNetwork.RemoveCallbackTarget(this); }

        public bool CanInteract(InteractionContext context)
        {
            return item != null && context != null && (!addToInventory || context.Inventory != null);
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            if (addToInventory)
            {
                TER.TDKHOA.Items.HeldItemController held =
                    context.Player.GetComponent<TER.TDKHOA.Items.HeldItemController>();
                held?.RegisterTemplate(this);
                context.Inventory.Add(item);
                held?.PlayPickupAnimation();
            }

            PlayPickupSubtitle(context);

            if (item.Kind == ItemKind.Story && item.Story != null)
            {
                StoryInspectUI inspect = context.Player.GetComponent<StoryInspectUI>();
                inspect?.Open(item.Story);
            }
            /*
            if (destroyOnPickup)
                Destroy(gameObject);*/

            if (destroyOnPickup)
            {
                if (PhotonNetwork.InRoom)
                {
                    // LOẠI 1: HÀNG CÓ MẠNG (Đồ do người chơi vứt ra có ViewID)
                    if (photonView != null && photonView.ViewID != 0)
                    {
                        // Gửi thư hỏa tốc nhờ Chủ Phòng (MasterClient) giáng búa xóa tận gốc trên Server
                        photonView.RPC(nameof(RPC_MasterDestroyItem), RpcTarget.MasterClient);

                        // Ẩn tạm thời ở máy mình để không bị bấm nhặt 2 lần trong lúc chờ Server ping về
                        gameObject.SetActive(false);
                    }
                    else
                    {
                        // LOẠI 2: HÀNG MAP GEN (Bị mất ID mạng = 0)
                        // Phát thanh cho TẤT CẢ các máy (kể cả máy mình): "Xóa ngay món đồ có ID này ở tọa độ này!"
                        object[] data = new object[] { transform.position, item.Id };
                        PhotonNetwork.RaiseEvent(DESTROY_ITEM_EVENT_CODE, data, new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
                    }
                }
                else
                {
                    // LOẠI 3: CHƠI SINGLEPLAYER (Không có mạng)
                    Destroy(gameObject);
                }
            }
        }


        [PunRPC]
        private void RPC_MasterDestroyItem()
        {
            if (PhotonNetwork.IsMasterClient)
            {
                PhotonNetwork.Destroy(gameObject);
            }
        }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent.Code == 199)
            {
                object[] data = (object[])photonEvent.CustomData;
                Vector3 targetPos = (Vector3)data[0];
                string targetId = (string)data[1];

                if (item != null && item.Id == targetId && Vector3.Distance(transform.position, targetPos) < 0.2f)
                {
                    Destroy(gameObject);
                }
            }
        }
        private void PlayPickupSubtitle(InteractionContext context)
        {
            SubtitleSequenceDefinition sequence = pickupSubtitle;
            if (sequence == null && item != null)
                sequence = item.PickupSubtitle;
            if (sequence != null)
                StoryFeedback.Play(context, sequence);
        }

        private void EnsureRadarPing()
        {
            if (item != null && item.Id == RadarHoldGate.DefaultItemId)
            {
                RadarPing existing = GetComponent<RadarPing>();
                if (existing != null)
                    Destroy(existing);
                return;
            }

            RadarPing ping = GetComponent<RadarPing>();
            if (ping == null)
                ping = gameObject.AddComponent<RadarPing>();

            if (item == null)
                return;

            ping.Label = item.DisplayName;
            if (item.Kind == ItemKind.Key)
                ping.Category = RadarCategory.Key;
            else if (item.Kind == ItemKind.Story)
                ping.Category = RadarCategory.Story;
            else
                ping.Category = RadarCategory.Item;
        }
    }
}
