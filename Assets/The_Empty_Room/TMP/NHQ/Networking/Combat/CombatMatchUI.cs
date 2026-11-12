using TER.Player.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Combat
{
    /// <summary>
    /// Hiện HUD và các panel theo phase của CombatFloorDirector.
    /// Dựng Canvas trong scene rồi kéo các object vào Inspector. Script không tạo UI.
    /// </summary>
    public class CombatMatchUI : MonoBehaviour
    {
        [Header("Director")]
        [Tooltip("Để trống thì tự tìm CombatFloorDirector trong scene.")]
        [SerializeField] private CombatFloorDirector director;

        [Header("HUD")]
        [Tooltip("Khung góc trên trái. Bật khi đang diệt quái hoặc khi đã đủ số.")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private TMP_Text hudText;
        [Tooltip("Để trống thì thời gian được ghi thêm một dòng dưới số quái.")]
        [SerializeField] private TMP_Text hudTimeText;
        [SerializeField] private string killFormat = "Quái đã diệt: {0}/{1}";
        [SerializeField] private string timeFormat = "Thời gian: {0}";
        [SerializeField] private string elevatorPrompt = "Đi đến thang máy...";

        [Header("Popup luật")]
        [Tooltip("Panel tắt sẵn. Nút Đã hiểu: OnClick gọi OnBriefingConfirmed.")]
        [SerializeField] private GameObject briefingRoot;
        [SerializeField] private Button briefingButton;

        [Header("Hết giờ")]
        [Tooltip("Panel tắt sẵn. Nút về sảnh: OnClick gọi OnReturnToLobby.")]
        [SerializeField] private GameObject gameOverRoot;
        [SerializeField] private Button gameOverButton;

        [Header("Tổng kết")]
        [Tooltip("Panel tắt sẵn. Nút về sảnh: OnClick gọi OnReturnToLobby.")]
        [SerializeField] private GameObject victoryRoot;
        [SerializeField] private TMP_Text victoryKillsText;
        [SerializeField] private TMP_Text victoryTimeText;
        [SerializeField] private Button victoryButton;
        [SerializeField] private string victoryKillsFormat = "Tổng quái diệt: {0}";
        [SerializeField] private string victoryTimeFormat = "Tổng thời gian: {0}";

        bool bound;
        bool briefingDismissed;
        bool modalApplied;

        void Awake()
        {
            if (director == null)
                director = GetComponent<CombatFloorDirector>();

            SetActive(hudRoot, false);
            SetActive(briefingRoot, false);
            SetActive(gameOverRoot, false);
            SetActive(victoryRoot, false);
        }

        void OnEnable()
        {
            if (briefingButton != null)
                briefingButton.onClick.AddListener(OnBriefingConfirmed);
            if (gameOverButton != null)
                gameOverButton.onClick.AddListener(OnReturnToLobby);
            if (victoryButton != null)
                victoryButton.onClick.AddListener(OnReturnToLobby);

            TryBind();
        }

        void Update()
        {
            if (!bound)
                TryBind();
        }

        void OnDisable()
        {
            if (director != null)
                director.StateChanged -= Refresh;

            if (briefingButton != null)
                briefingButton.onClick.RemoveListener(OnBriefingConfirmed);
            if (gameOverButton != null)
                gameOverButton.onClick.RemoveListener(OnReturnToLobby);
            if (victoryButton != null)
                victoryButton.onClick.RemoveListener(OnReturnToLobby);

            if (modalApplied)
                SetModal(false);

            bound = false;
        }

        public void OnBriefingConfirmed()
        {
            briefingDismissed = true;
            if (director != null && director.IsSpawned)
                director.AckBriefingServerRpc();

            Refresh();
        }

        public void OnReturnToLobby()
        {
            if (director != null && director.IsSpawned)
                director.ReturnToLobbyServerRpc();
        }

        void TryBind()
        {
            if (director == null)
                director = CombatFloorDirector.Instance;

            if (director == null || !director.IsSpawned)
                return;

            director.StateChanged -= Refresh;
            director.StateChanged += Refresh;
            bound = true;
            Refresh();
        }

        void Refresh()
        {
            if (director == null)
                return;

            CombatPhase current = director.phase.Value;
            bool showBriefing = current == CombatPhase.Briefing && !briefingDismissed;
            bool showHud = current == CombatPhase.Combat || current == CombatPhase.GoToElevator;

            SetActive(hudRoot, showHud);
            if (showHud)
            {
                string timeLine = string.Format(timeFormat, FormatTime(director.timeLeftSeconds.Value));
                if (hudTimeText != null)
                    hudTimeText.text = timeLine;

                if (hudText != null)
                {
                    string killLine = current == CombatPhase.GoToElevator
                        ? elevatorPrompt
                        : string.Format(killFormat, director.kills.Value, director.requiredKills.Value);
                    hudText.text = hudTimeText != null ? killLine : killLine + "\n" + timeLine;
                }
            }

            SetActive(briefingRoot, showBriefing);
            SetActive(gameOverRoot, current == CombatPhase.GameOver);
            SetActive(victoryRoot, current == CombatPhase.Victory);

            if (current == CombatPhase.Victory)
            {
                if (victoryKillsText != null)
                    victoryKillsText.text = string.Format(victoryKillsFormat, director.totalKills.Value);

                if (victoryTimeText != null)
                    victoryTimeText.text = string.Format(victoryTimeFormat, FormatTime(director.totalTime.Value));
            }

            bool modal = showBriefing || current == CombatPhase.GameOver || current == CombatPhase.Victory;
            SetModal(modal);
        }

        void SetModal(bool open)
        {
            if (modalApplied == open)
                return;

            modalApplied = open;
            PlayerInteractionLock.SetBusy(open);
            PlayerCameraController.LookLocked = open;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;
        }

        static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
                target.SetActive(active);
        }

        static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int minutes = total / 60;
            int secs = total % 60;
            return $"{minutes:00}:{secs:00}";
        }
    }
}
