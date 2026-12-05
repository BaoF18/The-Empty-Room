using System;
using System.Collections.Generic;
using UnityEngine;
using TER.Items;
using TER.Interaction;

namespace TER.TDKHOA.PangeaTrade
{
    [Serializable]
    public class TradeItemSlot
    {
        [Tooltip("Tên gợi nhớ cho ô (Ví dụ: Túi cứu thương, Pin đèn...)")]
        public string slotName = "Món đồ";

        [Tooltip("Mô hình 3D của vật phẩm đang đặt trên bàn")]
        public GameObject visualModel;

        [Tooltip("(Tùy chọn) File ScriptableObject của phần thưởng. Nếu để trống, script sẽ tự động tìm ItemPickup trên visualModel!")]
        public ItemDefinition rewardData;

        /// <summary>
        /// Lấy ItemDefinition: ưu tiên rewardData gán sẵn, nếu không thì tự trích xuất từ ItemPickup trên visualModel.
        /// </summary>
        public ItemDefinition ResolveReward()
        {
            if (rewardData != null) return rewardData;

            if (visualModel != null)
            {
                var pickup = visualModel.GetComponent<ItemPickup>();
                if (pickup == null)
                    pickup = visualModel.GetComponentInChildren<ItemPickup>(true);
                if (pickup != null)
                    return pickup.Item;
            }

            return null;
        }

        public string GetDisplayName(string fallback)
        {
            var def = ResolveReward();
            if (def != null && !string.IsNullOrEmpty(def.DisplayName))
                return def.DisplayName;
            return !string.IsNullOrEmpty(slotName) ? slotName : fallback;
        }

        public void SetVisualActive(bool active)
        {
            if (visualModel != null)
                visualModel.SetActive(active);
        }
    }

    /// <summary>
    /// Gắn vào GameObject TradingDesk trong Scene.
    /// Quản lý vị trí đứng của NPC Pangea, 3 vật phẩm thương nhân trên bàn và các cylinder chắn bảo vệ.
    /// </summary>
    public class TradingDesk : MonoBehaviour
    {
        [Header("NPC Stand / Seat Point")]
        [Tooltip("Điểm Pangea đứng tiếp khách (nếu để trống, script sẽ tự động tính vị trí đứng BÊN TRÁI chiếc bàn).")]
        [SerializeField] private Transform npcStandPoint;
        [Tooltip("Khoảng cách lệch sang bên trái bàn khi không gán StandPoint (mét)")]
        [SerializeField] private float leftOffset = 1.8f;

        [Header("Danh Sách 3 Vật Phẩm Trên Mặt Bàn")]
        [Tooltip("Chỉ cần kéo 3 mô hình trên bàn vào. Nếu mô hình có ItemPickup, script sẽ tự động nhận phần thưởng!")]
        [SerializeField] private TradeItemSlot[] tradeItems = new TradeItemSlot[3];

        [Header("Glass Barriers / Cylinders Block")]
        [Tooltip("3 ống trụ chắn bảo vệ 3 vật phẩm trên bàn. Nếu để trống, script sẽ tự tìm các GameObject có tên Glass_Barrier dưới TradingDesk.")]
        [SerializeField] private GameObject[] glassBarriers;

        public bool HasStandPoint => true;
        public Vector3 StandPosition => npcStandPoint != null ? npcStandPoint.position : transform.position - (transform.right * leftOffset);
        public Quaternion StandRotation => npcStandPoint != null ? npcStandPoint.rotation : transform.rotation;

        public static TradingDesk Instance { get; private set; }
        public static event Action<TradingDesk> OnTradingDeskSpawned;

        public bool IsRewardUnlocked { get; private set; } = false;
        private Action onRewardClaimedCallback;

        private void Awake()
        {
            Instance = this;
            OnTradingDeskSpawned?.Invoke(this);

            InitializeBarriers();
            InitializeSlots();

            // Mặc định lúc đầu, các cylinder luôn bật và toàn bộ Collider/ItemPickup của 3 món bị TẮT hoàn toàn
            SetAllBarriersActive(true);
            SetItemCollidersAndPickupsEnabled(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            // Đảm bảo chạy lại lúc Start để ghi đè các thiết lập khởi tạo của các prefab con
            SetAllBarriersActive(true);
            SetItemCollidersAndPickupsEnabled(false);
        }

        private void InitializeBarriers()
        {
            var list = new List<GameObject>();
            if (glassBarriers != null)
            {
                foreach (var b in glassBarriers)
                {
                    if (b != null && !list.Contains(b)) list.Add(b);
                }
            }

            // Tự động tìm thêm tất cả các Cylinder / Barrier / Glass_Barrier dưới TradingDesk
            foreach (Transform t in transform.GetComponentsInChildren<Transform>(true))
            {
                if (t != transform && (t.name.Contains("Glass_Barrier") || t.name.Contains("Cylinder") || t.name.Contains("Barrier")))
                {
                    if (!list.Contains(t.gameObject))
                    {
                        list.Add(t.gameObject);
                    }
                }
            }
            glassBarriers = list.ToArray();

            // Gắn component GlassBarrierBlocker lên từng Barrier để chặn PlayerInteractor raycast xuyên qua
            foreach (var barrier in glassBarriers)
            {
                if (barrier != null)
                {
                    var blocker = barrier.GetComponent<GlassBarrierBlocker>();
                    if (blocker == null)
                    {
                        barrier.AddComponent<GlassBarrierBlocker>();
                    }
                }
            }
        }

        private void InitializeSlots()
        {
            if (tradeItems == null || tradeItems.Length != 3)
            {
                tradeItems = new TradeItemSlot[3];
            }

            for (int i = 0; i < 3; i++)
            {
                if (tradeItems[i] == null)
                    tradeItems[i] = new TradeItemSlot();

                Transform slotTransform = FindSlotTransform(i + 1);
                if (slotTransform != null)
                {
                    if (tradeItems[i].visualModel == null)
                    {
                        foreach (Transform child in slotTransform)
                        {
                            if (!IsBarrierObject(child))
                            {
                                tradeItems[i].visualModel = child.gameObject;
                                break;
                            }
                        }
                    }

                    if (tradeItems[i].visualModel != null)
                    {
                        // Lấy ItemDefinition từ ItemPickup có sẵn (nếu rewardData đang trống)
                        var pickups = tradeItems[i].visualModel.GetComponentsInChildren<ItemPickup>(true);
                        foreach (var p in pickups)
                        {
                            if (tradeItems[i].rewardData == null && p.Item != null)
                            {
                                tradeItems[i].rewardData = p.Item;
                            }
                            // Gỡ bỏ ItemPickup gốc trên vật phẩm ở runtime để tránh bị nhặt tự do ngoài luồng
                            Destroy(p);
                        }
                    }

                    // Quét toàn bộ slot để dọn sạch ItemPickup gốc còn sót
                    foreach (var p in slotTransform.GetComponentsInChildren<ItemPickup>(true))
                    {
                        if (tradeItems[i].rewardData == null && p.Item != null)
                        {
                            tradeItems[i].rewardData = p.Item;
                        }
                        Destroy(p);
                    }
                }
            }
        }

        private Transform FindSlotTransform(int slotIndex)
        {
            string targetName = $"ItemSlot_{slotIndex}";
            foreach (Transform t in transform.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == targetName || t.name.EndsWith(targetName))
                    return t;
            }
            return null;
        }

        private bool IsBarrierObject(Transform t)
        {
            if (t == null) return false;
            string n = t.name;
            return n.Contains("Glass_Barrier") || n.Contains("Cylinder") || n.Contains("Barrier");
        }

        public void SetAllBarriersActive(bool active)
        {
            if (glassBarriers == null) return;
            foreach (var barrier in glassBarriers)
            {
                if (barrier != null)
                    barrier.SetActive(active);
            }
        }

        /// <summary>
        /// Bật/Tắt Collider và tính năng nhặt đồ trên cả 3 vật phẩm trên bàn.
        /// Khi cylinder đóng -> TẮT toàn bộ Collider/ItemPickup để người chơi không thể nhặt xuyên qua lồng kính!
        /// Khi cylinder mở -> BẬT Collider/ItemPickup để người chơi có thể tương tác nhặt đồ.
        /// </summary>
        public void SetItemCollidersAndPickupsEnabled(bool enabled)
        {
            // 1. Quét trực tiếp các slot ItemSlot_1, 2, 3
            for (int i = 0; i < 3; i++)
            {
                Transform slotTransform = FindSlotTransform(i + 1);
                if (slotTransform != null)
                {
                    foreach (Transform child in slotTransform)
                    {
                        if (IsBarrierObject(child)) continue;

                        foreach (var col in child.GetComponentsInChildren<Collider>(true))
                        {
                            col.enabled = enabled;
                        }

                        foreach (var pickup in child.GetComponentsInChildren<ItemPickup>(true))
                        {
                            pickup.enabled = enabled;
                        }

                        foreach (var dp in child.GetComponentsInChildren<DeskItemPickup>(true))
                        {
                            dp.enabled = enabled;
                        }
                    }
                }
            }

            // 2. Quét qua tradeItems đã gán
            if (tradeItems != null)
            {
                foreach (var slot in tradeItems)
                {
                    if (slot == null || slot.visualModel == null) continue;

                    foreach (var col in slot.visualModel.GetComponentsInChildren<Collider>(true))
                    {
                        col.enabled = enabled;
                    }

                    foreach (var pickup in slot.visualModel.GetComponentsInChildren<ItemPickup>(true))
                    {
                        pickup.enabled = enabled;
                    }

                    foreach (var dp in slot.visualModel.GetComponentsInChildren<DeskItemPickup>(true))
                    {
                        dp.enabled = enabled;
                    }
                }
            }
        }

        /// <summary>
        /// Mở khóa bàn khi thắng minigame: Tắt 3 cylinder để người chơi tự lại bàn nhặt 1 món.
        /// </summary>
        public void UnlockDeskForReward(Action onClaimed)
        {
            IsRewardUnlocked = true;
            onRewardClaimedCallback = onClaimed;

            // 1. Tắt tất cả các cylinder chắn
            SetAllBarriersActive(false);

            // 2. Bật Collider và kích hoạt tính năng tương tác nhặt đồ cho cả 3 món trên bàn
            SetItemCollidersAndPickupsEnabled(true);
            SetupDeskPickups();
        }

        private void SetupDeskPickups()
        {
            for (int i = 0; i < 3; i++)
            {
                int slotIndex = i;
                Transform slotTransform = FindSlotTransform(slotIndex + 1);
                GameObject targetObj = null;

                if (slotTransform != null)
                {
                    foreach (Transform child in slotTransform)
                    {
                        if (!IsBarrierObject(child))
                        {
                            targetObj = child.gameObject;
                            break;
                        }
                    }
                }

                if (targetObj == null && tradeItems != null && slotIndex < tradeItems.Length && tradeItems[slotIndex] != null)
                {
                    targetObj = tradeItems[slotIndex].visualModel;
                }

                if (targetObj != null)
                {
                    ItemDefinition def = (tradeItems != null && slotIndex < tradeItems.Length && tradeItems[slotIndex] != null)
                        ? tradeItems[slotIndex].ResolveReward()
                        : null;
                    string dName = (tradeItems != null && slotIndex < tradeItems.Length && tradeItems[slotIndex] != null)
                        ? tradeItems[slotIndex].GetDisplayName($"Vật phẩm {slotIndex + 1}")
                        : $"Vật phẩm {slotIndex + 1}";

                    var pickup = targetObj.GetComponent<DeskItemPickup>();
                    if (pickup == null)
                    {
                        pickup = targetObj.AddComponent<DeskItemPickup>();
                    }
                    pickup.enabled = true;
                    pickup.Initialize(this, slotIndex, def, dName);

                    // Bật tất cả collider trên targetObj
                    foreach (var col in targetObj.GetComponentsInChildren<Collider>(true))
                    {
                        col.enabled = true;
                    }
                }
            }
        }

        public void OnPlayerClaimedItem(int claimedSlotIndex)
        {
            if (!IsRewardUnlocked) return;
            IsRewardUnlocked = false;

            Debug.Log($"<color=#33FF33>[TradingDesk]</color> Người chơi đã nhặt vật phẩm slot #{claimedSlotIndex} -> Lập tức đóng lại tất cả cylinder và khóa vĩnh viễn 2 món còn lại!");

            // 1. Kích hoạt lại cylinder cho các ô còn lại để block chúng!
            SetAllBarriersActive(true);

            // 2. Tắt toàn bộ Collider và tính năng nhặt trên các món còn lại để không bao giờ nhặt thêm được món thứ 2
            SetItemCollidersAndPickupsEnabled(false);

            // 3. Xóa component DeskItemPickup trên các món còn lại
            for (int i = 0; i < 3; i++)
            {
                Transform slotTransform = FindSlotTransform(i + 1);
                if (slotTransform != null)
                {
                    foreach (var dp in slotTransform.GetComponentsInChildren<DeskItemPickup>(true))
                    {
                        Destroy(dp);
                    }
                    foreach (var ip in slotTransform.GetComponentsInChildren<ItemPickup>(true))
                    {
                        ip.enabled = false;
                    }
                }
            }

            if (tradeItems != null)
            {
                for (int i = 0; i < tradeItems.Length; i++)
                {
                    if (tradeItems[i] != null && tradeItems[i].visualModel != null)
                    {
                        var p = tradeItems[i].visualModel.GetComponent<DeskItemPickup>();
                        if (p != null) Destroy(p);
                    }
                }
            }

            onRewardClaimedCallback?.Invoke();
            onRewardClaimedCallback = null;
        }

        public ItemDefinition GetReward(int index)
        {
            if (tradeItems != null && index >= 0 && index < tradeItems.Length && tradeItems[index] != null)
                return tradeItems[index].ResolveReward();
            return null;
        }

        public string GetRewardDisplayName(int index, string fallbackName)
        {
            if (tradeItems != null && index >= 0 && index < tradeItems.Length && tradeItems[index] != null)
                return tradeItems[index].GetDisplayName(fallbackName);
            return fallbackName;
        }

        public ItemDefinition ClaimReward(int index)
        {
            if (tradeItems == null || index < 0 || index >= tradeItems.Length) return null;

            var slot = tradeItems[index];
            if (slot == null) return null;

            slot.SetVisualActive(false);
            return slot.ResolveReward();
        }

        public void ResetAllVisuals()
        {
            if (tradeItems == null) return;
            foreach (var slot in tradeItems)
            {
                slot?.SetVisualActive(true);
            }
            SetAllBarriersActive(true);
            SetItemCollidersAndPickupsEnabled(false);
        }

        private void OnDrawGizmosSelected()
        {
            if (npcStandPoint != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(npcStandPoint.position, 0.3f);
                Gizmos.DrawRay(npcStandPoint.position, npcStandPoint.forward * 0.8f);
            }
        }
    }

    /// <summary>
    /// Component gắn động vào vật phẩm trên bàn khi mở khóa thưởng để người chơi bấm E nhặt trực tiếp.
    /// </summary>
    public class DeskItemPickup : MonoBehaviour, IInteractable
    {
        private TradingDesk desk;
        private int slotIndex;
        private ItemDefinition itemDef;
        private string displayName;
        private bool isClaimed = false;

        public void Initialize(TradingDesk desk, int slotIndex, ItemDefinition itemDef, string displayName)
        {
            this.desk = desk;
            this.slotIndex = slotIndex;
            this.itemDef = itemDef;
            this.displayName = displayName;
            this.isClaimed = false;

            // Đảm bảo có Collider để raycast tương tác
            var col = GetComponent<Collider>();
            if (col == null)
            {
                col = gameObject.AddComponent<BoxCollider>();
            }
            col.enabled = desk != null && desk.IsRewardUnlocked;
        }

        public string Prompt => desk != null && desk.IsRewardUnlocked && !isClaimed ? $"Nhấn E — Nhặt {displayName}" : string.Empty;

        public bool CanInteract(InteractionContext context)
        {
            return !isClaimed && desk != null && desk.IsRewardUnlocked;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            TER.Items.Inventory targetInventory = context?.Inventory;
            if (targetInventory == null && context?.Player != null)
            {
                targetInventory = context.Player.GetComponent<TER.TDKHOA.Items.Inventory>();
            }

            // Abort before claiming or closing the desk if the player's inventory cannot accept the item.
            if (targetInventory == null || itemDef == null || !targetInventory.TryAdd(itemDef))
            {
                return;
            }

            isClaimed = true;

            var held = context.Player != null ? context.Player.GetComponent<TER.TDKHOA.Items.HeldItemController>() : null;
            held?.PlayPickupAnimation();

            // Ẩn mô hình vật phẩm đã nhặt
            gameObject.SetActive(false);

            // Báo lại TradingDesk để lập tức đóng các cylinder còn lại và tắt toàn bộ Collider của các món khác
            if (desk != null)
            {
                desk.OnPlayerClaimedItem(slotIndex);
            }
        }
    }

    /// <summary>
    /// Component gắn vào các Barrier/Cylinder chắn bảo vệ.
    /// Giúp PlayerInteractor raycast nhận diện là một vật cản không thể tương tác (CanInteract = false),
    /// ngăn hoàn toàn việc raycast xuyên qua lồng kính để nhặt món đồ bên trong!
    /// </summary>
    public class GlassBarrierBlocker : MonoBehaviour, IInteractable
    {
        public string Prompt => string.Empty;
        public bool CanInteract(InteractionContext context) => false;
        public void Interact(InteractionContext context) { }
    }
}
