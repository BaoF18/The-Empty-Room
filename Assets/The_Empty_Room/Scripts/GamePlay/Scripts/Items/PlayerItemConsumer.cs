using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using TER.Items;
using TER.Player.Networking;
using TER.Player.Survival;
using TER.UI;

namespace TER.Player.Systems
{
    [RequireComponent(typeof(HealthComponent))]
    public class PlayerItemConsumer : MonoBehaviour
    {
        private const float PendingHealTimeoutSeconds = 0.6f;

        private HealthComponent healthComponent;
        private PlayerNetworkSync netSync;
        private float pendingHealUntilTime;

        [Header("Consumption Events")]
        public UnityEvent onConsumeStart;
        public UnityEvent onConsumeComplete;
        public UnityEvent onConsumeInterrupt;

        private void Awake()
        {
            healthComponent = GetComponent<HealthComponent>();
            netSync = GetComponent<PlayerNetworkSync>();
        }

        private void OnDisable()
        {
            pendingHealUntilTime = 0f;
        }

        /// <summary>
        /// Uses a restorative item (Medkit / HealBottle) immediately with zero cast delay.
        /// Singleplayer heals and triggers green flash immediately, returning true so Inventory removes the item.
        /// Multiplayer sends a ServerRpc and returns false until Server confirms via ConfirmHealItemOwnerRpc.
        /// </summary>
        public bool TryConsumeItem(RestorativeItemDefinition item)
        {
            if (item == null || item.healAmount <= 0f)
                return false;

            var survival = GetComponent<PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return false;

            if (healthComponent == null)
                healthComponent = GetComponent<HealthComponent>() ?? GetComponentInParent<HealthComponent>();

            if (healthComponent == null || healthComponent.IsDead)
                return false;

            // Block usage when already at full health so healing items are never wasted.
            if (healthComponent.CurrentHealth >= healthComponent.MaxHealth - 0.01f)
                return false;

            if (netSync == null)
                netSync = GetComponent<PlayerNetworkSync>();

            bool isMultiplayer = NetworkManager.Singleton != null &&
                                 NetworkManager.Singleton.IsListening &&
                                 netSync != null &&
                                 netSync.IsSpawned;

            if (isMultiplayer)
            {
                if (Time.unscaledTime < pendingHealUntilTime)
                    return false;

                pendingHealUntilTime = Time.unscaledTime + PendingHealTimeoutSeconds;
                onConsumeStart?.Invoke();
                netSync.RequestUseHealItem(item.Id, item.healAmount);
                return false;
            }

            // Singleplayer: apply heal immediately and trigger local green flash VFX.
            onConsumeStart?.Invoke();
            float beforeHp = healthComponent.CurrentHealth;
            healthComponent.Heal(item.healAmount);
            float actualHealed = Mathf.Max(0f, healthComponent.CurrentHealth - beforeHp);

            if (actualHealed <= 0.001f)
                return false;

            TriggerLocalHealFeedback(actualHealed);
            onConsumeComplete?.Invoke();
            return true;
        }

        /// <summary>
        /// Backward-compatible wrapper for callers that ignore the return value.
        /// </summary>
        public void ConsumeItem(RestorativeItemDefinition item)
        {
            TryConsumeItem(item);
        }

        /// <summary>
        /// Called strictly on the Local Owner after Server approves and applies the heal.
        /// </summary>
        public void HandleServerHealConfirmed(string itemId, float actualHealed, float authoritativeHealth)
        {
            pendingHealUntilTime = 0f;

            if (healthComponent == null)
                healthComponent = GetComponent<HealthComponent>() ?? GetComponentInParent<HealthComponent>();

            // Sync client HP on the exact confirmation frame so the health bar updates together with the green flash.
            if (healthComponent != null && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer))
            {
                healthComponent.ApplyNetworkHealth(authoritativeHealth);
            }

            ConsumeConfirmedInventoryItem(itemId);

            if (actualHealed > 0.001f)
            {
                TriggerLocalHealFeedback(actualHealed);
            }

            onConsumeComplete?.Invoke();
        }

        /// <summary>
        /// Called on the Local Owner when Server rejects a heal request (e.g., already full HP or died in transit).
        /// </summary>
        public void HandleServerHealRejected()
        {
            pendingHealUntilTime = 0f;
            onConsumeInterrupt?.Invoke();
        }

        public void InterruptConsumption()
        {
            pendingHealUntilTime = 0f;
            onConsumeInterrupt?.Invoke();
        }

        private void ConsumeConfirmedInventoryItem(string itemId)
        {
            var hotbar = GetComponent<TER.TDKHOA.Items.Inventory>();
            if (hotbar != null)
            {
                if (hotbar.SelectedItem != null &&
                    hotbar.SelectedItem.Id == itemId &&
                    hotbar.SelectedItem.ConsumedOnUse)
                {
                    hotbar.RemoveSelectedItem(out _);
                    return;
                }

                // Fallback if the player switched hotbar slots during the network round-trip.
                for (int i = 0; i < hotbar.Items.Count; i++)
                {
                    ItemDefinition entry = hotbar.Items[i];
                    if (entry != null && entry.Id == itemId && entry.ConsumedOnUse)
                    {
                        hotbar.Remove(entry);
                        if (hotbar.Items.Count == 0)
                            hotbar.SelectSlot(-1);
                        else if (hotbar.SelectedSlot >= hotbar.Items.Count)
                            hotbar.SelectSlot(hotbar.Items.Count - 1);
                        return;
                    }
                }
            }

            var baseInventory = GetComponent<TER.Items.Inventory>();
            if (baseInventory != null)
            {
                for (int i = 0; i < baseInventory.Items.Count; i++)
                {
                    ItemDefinition entry = baseInventory.Items[i];
                    if (entry != null && entry.Id == itemId && entry.ConsumedOnUse)
                    {
                        baseInventory.Remove(entry);
                        return;
                    }
                }
            }
        }

        private void TriggerLocalHealFeedback(float actualHealed)
        {
            if (healthComponent == null || actualHealed <= 0.001f)
                return;

            // Ensure a local PlayerHealFlashUI exists on this player so both Singleplayer and Multiplayer prefabs work automatically.
            PlayerHealFlashUI flashUi = GetComponentInChildren<PlayerHealFlashUI>(true);
            if (flashUi == null)
                flashUi = gameObject.AddComponent<PlayerHealFlashUI>();

            flashUi.EnsureReadyForLocalOwner();
            healthComponent.RaiseLocalHealFeedback(actualHealed);
        }
    }
}
