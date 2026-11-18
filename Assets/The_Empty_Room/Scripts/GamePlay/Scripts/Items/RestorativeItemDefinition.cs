using UnityEngine;
using TER.Player.Systems;

namespace TER.Items
{
    [CreateAssetMenu(fileName = "NewRestorativeItem", menuName = "TER/Items/Restorative Item")]
    public class RestorativeItemDefinition : ItemDefinition
    {
        [Header("Restoration Stats")]
        public float healAmount = 0f;
        public float sanityAmount = 0f;
        public float useDuration = 0f;

        public override bool Use(GameObject user)
        {
            if (user == null) return false;

            var consumer = user.GetComponent<PlayerItemConsumer>();
            if (consumer == null)
            {
                consumer = user.AddComponent<PlayerItemConsumer>();
            }

            if (consumer != null)
            {
                consumer.ConsumeItem(this);

                // [FIX] CHỈ TRẢ VỀ TRUE (Báo túi đồ xóa ngay) nếu là Potion (0 giây).
                // Nếu là Medkit (>0 giây), trả về false để túi đồ KHÔNG ĐƯỢC XÓA. 
                // PlayerItemConsumer sẽ tự tay xóa nó sau khi đếm xong 3 giây.
                return this.useDuration <= 0f;
            }

            return false;
        }
    }
}