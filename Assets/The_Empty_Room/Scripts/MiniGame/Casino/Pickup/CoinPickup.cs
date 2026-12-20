using System;
using TER.Interaction;
using TER.Items;
using UnityEngine;
using Unity.Netcode;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Gắn trực tiếp lên đồng xu / vật phẩm tiền tệ 3D trong thế giới.
    /// Kế thừa IInteractable (người chơi ngắm vào nhấn E để nhặt).
    /// Tự động cộng số xu ngẫu nhiên (Min - Max) vào PlayerPrefs và thông báo lên HUD.
    /// Hoàn toàn độc lập, không can thiệp hay sửa đổi hệ thống Inventory cũ.
    /// </summary>
    public class CoinPickup : NetworkBehaviour, IInteractable
    {
        [Header("Thông tin Tiền tệ (Item Definition)")]
        [Tooltip("Kéo ItemDefinition của đồng xu vào đây để lấy Icon Sprite và Tên hiển thị")]
        [SerializeField] private ItemDefinition itemDefinition;

        [Header("Lưu trữ PlayerPrefs")]
        [Tooltip("Key dùng để lưu số tiền tệ trong PlayerPrefs (Mặc định trùng với Casino: Player_Coins)")]
        [SerializeField] private string playerPrefsKey = "Player_Coins";

        [Header("Số lượng nhận được (Ngẫu nhiên Min - Max)")]
        [Tooltip("Số coin tối thiểu nhận được khi nhặt")]
        [Min(1)]
        [SerializeField] private int minAmount = 1;

        [Tooltip("Số coin tối đa nhận được khi nhặt")]
        [Min(1)]
        [SerializeField] private int maxAmount = 1;

        [Header("Âm thanh & Hiệu ứng")]
        [Tooltip("Âm thanh keng/nhặt tiền (phát qua AudioManager hoặc 2D)")]
        [SerializeField] private AudioClip pickupSound;

        [Tooltip("Tự động hủy object đồng xu sau khi nhặt xong")]
        [SerializeField] private bool destroyOnPickup = true;

        private bool isPickedOnServer = false;

        /// <summary>
        /// Sự kiện tĩnh phát ra khi người chơi nhặt bất kỳ loại tiền tệ nào.
        /// Tham số: (playerPrefsKey, amount, iconSprite, displayName)
        /// </summary>
        public static event Action<string, int, Sprite, string> OnCurrencyPickedUp;

        public string Prompt
        {
            get
            {
                string itemName = (itemDefinition != null && !string.IsNullOrEmpty(itemDefinition.DisplayName))
                    ? itemDefinition.DisplayName
                    : "Đồng xu";

                if (minAmount == maxAmount)
                {
                    return minAmount > 1 ? $"Nhấn E — Nhặt {itemName} x{minAmount}" : $"Nhấn E — Nhặt {itemName}";
                }

                return $"Nhấn E — Nhặt {itemName} ({minAmount}-{maxAmount})";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                // Server rolls the coin amount, validates range/uniqueness, and confirms feedback strictly to the winner.
                RequestPickupCoinServerRpc();
                return;
            }

            int rolledAmount = UnityEngine.Random.Range(minAmount, Mathf.Max(minAmount, maxAmount) + 1);

            // 2. Lưu vào PlayerPrefs (theo tài khoản hiện tại)
            int currentCoins = TER.SaveSystem.SaveAccountScope.GetInt(playerPrefsKey, 0);
            int newTotalCoins = currentCoins + rolledAmount;
            TER.SaveSystem.SaveAccountScope.SetInt(playerPrefsKey, newTotalCoins);
            PlayerPrefs.Save();

            // 3. Lấy Icon và Tên từ ItemDefinition
            Sprite icon = (itemDefinition != null) ? itemDefinition.Icon : null;
            string displayName = (itemDefinition != null && !string.IsNullOrEmpty(itemDefinition.DisplayName))
                ? itemDefinition.DisplayName
                : "Coin";

            // 4. Phát sự kiện để HUD và UI thông báo animation nhận diện
            OnCurrencyPickedUp?.Invoke(playerPrefsKey, rolledAmount, icon, displayName);

            // 5. Phát âm thanh nhặt tiền
            PlayPickupAudio();

            // 6. Hủy object nếu được cấu hình
            if (destroyOnPickup)
            {
                Destroy(gameObject);
            }
        }

        private void PlayPickupAudio()
        {
            if (pickupSound == null) return;

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_2D(pickupSound);
            }
            else
            {
                TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(pickupSound, transform.position, 1f, 2f, 16f);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestPickupCoinServerRpc(ServerRpcParams rpcParams = default)
        {
            if (isPickedOnServer) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.ConnectedClients.TryGetValue(senderId, out var client) ||
                client.PlayerObject == null)
            {
                return;
            }

            var survival = client.PlayerObject.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            // Reject remote pickup exploits outside interaction reach (with small latency slack).
            if (Vector3.Distance(client.PlayerObject.transform.position, transform.position) > 5.0f)
                return;

            isPickedOnServer = true;
            int serverRolledAmount = UnityEngine.Random.Range(minAmount, Mathf.Max(minAmount, maxAmount) + 1);

            if (TER.Combat.CombatFloorDirector.Instance != null)
            {
                TER.Combat.CombatFloorDirector.Instance.AddTeamCoin(serverRolledAmount, senderId);
            }

            ConfirmCoinPickedClientRpc(serverRolledAmount, senderId);

            // Hủy object đồng bộ mạng
            if (destroyOnPickup)
            {
                var netObj = GetComponentInParent<NetworkObject>();
                if (netObj != null && netObj.IsSpawned) netObj.Despawn(true);
                else Destroy(transform.root.gameObject);
            }
        }

        [ClientRpc]
        private void ConfirmCoinPickedClientRpc(int amount, ulong winnerClientId)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != winnerClientId)
                return;

            PlayPickupAudio();

            Sprite netIcon = (itemDefinition != null) ? itemDefinition.Icon : null;
            string netName = (itemDefinition != null && !string.IsNullOrEmpty(itemDefinition.DisplayName))
                ? itemDefinition.DisplayName
                : "Coin";
            OnCurrencyPickedUp?.Invoke(playerPrefsKey, amount, netIcon, netName);
        }
    }
}

