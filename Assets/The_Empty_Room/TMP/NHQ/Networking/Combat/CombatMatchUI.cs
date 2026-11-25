using System.Collections.Generic;
using TER.Player.Core;
using TER.Player.Survival;
using TER.Player.Visibility;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Combat
{
    /// <summary>
    /// Hiện HUD và các panel theo phase của CombatFloorDirector,
    /// kèm HUD Sinh tồn (Downed 40s), Chế độ Khán giả (Spectator 1-4) và Thống kê Kill cá nhân.
    /// </summary>
    public class CombatMatchUI : MonoBehaviour
    {
        [Header("Director")]
        [Tooltip("Để trống thì tự tìm CombatFloorDirector trong scene.")]
        [SerializeField] private CombatFloorDirector director;

        [Header("HUD (Góc trên trái - GDD Mục 4)")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private TMP_Text hudText;
        [SerializeField] private TMP_Text hudTimeText;
        [SerializeField] private TMP_Text hudTeamCoinText;
        [SerializeField] private string killFormat = "Số quái đã giết: {0}/{1}";
        [SerializeField] private string timeFormat = "Thời gian: {0}";
        [SerializeField] private string elevatorPrompt = "Đi đến thang máy để sang tầng tiếp theo";

        [Header("Popup luật (Briefing - GDD Mục 2)")]
        [SerializeField] private GameObject briefingRoot;
        [SerializeField] private Button briefingButton;
        [SerializeField] private TMP_Text briefingWaitingText;

        [Header("Thua cuộc (Game Over - GDD Mục 3)")]
        [SerializeField] private GameObject gameOverRoot;
        [SerializeField] private TMP_Text gameOverReasonText;
        [SerializeField] private Button gameOverButton;
        [SerializeField] private string timeOutReason = "Hết thời gian (30 phút) mà chưa tiêu diệt đủ quái vật!";
        [SerializeField] private string wipeOutReason = "Toàn bộ thành viên trong đội đã gục ngã hoặc tử trận!";

        [Header("Tổng kết (Victory - GDD Mục 4)")]
        [SerializeField] private GameObject victoryRoot;
        [SerializeField] private TMP_Text victoryKillsText;
        [SerializeField] private TMP_Text victoryTimeText;
        [SerializeField] private TMP_Text victoryPlayerKillsText;
        [SerializeField] private Button victoryButton;
        [SerializeField] private string victoryKillsFormat = "Tổng số quái đã tiêu diệt: {0}";
        [SerializeField] private string victoryTimeFormat = "Tổng thời gian hoàn thành: {0}";

        [Header("Sinh tồn & Khán giả (GDD Mục 3 - Tùy chọn gắn thêm UI)")]
        [SerializeField] private GameObject downedBannerRoot;
        [SerializeField] private TMP_Text downedTimerText;
        [SerializeField] private GameObject spectatorBannerRoot;
        [SerializeField] private TMP_Text spectatorTargetText;
        [SerializeField] private GameObject teamStatusPanelRoot;
        [SerializeField] private Button[] playerSlotButtons = new Button[4];
        [SerializeField] private TMP_Text[] playerSlotLabels = new TMP_Text[4];

        bool bound;
        bool briefingDismissed;
        bool modalApplied;

        void Awake()
        {
            EnsureFallbackSurvivalUi();

            if (director == null)
                director = GetComponent<CombatFloorDirector>();

            SetActive(hudRoot, false);
            SetActive(briefingRoot, false);
            SetActive(briefingWaitingText != null ? briefingWaitingText.gameObject : null, false);
            SetActive(gameOverRoot, false);
            SetActive(victoryRoot, false);
            SetActive(downedBannerRoot, false);
            SetActive(spectatorBannerRoot, false);
            SetActive(teamStatusPanelRoot, false);
        }

        void OnEnable()
        {
            if (briefingButton != null)
                briefingButton.onClick.AddListener(OnBriefingConfirmed);
            if (gameOverButton != null)
                gameOverButton.onClick.AddListener(OnReturnToLobby);
            if (victoryButton != null)
                victoryButton.onClick.AddListener(OnReturnToLobby);

            for (int i = 0; i < playerSlotButtons.Length; i++)
            {
                int slotIdx = i;
                if (playerSlotButtons[i] != null)
                {
                    playerSlotButtons[i].onClick.AddListener(() => OnSpectateSlotClicked(slotIdx));
                }
            }

            PlayerSurvivalState.OnAnySurvivalStateChanged += RefreshSurvivalUI;
            PlayerSpectatorController.OnSpectatorChanged += RefreshSurvivalUI;

            TryBind();
        }

        void Update()
        {
            if (!bound)
                TryBind();

            KeepDeadPlayerCursorFree();
            RefreshBleedCountdown();
        }

        void RefreshBleedCountdown()
        {
            if (director == null || !director.IsSpawned)
                return;

            CombatPhase phase = director.phase.Value;
            if (phase != CombatPhase.Combat && phase != CombatPhase.GoToElevator)
                return;

            var players = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] == null)
                    continue;

                PlayerSurvivalState survival = players[i].GetComponent<PlayerSurvivalState>();
                if (survival != null && survival.IsDowned)
                {
                    RefreshSurvivalUI();
                    return;
                }
            }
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

            for (int i = 0; i < playerSlotButtons.Length; i++)
            {
                if (playerSlotButtons[i] != null)
                    playerSlotButtons[i].onClick.RemoveAllListeners();
            }

            PlayerSurvivalState.OnAnySurvivalStateChanged -= RefreshSurvivalUI;
            PlayerSpectatorController.OnSpectatorChanged -= RefreshSurvivalUI;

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

        public void OnSpectateSlotClicked(int slotIndex)
        {
            PlayerSpectatorController.LocalSpectator?.SpectateSlot(slotIndex);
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
            bool waitingTeammates = current == CombatPhase.Briefing && briefingDismissed;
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

                if (hudTeamCoinText != null)
                {
                    hudTeamCoinText.text = $"Xu đội: {director.teamCoins.Value}";
                }
            }

            SetActive(briefingRoot, showBriefing);
            SetActive(briefingWaitingText != null ? briefingWaitingText.gameObject : null, waitingTeammates);
            SetActive(gameOverRoot, current == CombatPhase.GameOver);
            SetActive(victoryRoot, current == CombatPhase.Victory);

            if (current == CombatPhase.GameOver && gameOverReasonText != null)
            {
                gameOverReasonText.text = director.gameOverReason.Value == 2 ? wipeOutReason : timeOutReason;
            }

            if (current == CombatPhase.Victory)
            {
                if (victoryKillsText != null)
                    victoryKillsText.text = string.Format(victoryKillsFormat, director.totalKills.Value);

                if (victoryTimeText != null)
                    victoryTimeText.text = string.Format(victoryTimeFormat, FormatTime(director.totalTime.Value));

                if (victoryPlayerKillsText != null)
                    victoryPlayerKillsText.text = director.playerKillSummary.Value.ToString();
            }

            bool modal = showBriefing || current == CombatPhase.GameOver || current == CombatPhase.Victory;
            SetModal(modal);
            RefreshSurvivalUI();
        }

        void RefreshSurvivalUI()
        {
            if (director == null)
                return;

            CombatPhase current = director.phase.Value;
            bool inMatch = current == CombatPhase.Combat || current == CombatPhase.GoToElevator;

            SetActive(teamStatusPanelRoot, inMatch);

            if (!inMatch)
            {
                SetActive(downedBannerRoot, false);
                SetActive(spectatorBannerRoot, false);
                return;
            }

            List<PlayerSlotSnapshot> snapshots = PlayerSpectatorController.GetPlayerSnapshots();
            PlayerSurvivalState localSurvival = null;
            string spectatedName = string.Empty;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient?.PlayerObject != null)
            {
                localSurvival = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerSurvivalState>();
            }

            bool isLocalDowned = localSurvival != null && localSurvival.IsDowned;
            bool isLocalDead = localSurvival != null && localSurvival.IsCompletelyDead;

            SetActive(downedBannerRoot, isLocalDowned);
            if (isLocalDowned && downedTimerText != null)
            {
                int sec = Mathf.CeilToInt(localSurvival.DisplayedBleedRemaining);
                downedTimerText.text = $"BẠN ĐÃ GỤC NGÃ — CHỜ ĐỒNG ĐỘI CỨU ({sec}s)";
            }

            for (int i = 0; i < 4; i++)
            {
                if (i < snapshots.Count)
                {
                    PlayerSlotSnapshot snap = snapshots[i];
                    if (snap.IsBeingSpectated)
                        spectatedName = snap.DisplayName;

                    string statusText;
                    switch (snap.Status)
                    {
                        case SurvivalStatus.Downed:
                            statusText = $"<color=#FFB800>Gục ({Mathf.CeilToInt(snap.BleedOutRemaining)}s)</color>";
                            break;
                        case SurvivalStatus.Dead:
                            statusText = "<color=#FF4D4D>Đã chết</color>";
                            break;
                        default:
                            statusText = "<color=#4DFF73>Sống</color>";
                            break;
                    }

                    if (i < playerSlotLabels.Length && playerSlotLabels[i] != null)
                    {
                        playerSlotLabels[i].gameObject.SetActive(true);
                        string prefix = snap.IsBeingSpectated ? "▶ " : "";
                        playerSlotLabels[i].text = $"{prefix}[{i + 1}] {snap.DisplayName} — {statusText}";
                    }

                    if (i < playerSlotButtons.Length && playerSlotButtons[i] != null)
                    {
                        playerSlotButtons[i].gameObject.SetActive(true);
                        playerSlotButtons[i].interactable = isLocalDead && !snap.IsLocal && snap.Status != SurvivalStatus.Dead;
                    }
                }
                else
                {
                    if (i < playerSlotLabels.Length && playerSlotLabels[i] != null)
                        playerSlotLabels[i].gameObject.SetActive(false);
                    if (i < playerSlotButtons.Length && playerSlotButtons[i] != null)
                        playerSlotButtons[i].gameObject.SetActive(false);
                }
            }

            SetActive(spectatorBannerRoot, isLocalDead);
            if (isLocalDead && spectatorTargetText != null)
            {
                spectatorTargetText.text = string.IsNullOrEmpty(spectatedName)
                    ? "CHẾ ĐỘ KHÁN GIẢ — Giữ góc nhìn tại vị trí tử trận"
                    : $"CHẾ ĐỘ KHÁN GIẢ — Đang xem: {spectatedName} (Nhấn 1–4 hoặc chọn bên cạnh)";
            }
        }

        void KeepDeadPlayerCursorFree()
        {
            if (modalApplied || director == null || !director.IsSpawned)
                return;

            CombatPhase phase = director.phase.Value;
            if (phase != CombatPhase.Combat && phase != CombatPhase.GoToElevator)
                return;

            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient?.PlayerObject == null)
                return;

            PlayerSurvivalState local = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerSurvivalState>();
            if (local == null || !local.IsCompletelyDead)
                return;

            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        void EnsureFallbackSurvivalUi()
        {
            bool missingBanner = downedBannerRoot == null || downedTimerText == null
                || spectatorBannerRoot == null || spectatorTargetText == null;
            bool missingSlots = playerSlotButtons == null || playerSlotButtons.Length == 0 || playerSlotButtons[0] == null;
            if (!missingBanner && !missingSlots && teamStatusPanelRoot != null)
                return;

            TMP_FontAsset font = hudText != null ? hudText.font : TMP_Settings.defaultFontAsset;
            if (font == null)
                font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

            Canvas canvas = TER.Interaction.OverlayCanvas.Create("SurvivalFallbackCanvas", 40);
            canvas.transform.SetParent(transform, false);

            if (missingBanner)
            {
                downedBannerRoot = CreateStretchPanel(canvas.transform, "DownedBanner", new Vector2(0.15f, 0.58f), new Vector2(0.85f, 0.7f));
                downedTimerText = CreateLabel(downedBannerRoot.transform, font, 28, TextAlignmentOptions.Center, new Color(1f, 0.72f, 0.2f));

                spectatorBannerRoot = CreateStretchPanel(canvas.transform, "SpectatorBanner", new Vector2(0.15f, 0.08f), new Vector2(0.85f, 0.18f));
                spectatorTargetText = CreateLabel(spectatorBannerRoot.transform, font, 24, TextAlignmentOptions.Center, Color.white);
            }

            if (teamStatusPanelRoot == null || missingSlots)
            {
                if (teamStatusPanelRoot == null)
                    teamStatusPanelRoot = CreateStretchPanel(canvas.transform, "TeamStatus", new Vector2(0.02f, 0.28f), new Vector2(0.28f, 0.72f));

                playerSlotButtons = new Button[4];
                playerSlotLabels = new TMP_Text[4];
                for (int i = 0; i < 4; i++)
                {
                    Button button = CreateSlotButton(teamStatusPanelRoot.transform, font, i);
                    playerSlotButtons[i] = button;
                    playerSlotLabels[i] = button.GetComponentInChildren<TMP_Text>(true);
                }
            }
        }

        static GameObject CreateStretchPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return go;
        }

        static TMP_Text CreateLabel(Transform parent, TMP_FontAsset font, int size, TextAlignmentOptions align, Color color)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            if (font != null)
                text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        static Button CreateSlotButton(Transform parent, TMP_FontAsset font, int index)
        {
            GameObject go = new GameObject($"Slot{index + 1}");
            go.transform.SetParent(parent, false);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f - (index + 1) * 0.25f);
            rect.anchorMax = new Vector2(1f, 1f - index * 0.25f);
            rect.offsetMin = new Vector2(0f, 4f);
            rect.offsetMax = new Vector2(0f, -4f);

            Image image = go.AddComponent<Image>();
            image.color = new Color(0.08f, 0.08f, 0.08f, 0.82f);

            Button button = go.AddComponent<Button>();
            TMP_Text label = CreateLabel(go.transform, font, 18, TextAlignmentOptions.Left, Color.white);
            label.margin = new Vector4(12f, 4f, 8f, 4f);
            return button;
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
