using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace TER.SaveSystem
{
    /// <summary>
    /// Script độc lập gắn trực tiếp vào bất kỳ Nút bấm nào (Button):
    /// - Tự động bắt sự kiện click hoặc có thể kéo vào OnClick() của Button trong Inspector
    /// - Tái sử dụng được ở mọi Scene: Main Menu, Pause Menu, Màn hình Thua cuộc (Game Over), Nút Replay...
    /// - Khi nhấn, tự động Reset tiến trình (ParkingTV, SafeKeypad...) và có thể chuyển Scene tùy chọn.
    /// </summary>
    public class SaveResetButton : MonoBehaviour
    {
        [Header("Tùy chọn Reset")]
        [Tooltip("Reset tiến trình các minigame câu đố (ParkingTV, SafeKeypad...)")]
        [SerializeField] private bool resetMinigames = true;

        [Tooltip("Có reset số coin Casino về mặc định hay không")]
        [SerializeField] private bool resetCoins = false;

        [Header("Tùy chọn chuyển Scene sau khi Reset")]
        [Tooltip("Bật nếu muốn nhấn nút này vừa reset vừa chuyển vào màn chơi mới")]
        [SerializeField] private bool loadSceneAfterReset = false;
        [SerializeField] private string targetSceneName = "Level_01";

        [Header("Sự kiện mở rộng")]
        public UnityEvent onAfterReset;

        private void Awake()
        {
            // Tự động lắng nghe sự kiện Click nếu gắn cùng GameObject có Button
            Button btn = GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.AddListener(ExecuteReset);
            }
        }

        /// <summary>
        /// Hàm thực thi: Có thể gọi trực tiếp từ code hoặc kéo vào OnClick() trong Inspector
        /// </summary>
        public void ExecuteReset()
        {
            if (resetMinigames)
            {
                SaveManager.ResetAllGameProgress(resetCoins);
            }

            onAfterReset?.Invoke();

            if (loadSceneAfterReset && !string.IsNullOrEmpty(targetSceneName))
            {
                if (GameSceneManager.Instance != null)
                {
                    GameSceneManager.Instance.LoadScene(targetSceneName);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(targetSceneName);
                }
            }
        }
    }
}

