using UnityEngine;
using UnityEngine.Events;

namespace TER.SaveSystem
{
    /// <summary>
    /// Quản lý tập trung toàn bộ dữ liệu lưu trữ (PlayerPrefs) trong game:
    /// - Quản lý các Key lưu trữ của các Minigame: Parking TV, Safe Keypad, Live Or Die, v.v.
    /// - Cung cấp hàm Reset khi người chơi bắt đầu ván mới (New Game / Replay).
    /// - Giữ lại các thiết lập người dùng (Cài đặt Âm lượng, Độ nhạy chuột) mà không bị xóa nhầm như PlayerPrefs.DeleteAll().
    /// - Hỗ trợ cả 2 cách dùng:
    ///   + Cách 1: Gọi hàm static trực tiếp từ code (ví dụ trong MainMenuUI.OnClickPlayButton).
    ///   + Cách 2: Gắn script lên GameObject/Button bất kỳ và gán vào sự kiện OnClick() trong Inspector.
    /// </summary>
    public class SaveManager : MonoBehaviour
    {
        public static class Keys
        {
            // 1. Minigame Đỗ xe TV
            public const string TV_PARKING_COMPLETED = "TV_Parking_Completed";

            // 2. Két sắt nhập mật khẩu Keypad
            public const string SAFE_BOX_UNLOCKED = "Safe_Box_Unlocked";

            // 3. Mê cung Live Or Die
            public const string LIVE_OR_DIE_WIN = "LiveOrDieWin";
            public const string DTH_REMOVE_STARTING_KEYS = "DTH_RemoveStartingKeys";

            // 4. Tiền tệ Casino (Tùy chọn)
            public const string PLAYER_COINS = "Player_Coins";

            // 5. Tiến trình Nhiệm vụ (Task System)
            public const string CURRENT_TASK_ORDER = "Current_Task_Order";
        }

        [Header("Tùy chọn Reset khi Chơi mới")]
        [Tooltip("Reset cả số xu Casino về mặc định (30 xu) khi New Game")]
        [SerializeField] private bool resetCoinsOnNewGame = false;
        [SerializeField] private int defaultCoins = 30;

        [Header("Sự kiện sau khi Reset")]
        public UnityEvent onProgressReset;

        public static SaveManager Instance { get; private set; }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
        }

        // =========================================================================
        // STATIC APIS: GỌI TRỰC TIẾP TỪ BẤT KỲ ĐÂU (CÁCH 1: TRONG CODE / MAINMENUUI)
        // =========================================================================

        /// <summary>
        /// Reset toàn bộ tiến trình màn chơi (Parking TV, Safe Keypad, Live Or Die...)
        /// Giữ nguyên các cài đặt nhạy chuột và âm lượng của người chơi.
        /// </summary>
        public static void ResetAllGameProgress(bool resetCoins = false, int defaultCoinAmount = 30)
        {
            // Clear any stale Singleplayer pending-load flags (e.g., LoadInventoryOnly) and quiz session history before starting a new run.
            TER.TDKHOA.SaveSystem.LocalSaveSystem.ResetPendingLoadState();
            TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.ResetForNewGame();

            ResetMinigameProgress();

            if (resetCoins)
            {
                SaveAccountScope.SetInt(Keys.PLAYER_COINS, defaultCoinAmount);
            }

            PlayerPrefs.Save();
            Debug.Log("<color=green><b>[SaveManager]</b> ĐÃ RESET TOÀN BỘ TIẾN TRÌNH GAME (Account-Scoped) SẴN SÀNG CHO VÁN MỚI!</color>");
        }

        /// <summary>
        /// Reset riêng các minigame câu đố (ParkingTV, SafeKeypad...) cho tài khoản hiện tại.
        /// </summary>
        public static void ResetMinigameProgress()
        {
            SaveAccountScope.DeleteKey(Keys.TV_PARKING_COMPLETED);
            SaveAccountScope.DeleteKey(Keys.SAFE_BOX_UNLOCKED);
            SaveAccountScope.DeleteKey(Keys.LIVE_OR_DIE_WIN);
            SaveAccountScope.DeleteKey(Keys.DTH_REMOVE_STARTING_KEYS);
            SaveAccountScope.DeleteKey(Keys.CURRENT_TASK_ORDER);
            SaveAccountScope.DeleteKey("GameSeed");
            SaveAccountScope.DeleteKey("TER.TDKHOA.Inventory.V1");
            SaveAccountScope.DeleteKey("LiveOrDie_SavedInventory");
            PlayerPrefs.Save();

            Debug.Log("<color=cyan><b>[SaveManager]</b> Đã xóa trạng thái hoàn thành của ParkingTV và SafeKeypad (Account-Scoped).</color>");
        }

        /// <summary>
        /// Reset riêng minigame đỗ xe TV
        /// </summary>
        public static void ResetParkingProgress()
        {
            SaveAccountScope.DeleteKey(Keys.TV_PARKING_COMPLETED);
            PlayerPrefs.Save();
            Debug.Log("[SaveManager] Đã reset tiến trình Minigame TV Parking.");
        }

        /// <summary>
        /// Reset riêng két sắt
        /// </summary>
        public static void ResetSafeProgress()
        {
            SaveAccountScope.DeleteKey(Keys.SAFE_BOX_UNLOCKED);
            PlayerPrefs.Save();
            Debug.Log("[SaveManager] Đã reset tiến trình Safe Keypad.");
        }

        // =========================================================================
        // INSTANCE APIS: DÀNH CHO CÁCH 2 (GẮN VÀO BUTTON ONCLICK() TRONG INSPECTOR)
        // =========================================================================

        /// <summary>
        /// Hàm này có thể kéo thả trực tiếp vào OnClick() của UI Button trên Inspector
        /// </summary>
        public void ResetProgressOnly()
        {
            ResetAllGameProgress(resetCoinsOnNewGame, defaultCoins);
            onProgressReset?.Invoke();
        }

        /// <summary>
        /// Reset tiến trình xong và chuyển thẳng sang Scene mới
        /// </summary>
        public void ResetAndLoadScene(string sceneName)
        {
            ResetProgressOnly();

            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.LoadScene(sceneName);
            }
            else
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
            }
        }

        /// <summary>
        /// Reload lại tiến trình từ đĩa (thực chất đồng bộ PlayerPrefs.Save)
        /// </summary>
        public void ReloadGameProgress()
        {
            PlayerPrefs.Save();
            Debug.Log("[SaveManager] Đã đồng bộ PlayerPrefs từ bộ nhớ.");
        }

        // =========================================================================
        // TOOLS TRONG UNITY EDITOR CHO DEVELOPER
        // =========================================================================
#if UNITY_EDITOR
        [ContextMenu("Reset Minigame Saves Now")]
        public void EditorResetSaves()
        {
            ResetAllGameProgress(true, defaultCoins);
        }
#endif
    }
}

