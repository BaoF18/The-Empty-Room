using TER.Player.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.RunEnd
{
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Game Over Screen")]
    public class GameOverScreen : MonoBehaviour
    {
        [Tooltip("Panel do bạn dựng. Giữ panel tắt lúc chơi. Đặt script này trên object đang bật, không đặt trên chính panel tắt.")]
        [SerializeField] private GameObject panel;

        [Tooltip("Dòng chữ lý do thua. Để trống nếu panel không cần đổi chữ.")]
        [SerializeField] private TMP_Text reasonText;

        [SerializeField] private string menuSceneName = "CharSelect";

        [Tooltip("Khóa đi và xoay camera khi panel hiện.")]
        [SerializeField] private bool lockPlayer = true;

        private bool subscribed;

        private void OnEnable()
        {
            Subscribe();
        }

        private void Start()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            if (!subscribed || RunSession.Instance == null)
            {
                subscribed = false;
                return;
            }

            RunSession.Instance.Ended -= Show;
            subscribed = false;
        }

        public void OnRetry()
        {
            HidePanel();

            if (RunSession.Instance != null && RunSession.Instance.TryRequestInPlaceRetry())
                return;

            RunRestart.Begin(lockCursorAfterRestart: true);
            Load(SceneManager.GetActiveScene().name);
        }

        public void OnMenu()
        {
            if (string.IsNullOrWhiteSpace(menuSceneName))
            {
                Debug.LogWarning("Chưa điền Menu Scene Name.", this);
                return;
            }

            HidePanel();
            RunRestart.Begin(lockCursorAfterRestart: false);
            Load(menuSceneName);
        }

        private void Subscribe()
        {
            if (subscribed || RunSession.Instance == null)
                return;

            RunSession.Instance.Ended += Show;
            subscribed = true;
        }

        private void Show(string message)
        {
            if (reasonText != null)
                reasonText.text = message;

            if (panel != null)
                panel.SetActive(true);
            else
                Debug.LogWarning("GameOverScreen chưa được gán Panel.", this);

            if (lockPlayer)
            {
                PlayerInteractionLock.SetBusy(true);
                PlayerCameraController.LookLocked = true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void HidePanel()
        {
            if (panel != null)
                panel.SetActive(false);
        }

        private static void Load(string sceneName)
        {
            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.LoadScene(sceneName);
                return;
            }

            SceneManager.LoadScene(sceneName);
            GameSceneManager.SettleLoadedPlayer();
        }
    }
}
