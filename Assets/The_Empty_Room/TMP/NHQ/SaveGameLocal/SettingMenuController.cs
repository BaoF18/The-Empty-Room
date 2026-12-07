using System.Collections;
using TER.Player.Core;
using TER.Player.Input;
using TER.RunEnd;
using TER.Services;
using TER.TDKHOA.SaveSystem;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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

        [Header("Save Game")]
        [Tooltip("Save Game button inside Settings (auto-hidden in Multiplayer or when no LocalSaveSystem is present).")]
        [SerializeField] private GameObject saveGameButton;

        [Tooltip("Optional label inside Save Game button updated briefly to confirm saving.")]
        [SerializeField] private TMP_Text saveButtonLabel;

        [SerializeField] private string saveButtonDefaultLabel = "Save Game";
        [SerializeField] private string saveSuccessLabel = "Saved!";
        [SerializeField] private float saveFeedbackDuration = 1.5f;

        [Header("Quit")]
        [Tooltip("Panel hỏi xác nhận. Tự tắt lúc bắt đầu chơi. Gắn nút Thoát game vào ShowQuitConfirm.")]
        [SerializeField] private GameObject quitConfirmPanel;

        [Tooltip("Tùy chọn: Text cảnh báo khi thoát trong chế độ Multiplayer (Host sẽ đóng phòng, Client sẽ rời trận về sảnh).")]
        [SerializeField] private TMP_Text multiplayerQuitWarningText;

        [Tooltip("Scene menu chính khi bấm Về menu.")]
        [SerializeField] private string menuSceneName = "TestUI";

        private GameObject autoQuitWarningBanner;
        private TMP_Text autoQuitWarningLabel;

        private LocalSaveSystem cachedSaveSystem;
        private Coroutine saveFeedbackCoroutine;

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
            RefreshSaveButtonVisibility();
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

            ResetSaveButtonFeedback();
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
            RefreshSaveButtonVisibility();
            ResetSaveButtonFeedback();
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

            if (MissionJournalController.TryCloseOpenJournal())
            {
                PlayerInteractionLock.ConsumeEscape();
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
            RefreshSaveButtonVisibility();
        }

        /// <summary>
        /// Triggers a manual local save in singleplayer via LocalSaveSystem and displays brief confirmation feedback.
        /// </summary>
        public void SaveGame()
        {
            if (IsMultiplayerSession() || IsSaveRestrictedScene())
                return;

            LocalSaveSystem saveSystem = ResolveSaveSystem();
            if (saveSystem == null)
            {
                Debug.LogWarning("[SettingMenuController] LocalSaveSystem not found in this scene.", this);
                return;
            }

            saveSystem.UIButton_SaveGame();
            ShowSaveFeedback();
        }

        private LocalSaveSystem ResolveSaveSystem()
        {
            if (cachedSaveSystem == null)
                cachedSaveSystem = FindFirstObjectByType<LocalSaveSystem>();
            return cachedSaveSystem;
        }

        private static bool IsSaveRestrictedScene()
        {
            string activeSceneName = SceneManager.GetActiveScene().name;
            if (!string.IsNullOrEmpty(activeSceneName)
                && activeSceneName.IndexOf("LiveOrDie", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return FindFirstObjectByType<GameLiveOrDieManager>(FindObjectsInactive.Include) != null;
        }

        private void RefreshSaveButtonVisibility()
        {
            if (saveGameButton == null)
                return;

            bool canSave = !IsMultiplayerSession()
                && !IsSaveRestrictedScene()
                && ResolveSaveSystem() != null;
            saveGameButton.SetActive(canSave);
        }

        private void ShowSaveFeedback()
        {
            ResolveSaveButtonLabel();
            if (saveButtonLabel == null)
                return;

            if (saveFeedbackCoroutine != null)
                StopCoroutine(saveFeedbackCoroutine);

            saveFeedbackCoroutine = StartCoroutine(SaveFeedbackRoutine());
        }

        private IEnumerator SaveFeedbackRoutine()
        {
            saveButtonLabel.text = saveSuccessLabel;
            yield return new WaitForSecondsRealtime(Mathf.Max(0.25f, saveFeedbackDuration));
            if (saveButtonLabel != null)
                saveButtonLabel.text = saveButtonDefaultLabel;
            saveFeedbackCoroutine = null;
        }

        private void ResetSaveButtonFeedback()
        {
            if (saveFeedbackCoroutine != null)
            {
                StopCoroutine(saveFeedbackCoroutine);
                saveFeedbackCoroutine = null;
            }

            ResolveSaveButtonLabel();
            if (saveButtonLabel != null && !string.IsNullOrEmpty(saveButtonDefaultLabel))
                saveButtonLabel.text = saveButtonDefaultLabel;
        }

        private void ResolveSaveButtonLabel()
        {
            if (saveButtonLabel == null && saveGameButton != null)
                saveButtonLabel = saveGameButton.GetComponentInChildren<TMP_Text>(true);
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

            bool isMultiplayer = IsMultiplayerSession();
            UpdateMultiplayerQuitWarning(isMultiplayer);

            // Never freeze Time.timeScale during a multiplayer session so server ticks and network sync continue running.
            if (!isMultiplayer && !quitPaused)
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

            UpdateMultiplayerQuitWarning(false);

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
            if (IsMultiplayerSession())
            {
                EndSettingsBranch();
                HideQuitConfirm();
                Time.timeScale = 1f;
                _ = SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: true);
                return;
            }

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

            if (IsMultiplayerSession() && SessionManager.Instance != null)
                SessionManager.Instance.LeaveSessionForApplicationQuit();
            else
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

        private static bool IsMultiplayerSession()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        private void UpdateMultiplayerQuitWarning(bool show)
        {
            string message = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
                ? "Bạn là chủ phòng! Rời trận sẽ đóng phòng và đưa toàn bộ đồng đội về sảnh."
                : "Rời trận đấu và quay về sảnh Multiplayer?";

            if (multiplayerQuitWarningText != null)
            {
                multiplayerQuitWarningText.text = message;
                multiplayerQuitWarningText.gameObject.SetActive(show);
                return;
            }

            if (!show)
            {
                if (autoQuitWarningBanner != null)
                    autoQuitWarningBanner.SetActive(false);
                return;
            }

            if (quitConfirmPanel == null)
                return;

            if (autoQuitWarningBanner == null)
            {
                autoQuitWarningBanner = new GameObject("MultiplayerQuitWarningBanner", typeof(RectTransform));
                autoQuitWarningBanner.transform.SetParent(quitConfirmPanel.transform, false);

                RectTransform rect = autoQuitWarningBanner.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.08f, 0.78f);
                rect.anchorMax = new Vector2(0.92f, 0.94f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;

                Image bg = autoQuitWarningBanner.AddComponent<Image>();
                bg.color = new Color(0.55f, 0.14f, 0.14f, 0.88f);

                GameObject textObj = new GameObject("Label", typeof(RectTransform));
                textObj.transform.SetParent(autoQuitWarningBanner.transform, false);
                RectTransform textRect = textObj.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(12f, 4f);
                textRect.offsetMax = new Vector2(-12f, -4f);

                autoQuitWarningLabel = textObj.AddComponent<TextMeshProUGUI>();
                TMP_Text existingTmp = quitConfirmPanel.GetComponentInChildren<TMP_Text>(true);
                if (existingTmp != null && existingTmp.font != null)
                    autoQuitWarningLabel.font = existingTmp.font;
                autoQuitWarningLabel.fontSize = 18;
                autoQuitWarningLabel.alignment = TextAlignmentOptions.Center;
                autoQuitWarningLabel.color = Color.white;
                autoQuitWarningLabel.textWrappingMode = TextWrappingModes.Normal;
                autoQuitWarningLabel.raycastTarget = false;
            }

            if (autoQuitWarningLabel != null)
                autoQuitWarningLabel.text = message;

            autoQuitWarningBanner.SetActive(true);
            autoQuitWarningBanner.transform.SetAsLastSibling();
        }

        private static void ShutdownNetwork()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network != null && network.IsListening)
                network.Shutdown();
        }
    }
}