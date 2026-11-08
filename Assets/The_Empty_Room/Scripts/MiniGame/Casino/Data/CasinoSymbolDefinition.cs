using System;
using UnityEngine;

namespace TER.MiniGame.Casino
{
    public enum CasinoRewardType
    {
        Coin,
        Item
    }

    /// <summary>
    /// Định nghĩa một biểu tượng trên guồng quay Casino (Slot Reel Symbol).
    /// Có thể tạo thành ScriptableObject hoặc thêm trực tiếp trong Inspector của CasinoGame.
    /// </summary>
    [CreateAssetMenu(fileName = "NewCasinoSymbol", menuName = "TER/MiniGame/Casino Symbol Definition")]
    [Serializable]
    public class CasinoSymbolDefinition : ScriptableObject
    {
        [Header("Thông tin chung")]
        [Tooltip("Mã định danh duy nhất của biểu tượng (ví dụ: 'coin_gold', 'medkit', 'key')")]
        public string symbolId = "coin";

        [Tooltip("Tên hiển thị tiếng Việt trên thông báo trúng thưởng")]
        public string displayName = "Tiền Vàng";

        [Tooltip("Loại phần thưởng: Coin hoặc Item rơi ra thế giới")]
        public CasinoRewardType rewardType = CasinoRewardType.Coin;

        [Header("Hình ảnh biểu tượng")]
        [Tooltip("Sprite 2D hiển thị trên các thanh cuộn cuộn quay")]
        public Sprite icon;

        [Header("Cấu hình khi trúng Item")]
        [Tooltip("Prefab 3D trong game (có Rigidbody/Collider) sẽ được rơi ra khay khi trúng thưởng")]
        public GameObject item3DPrefab;

        [Header("Tỷ lệ xuất hiện (Trọng số)")]
        [Tooltip("Trọng số xuất hiện trên vòng quay (càng cao càng dễ ra)")]
        [Range(1, 100)]
        public int weight = 10;
    }
}

