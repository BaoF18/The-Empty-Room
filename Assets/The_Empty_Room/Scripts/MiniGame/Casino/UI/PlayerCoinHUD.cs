using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TER.Combat;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Hiển thị tổng số Coin người chơi đang sở hữu trên HUD nhân vật.
    /// - Hỗ trợ cả Offline (PlayerPrefs) lẫn Multiplayer (CombatFloorDirector.teamCoins).
    /// - Tự động đồng bộ tức thì khi bất kỳ ai trong đội nhặt xu hoặc khi gacha máy Casino.
    /// </summary>
    public class PlayerCoinHUD : MonoBehaviour
    {
        [Header("Lưu trữ PlayerPrefs (Offline)")]
        [Tooltip("Key lưu số coin trong PlayerPrefs (Mặc định: Player_Coins)")]
        [SerializeField] private string playerPrefsKey = "Player_Coins";

        [Header("Định dạng hiển thị")]
        [Tooltip("Định dạng chuỗi hiển thị, ví dụ: 'Coins: {0}' hoặc '{0}'")]
        [SerializeField] private string format = "{0}";

        [Header("Tham chiếu Text")]
        [SerializeField] private TMP_Text coinTextTMP;
        [SerializeField] private Text coinTextUI;

        private int lastDisplayedCoins = -1;

        private bool IsNetworkMode =>
            NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening &&
            CombatFloorDirector.Instance != null &&
            CombatFloorDirector.Instance.IsSpawned;

        private void Awake()
        {
            ResolveTextReferences();
        }

        private void ResolveTextReferences()
        {
            if (coinTextTMP == null)
            {
                // Tìm kiếm trực tiếp ở cấu trúc con "Coin/CoinAmount" của CurrencyCanvas
                Transform coinAmountTr = transform.Find("Coin/CoinAmount");
                if (coinAmountTr != null)
                {
                    coinTextTMP = coinAmountTr.GetComponent<TMP_Text>();
                }

                if (coinTextTMP == null)
                {
                    coinTextTMP = GetComponentInChildren<TMP_Text>(true);
                }

                if (coinTextTMP == null)
                {
                    coinTextTMP = GetComponent<TMP_Text>();
                }
            }

            if (coinTextUI == null && coinTextTMP == null)
            {
                Transform coinAmountTr = transform.Find("Coin/CoinAmount");
                if (coinAmountTr != null)
                {
                    coinTextUI = coinAmountTr.GetComponent<Text>();
                }

                if (coinTextUI == null)
                {
                    coinTextUI = GetComponentInChildren<Text>(true);
                }

                if (coinTextUI == null)
                {
                    coinTextUI = GetComponent<Text>();
                }
            }
        }

        private void OnEnable()
        {
            CoinPickup.OnCurrencyPickedUp += HandleCurrencyPickedUp;
            CombatFloorDirector.OnCasinoSpinApproved += HandleNetworkSpinApproved;

            if (CombatFloorDirector.Instance != null)
            {
                CombatFloorDirector.Instance.StateChanged += RefreshDisplay;
                CombatFloorDirector.Instance.teamCoins.OnValueChanged += HandleTeamCoinsChanged;
            }

            RefreshDisplay();
        }

        private void OnDisable()
        {
            CoinPickup.OnCurrencyPickedUp -= HandleCurrencyPickedUp;
            CombatFloorDirector.OnCasinoSpinApproved -= HandleNetworkSpinApproved;

            if (CombatFloorDirector.Instance != null)
            {
                CombatFloorDirector.Instance.StateChanged -= RefreshDisplay;
                CombatFloorDirector.Instance.teamCoins.OnValueChanged -= HandleTeamCoinsChanged;
            }
        }

        private void Start()
        {
            ResolveTextReferences();
            RefreshDisplay();
        }

        private void Update()
        {
            // Trong Multiplayer, tự động đồng bộ ngay khi Director xuất hiện hoặc khi giá trị thay đổi
            if (IsNetworkMode)
            {
                int netCoins = CombatFloorDirector.Instance.teamCoins.Value;
                if (netCoins != lastDisplayedCoins)
                {
                    UpdateUI(netCoins);
                }
            }
        }

        private void HandleTeamCoinsChanged(int previousValue, int newValue)
        {
            UpdateUI(newValue);
        }

        private void HandleNetworkSpinApproved(bool approved, int newBalance, ulong targetClientId, string s1, string s2, string s3, int dropSeed)
        {
            UpdateUI(newBalance);
        }

        private void HandleCurrencyPickedUp(string key, int amount, Sprite icon, string displayName)
        {
            RefreshDisplay();
        }

        /// <summary>
        /// Đọc lại dữ liệu (từ CombatFloorDirector nếu Multiplayer, hoặc PlayerPrefs nếu Offline) và cập nhật lên UI
        /// </summary>
        public void RefreshDisplay()
        {
            ResolveTextReferences();

            int currentCoins = 0;
            if (IsNetworkMode)
            {
                currentCoins = CombatFloorDirector.Instance.teamCoins.Value;
                PlayerPrefs.SetInt(playerPrefsKey, currentCoins);
            }
            else
            {
                currentCoins = PlayerPrefs.GetInt(playerPrefsKey, 0);
            }

            UpdateUI(currentCoins);
        }

        private void UpdateUI(int coins)
        {
            lastDisplayedCoins = coins;

            if (coinTextTMP == null && coinTextUI == null)
            {
                ResolveTextReferences();
            }

            string formatted = string.Format(format, coins);

            if (coinTextTMP != null)
            {
                coinTextTMP.text = formatted;
            }

            if (coinTextUI != null)
            {
                coinTextUI.text = formatted;
            }
        }
    }
}
