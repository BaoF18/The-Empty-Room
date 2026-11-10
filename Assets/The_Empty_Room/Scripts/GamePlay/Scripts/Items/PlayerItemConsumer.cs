using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using TER.Player.Core;
using TER.Items;

namespace TER.Player.Systems
{
    [RequireComponent(typeof(HealthComponent))]
    public class PlayerItemConsumer : MonoBehaviour
    {
        private HealthComponent healthComponent;
        private bool isConsuming = false;

        [Header("Consumption Events")]
        public UnityEvent onConsumeStart;
        public UnityEvent onConsumeComplete;
        public UnityEvent onConsumeInterrupt;

        private void Awake()
        {
            healthComponent = GetComponent<HealthComponent>();
        }

        public void ConsumeItem(RestorativeItemDefinition item)
        {
            if (isConsuming || healthComponent.IsDead) return;

            if (item.useDuration <= 0f)
            {
                // Dùng tức thì (Potion) -> Inventory tự xóa nhờ hàm Use() trả về true
                ApplyHeal(item.healAmount);
            }
            else
            {
                // Có delay (Medkit) -> Truyền cả cục item vào Coroutine
                StartCoroutine(ConsumeRoutine(item));
            }
        }

        private IEnumerator ConsumeRoutine(RestorativeItemDefinition item)
        {
            isConsuming = true;
            onConsumeStart?.Invoke();

            // Chờ đủ 3 giây
            yield return new WaitForSeconds(item.useDuration);

            ApplyHeal(item.healAmount);

            // [FIX] SAU KHI HỒI MÁU XONG, TỰ TAY XÓA ITEM KHỎI TÚI ĐỒ
            if (item.ConsumedOnUse)
            {
                var inventory = GetComponent<TER.Items.Inventory>();
                if (inventory != null)
                {
                    inventory.Remove(item); // Xóa đích danh hộp Medkit này
                }
            }

            isConsuming = false;
            onConsumeComplete?.Invoke();
        }

        private void ApplyHeal(float amount)
        {
            healthComponent.Heal(amount);
            Debug.Log($"[PlayerItemConsumer] Successfully restored {amount} HP.");
        }

        public void InterruptConsumption()
        {
            if (!isConsuming) return;

            StopAllCoroutines();
            isConsuming = false;
            onConsumeInterrupt?.Invoke();

            Debug.LogWarning("[PlayerItemConsumer] Consumption was interrupted! Medkit is NOT lost.");
        }
    }
}