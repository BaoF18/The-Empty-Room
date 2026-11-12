using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Hiển thị tổng số Coin người chơi đang sở hữu trên HUD nhân vật.
    /// - Tự động đồng bộ với PlayerPrefs (mặc định key "Player_Coins").
    /// - Tự động nhảy số tức thì khi người chơi nhặt xu ngoài đời hoặc khi thắng/thua ở máy Casino.
    /// </summary>
    public class PlayerCoinHUD : MonoBehaviour
    {
        [Header("Lưu trữ PlayerPrefs")]
        [Tooltip("Key lưu số coin trong PlayerPrefs (Mặc định: Player_Coins)")]
        [SerializeField] private string playerPrefsKey = "Player_Coins";

        [Header("Định dạng hiển thị")]
        [Tooltip("Định dạng chuỗi hiển thị, ví dụ: 'Coins: {0}' hoặc '{0}'")]
        [SerializeField] private string format = "{0}";

        [Header("Tham chiếu Text")]
        [SerializeField] private TMP_Text coinTextTMP;
        [SerializeField] private Text coinTextUI;

        private void Awake()
        {
            if (coinTextTMP == null) coinTextTMP = GetComponent<TMP_Text>();
            if (coinTextUI == null) coinTextUI = GetComponent<Text>();
        }

        private void OnEnable()
        {
            CoinPickup.OnCurrencyPickedUp += HandleCurrencyPickedUp;
            RefreshDisplay();
        }

        private void OnDisable()
        {
            CoinPickup.OnCurrencyPickedUp -= HandleCurrencyPickedUp;
        }

        private void Start()
        {
            RefreshDisplay();
        }

        private void HandleCurrencyPickedUp(string key, int amount, Sprite icon, string displayName)
        {
            if (key == playerPrefsKey)
            {
                RefreshDisplay();
            }
        }

        /// <summary>
        /// Đọc lại PlayerPrefs và cập nhật lên UI
        /// </summary>
        public void RefreshDisplay()
        {
            int currentCoins = PlayerPrefs.GetInt(playerPrefsKey, 0);
            string formatted = string.Format(format, currentCoins);

            if (coinTextTMP != null) coinTextTMP.text = formatted;
            if (coinTextUI != null) coinTextUI.text = formatted;
        }
    }
}

