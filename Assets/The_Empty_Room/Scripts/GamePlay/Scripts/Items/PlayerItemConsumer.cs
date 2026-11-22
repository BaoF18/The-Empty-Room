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

        private void OnDisable()
        {
            if (isConsuming)
            {
                InterruptConsumption();
            }
        }

        public void ConsumeItem(RestorativeItemDefinition item)
        {
            var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive) return;

            if (healthComponent == null) healthComponent = GetComponent<HealthComponent>();
            if (healthComponent == null) healthComponent = GetComponentInParent<HealthComponent>();

            if (item == null || isConsuming || healthComponent == null || healthComponent.IsDead) return;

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

            // Chờ đủ thời gian sử dụng (ví dụ 3 giây)
            float elapsed = 0f;
            while (elapsed < item.useDuration)
            {
                var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
                if ((survival != null && !survival.IsAlive) || healthComponent == null || healthComponent.IsDead)
                {
                    isConsuming = false;
                    onConsumeInterrupt?.Invoke();
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (healthComponent == null || healthComponent.IsDead)
            {
                isConsuming = false;
                yield break;
            }

            ApplyHeal(item.healAmount);

            // SAU KHI HỒI MÁU XONG, TỰ TAY XÓA ITEM KHỎI TÚI ĐỒ (cập nhật SelectedSlot chuẩn)
            if (item.ConsumedOnUse)
            {
                var tdkhoaInv = GetComponent<TER.TDKHOA.Items.Inventory>();
                if (tdkhoaInv != null && tdkhoaInv.SelectedItem == item)
                {
                    tdkhoaInv.RemoveSelectedItem(out _);
                }
                else
                {
                    var inventory = GetComponent<TER.Items.Inventory>();
                    if (inventory != null)
                        inventory.Remove(item);
                }
            }

            isConsuming = false;
            onConsumeComplete?.Invoke();
        }

        private void ApplyHeal(float amount)
        {
            if (healthComponent != null)
            {
                healthComponent.Heal(amount);
                Debug.Log($"<color=green>[PlayerItemConsumer]</color> Đã hồi phục thành công +{amount} HP! Máu hiện tại: {healthComponent.CurrentHealth}/{healthComponent.MaxHealth}");
            }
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