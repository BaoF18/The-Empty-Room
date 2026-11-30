using TER.Player.Core;
using TER.Player.Input;
using TER.RunEnd;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.TDKHOA.UI
{
    public class SettingMenuController : MonoBehaviour
    {
        [Header("UI References")]
        [Tooltip("Kéo SettingPanel vào đây")]
        [SerializeField] private GameObject settingPanel;

        [Tooltip("Kéo NarPanel vào đây")]
        [SerializeField] private GameObject NarPanel;

        [Tooltip("Kéo AudioPanel vào đây")]
        [SerializeField] private GameObject AudioPanel;

        [Tooltip("Kéo GraphicPanel vào đây")]
        [SerializeField] private GameObject GraphicPanel;

        [Tooltip("Kéo ControlPanel vào đây")]
        [SerializeField] private GameObject controlPanel;

        [Header("Quit")]
        [Tooltip("Panel hỏi xác nhận. Tự tắt lúc bắt đầu chơi. Gắn nút Thoát game vào ShowQuitConfirm.")]
        [SerializeField] private GameObject quitConfirmPanel;

        [Tooltip("Scene menu chính khi bấm Về menu.")]
        [SerializeField] private string menuSceneName = "TestUI";

        private PlayerInputReader inputReader;
        private bool quitPaused;
        private bool quitLockedPlayer;
        private float timeScaleBeforeQuit = 1f;

        // One gameplay lock for Settings, Audio, Control, and the quit dialog.
        private bool branchOpen;
        private bool branchAcquiredLock;
        private bool lookLockedBeforeBranch;
        private CursorLockMode cursorLockBeforeBranch;
        private bool cursorVisibleBeforeBranch;

        private void Start()
        {
            if (settingPanel != null) settingPanel.SetActive(false);
            if (NarPanel != null) NarPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (GraphicPanel != null) GraphicPanel.SetActive(false);
            if (controlPanel != null) controlPanel.SetActive(false);
            if (quitConfirmPanel != null) quitConfirmPanel.SetActive(false);

            // 1. Quét tìm Player nếu nó đã được đặt sẵn trong Scene (Ví dụ: Level 29)
            CheckForExistingPlayer();
        }

        private void CheckForExistingPlayer()
        {
            if (inputReader != null) return;

            // SỬA DÒNG NÀY: Thêm FindObjectsInactive.Include để quét cả nhân vật đang bị ẩn
            var players = FindObjectsByType<PlayerInputReader>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var p in players)
            {
                var netObj = p.GetComponent<Unity.Netcode.NetworkObject>();

                if (Unity.Netcode.NetworkManager.Singleton == null || !Unity.Netcode.NetworkManager.Singleton.IsListening
                    || netObj == null || (netObj.IsSpawned && netObj.IsOwner))
                {
                    BindLocalPlayer(p);
                    break;
                }
            }
        }

        // 2. Lắng nghe tín hiệu nếu Player được sinh ra sau (Dành cho Multiplayer)
        private void OnEnable()
        {
            PlayerInputReader.OnLocalPlayerReady += BindLocalPlayer;
        }

        private void OnDisable()
        {
            PlayerInputReader.OnLocalPlayerReady -= BindLocalPlayer;

            if (inputReader != null)
            {
                inputReader.OnMenuPressed -= ToggleSettingPanel;
            }

            EndSettingsBranch();
        }

        // 3. Hàm gán sự kiện bấm nút Esc vào UI
        private void BindLocalPlayer(PlayerInputReader reader)
        {
            inputReader = reader;

            // Xóa đăng ký cũ (nếu có) rồi thêm mới để tránh bị gọi 2 lần
            inputReader.OnMenuPressed -= ToggleSettingPanel;
            inputReader.OnMenuPressed += ToggleSettingPanel;

        }

        // =========================================================
        // CÁC HÀM XỬ LÝ BẬT/TẮT GIAO DIỆN
        // =========================================================

        public void OpenSettingPanel()
        {
            if (settingPanel == null) return;

            BeginSettingsBranch();
            settingPanel.SetActive(true);
        }

        public void CloseSettingPanel()
        {
            if (branchOpen)
            {
                EndSettingsBranch();
                return;
            }

            HideQuitConfirm();
            if (settingPanel != null) settingPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (controlPanel != null) controlPanel.SetActive(false);
        }

        public void ToggleSettingPanel()
        {

            if (settingPanel == null)
            {
                return;
            }

            if (quitConfirmPanel != null && quitConfirmPanel.activeSelf)
            {
                PlayerInteractionLock.ConsumeEscape();
                HideQuitConfirm();
                return;
            }

            if (settingPanel.activeSelf
                || (AudioPanel != null && AudioPanel.activeSelf)
                || (controlPanel != null && controlPanel.activeSelf))
            {
                PlayerInteractionLock.ConsumeEscape();
                CloseSettingPanel();
                return;
            }

            OpenSettingPanel();
        }
        // =========================================================

        public void OpenNarPanel()
        {
            if (NarPanel == null) return;

            BeginSettingsBranch();
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (controlPanel != null) controlPanel.SetActive(false);
            if (GraphicPanel != null) GraphicPanel.SetActive(false);
            NarPanel.SetActive(true);
        }

        // =========================================================
        public void OpenAudioPanel()
        {
            if (AudioPanel == null) return;

            BeginSettingsBranch();
            if (controlPanel != null) controlPanel.SetActive(false);
            if (GraphicPanel != null) GraphicPanel.SetActive(false);
            if (NarPanel != null) NarPanel.SetActive(false);
            AudioPanel.SetActive(true);
        }

        // =========================================================

        public void OpenGraphicPanel()
        {
            if (GraphicPanel == null) return;

            BeginSettingsBranch();
            if (controlPanel != null) controlPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (NarPanel != null) NarPanel.SetActive(false);
            GraphicPanel.SetActive(true);
        }

        // =========================================================

        public void OpenControlPanel()
        {
            if (controlPanel == null) return;

            BeginSettingsBranch();
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (GraphicPanel != null) GraphicPanel.SetActive(false);
            if (NarPanel != null) NarPanel.SetActive(false);
            controlPanel.SetActive(true);
        }

        public void CloseControlPanel()
        {
            if (controlPanel == null) return;

            controlPanel.SetActive(false);
            if (settingPanel != null) settingPanel.SetActive(true);
        }

        public void ShowQuitConfirm()
        {
            if (quitConfirmPanel == null)
                return;

            quitConfirmPanel.SetActive(true);
            quitConfirmPanel.transform.SetAsLastSibling();

            if (!quitPaused)
            {
                timeScaleBeforeQuit = Time.timeScale;
                Time.timeScale = 0f;
                quitPaused = true;
            }

            if (!PlayerInteractionLock.IsBusy)
            {
                PlayerInteractionLock.SetBusy(true);
                quitLockedPlayer = true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void HideQuitConfirm()
        {
            if (quitConfirmPanel != null)
                quitConfirmPanel.SetActive(false);

            if (quitPaused)
            {
                Time.timeScale = timeScaleBeforeQuit > 0f ? timeScaleBeforeQuit : 1f;
                quitPaused = false;
            }

            if (quitLockedPlayer)
            {
                PlayerInteractionLock.SetBusy(false);
                quitLockedPlayer = false;
            }
        }

        public void ReturnToMenu()
        {
            if (string.IsNullOrWhiteSpace(menuSceneName))
            {
                Debug.LogWarning("Chưa điền scene menu.", this);
                return;
            }

            EndSettingsBranch();
            HideQuitConfirm();
            Time.timeScale = 1f;
            RunRestart.Begin(lockCursorAfterRestart: false);
            ShutdownNetwork();

            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
                player.SetActive(false);

            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.LoadScene(menuSceneName);
                return;
            }

            SceneManager.LoadScene(menuSceneName);
            GameSceneManager.SettleLoadedPlayer();
        }

        public void QuitGame()
        {
            EndSettingsBranch();
            HideQuitConfirm();
            Time.timeScale = 1f;
            ShutdownNetwork();

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BeginSettingsBranch()
        {
            if (branchOpen)
                return;

            lookLockedBeforeBranch = PlayerCameraController.LookLocked;
            cursorLockBeforeBranch = Cursor.lockState;
            cursorVisibleBeforeBranch = Cursor.visible;

            if (!PlayerInteractionLock.IsBusy)
            {
                PlayerInteractionLock.SetBusy(true);
                branchAcquiredLock = true;
            }
            else
            {
                branchAcquiredLock = false;
            }

            branchOpen = true;
            PlayerCameraController.LookLocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void EndSettingsBranch()
        {
            if (!branchOpen)
                return;

            bool releaseOwnedLock = branchAcquiredLock;
            bool restoreLookLocked = lookLockedBeforeBranch;
            CursorLockMode restoreCursorLock = cursorLockBeforeBranch;
            bool restoreCursorVisible = cursorVisibleBeforeBranch;

            branchOpen = false;
            branchAcquiredLock = false;

            HideQuitConfirm();
            if (settingPanel != null) settingPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (controlPanel != null) controlPanel.SetActive(false);

            if (releaseOwnedLock)
                PlayerInteractionLock.SetBusy(false);

            PlayerCameraController.LookLocked = restoreLookLocked;
            Cursor.lockState = restoreCursorLock;
            Cursor.visible = restoreCursorVisible;
        }

        private static void ShutdownNetwork()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network != null && network.IsListening)
                network.Shutdown();
        }
    }
}