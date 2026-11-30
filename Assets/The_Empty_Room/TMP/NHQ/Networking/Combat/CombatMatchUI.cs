using System.Collections;
using System.Collections.Generic;
using TER.Player.Core;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.Services;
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

        [Header("Thông báo rời trận & Quyết định Host (Tùy chọn gắn thêm UI)")]
        [SerializeField] private GameObject teammateToastRoot;
        [SerializeField] private TMP_Text teammateToastText;
        [SerializeField] private GameObject hostAloneDialogRoot;
        [SerializeField] private Button hostContinueSoloButton;
        [SerializeField] private Button hostCloseRoomButton;

        bool bound;
        bool briefingDismissed;
        bool modalApplied;
        bool hostAloneDialogOpen;
        Coroutine teammateToastRoutine;
        string defaultGameOverButtonLabel;
        string defaultVictoryButtonLabel;

        void Awake()
        {
            EnsureFallbackSurvivalUi();

            if (director == null)
                director = GetComponent<CombatFloorDirector>();

            defaultGameOverButtonLabel = GetButtonLabel(gameOverButton);
            defaultVictoryButtonLabel = GetButtonLabel(victoryButton);

            SetActive(hudRoot, false);
            SetActive(briefingRoot, false);
            SetActive(briefingWaitingText != null ? briefingWaitingText.gameObject : null, false);
            SetActive(gameOverRoot, false);
            SetActive(victoryRoot, false);
            SetActive(downedBannerRoot, false);
            SetActive(spectatorBannerRoot, false);
            SetActive(teamStatusPanelRoot, false);
            SetActive(teammateToastRoot, false);
            SetActive(hostAloneDialogRoot, false);
        }

        void OnEnable()
        {
            if (briefingButton != null)
                briefingButton.onClick.AddListener(OnBriefingConfirmed);
            if (gameOverButton != null)
                gameOverButton.onClick.AddListener(OnReturnToLobby);
            if (victoryButton != null)
                victoryButton.onClick.AddListener(OnReturnToLobby);
            if (hostContinueSoloButton != null)
                hostContinueSoloButton.onClick.AddListener(OnHostContinueSoloClicked);
            if (hostCloseRoomButton != null)
                hostCloseRoomButton.onClick.AddListener(OnHostCloseRoomClicked);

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
            PlayerVisibilityController.OnActivePlayersChanged += RefreshSurvivalUI;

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
            {
                director.StateChanged -= Refresh;
                director.TeammateLeftNotification -= HandleTeammateLeftNotification;
                director.HostAlonePromptRequested -= ShowHostAloneDialog;
            }

            if (briefingButton != null)
                briefingButton.onClick.RemoveListener(OnBriefingConfirmed);
            if (gameOverButton != null)
                gameOverButton.onClick.RemoveListener(OnReturnToLobby);
            if (victoryButton != null)
                victoryButton.onClick.RemoveListener(OnReturnToLobby);
            if (hostContinueSoloButton != null)
                hostContinueSoloButton.onClick.RemoveListener(OnHostContinueSoloClicked);
            if (hostCloseRoomButton != null)
                hostCloseRoomButton.onClick.RemoveListener(OnHostCloseRoomClicked);

            for (int i = 0; i < playerSlotButtons.Length; i++)
            {
                if (playerSlotButtons[i] != null)
                    playerSlotButtons[i].onClick.RemoveAllListeners();
            }

            PlayerSurvivalState.OnAnySurvivalStateChanged -= RefreshSurvivalUI;
            PlayerSpectatorController.OnSpectatorChanged -= RefreshSurvivalUI;
            PlayerVisibilityController.OnActivePlayersChanged -= RefreshSurvivalUI;

            if (teammateToastRoutine != null)
            {
                StopCoroutine(teammateToastRoutine);
                teammateToastRoutine = null;
            }

            hostAloneDialogOpen = false;
            SetActive(hostAloneDialogRoot, false);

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
            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            if (isHost && director != null && director.IsSpawned)
            {
                director.ReturnToLobbyServerRpc();
                return;
            }

            // Clients leave cleanly back to the Multiplayer lobby without pulling the host or teammates.
            _ = SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: true);
        }

        public void OnSpectateSlotClicked(int slotIndex)
        {
            PlayerSpectatorController.LocalSpectator?.SpectateSlot(slotIndex);
        }

        public void OnHostContinueSoloClicked()
        {
            hostAloneDialogOpen = false;
            SetActive(hostAloneDialogRoot, false);
            director?.HostChooseContinueSolo();
            Refresh();
        }

        public void OnHostCloseRoomClicked()
        {
            hostAloneDialogOpen = false;
            SetActive(hostAloneDialogRoot, false);
            if (director != null)
                director.HostChooseCloseRoom();
            else
                _ = SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: true);
        }

        void HandleTeammateLeftNotification(string playerName)
        {
            if (teammateToastRoot != null && teammateToastText != null)
            {
                string displayName = string.IsNullOrWhiteSpace(playerName) ? "Đồng đội" : playerName;
                teammateToastText.text = $"{displayName} đã rời khỏi trận đấu";
                SetActive(teammateToastRoot, true);
                if (teammateToastRoutine != null)
                    StopCoroutine(teammateToastRoutine);
                teammateToastRoutine = StartCoroutine(HideTeammateToastAfterDelay());
            }

            RefreshSurvivalUI();
        }

        IEnumerator HideTeammateToastAfterDelay()
        {
            yield return new WaitForSecondsRealtime(4f);
            SetActive(teammateToastRoot, false);
            teammateToastRoutine = null;
        }

        void ShowHostAloneDialog()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsHost)
                return;

            if (director != null && (director.phase.Value == CombatPhase.GameOver || director.phase.Value == CombatPhase.Victory))
                return;

            hostAloneDialogOpen = true;
            SetActive(hostAloneDialogRoot, true);
            Refresh();
        }

        void TryBind()
        {
            if (director == null)
                director = CombatFloorDirector.Instance;

            if (director == null || !director.IsSpawned)
                return;

            director.StateChanged -= Refresh;
            director.StateChanged += Refresh;
            director.TeammateLeftNotification -= HandleTeammateLeftNotification;
            director.TeammateLeftNotification += HandleTeammateLeftNotification;
            director.HostAlonePromptRequested -= ShowHostAloneDialog;
            director.HostAlonePromptRequested += ShowHostAloneDialog;
            bound = true;
            Refresh();
        }

        void Refresh()
        {
            if (director == null)
                return;

            CombatPhase current = director.phase.Value;
            bool showBriefing = current == CombatPhase.Briefing && !briefingDismissed && !hostAloneDialogOpen;
            bool waitingTeammates = current == CombatPhase.Briefing && briefingDismissed && !hostAloneDialogOpen;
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

            if (current == CombatPhase.GameOver || current == CombatPhase.Victory)
            {
                hostAloneDialogOpen = false;
                SetActive(hostAloneDialogRoot, false);
            }

            SetActive(briefingRoot, showBriefing);
            SetActive(briefingWaitingText != null ? briefingWaitingText.gameObject : null, waitingTeammates);
            SetActive(gameOverRoot, current == CombatPhase.GameOver);
            SetActive(victoryRoot, current == CombatPhase.Victory);
            SetActive(hostAloneDialogRoot, hostAloneDialogOpen);

            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            if (current == CombatPhase.GameOver)
            {
                if (gameOverReasonText != null)
                    gameOverReasonText.text = director.gameOverReason.Value == 2 ? wipeOutReason : timeOutReason;

                SetButtonLabel(gameOverButton, isHost ? defaultGameOverButtonLabel : "Rời phòng");
            }

            if (current == CombatPhase.Victory)
            {
                if (victoryKillsText != null)
                    victoryKillsText.text = string.Format(victoryKillsFormat, director.totalKills.Value);

                if (victoryTimeText != null)
                    victoryTimeText.text = string.Format(victoryTimeFormat, FormatTime(director.totalTime.Value));

                if (victoryPlayerKillsText != null)
                    victoryPlayerKillsText.text = director.playerKillSummary.Value.ToString();

                SetButtonLabel(victoryButton, isHost ? defaultVictoryButtonLabel : "Rời phòng");
            }

            bool modal = showBriefing || hostAloneDialogOpen || current == CombatPhase.GameOver || current == CombatPhase.Victory;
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
            bool missingToast = teammateToastRoot == null || teammateToastText == null;
            bool missingHostDialog = hostAloneDialogRoot == null || hostContinueSoloButton == null || hostCloseRoomButton == null;
            if (!missingBanner && !missingSlots && teamStatusPanelRoot != null && !missingToast && !missingHostDialog)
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

            if (missingToast)
            {
                teammateToastRoot = CreateStretchPanel(canvas.transform, "TeammateLeftToast", new Vector2(0.28f, 0.86f), new Vector2(0.72f, 0.93f));
                Image toastBg = teammateToastRoot.AddComponent<Image>();
                toastBg.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
                teammateToastText = CreateLabel(teammateToastRoot.transform, font, 22, TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.35f));
            }

            if (missingHostDialog)
            {
                hostAloneDialogRoot = CreateStretchPanel(canvas.transform, "HostAloneDialog", new Vector2(0f, 0f), new Vector2(1f, 1f));
                Image dimmer = hostAloneDialogRoot.AddComponent<Image>();
                dimmer.color = new Color(0f, 0f, 0f, 0.65f);

                GameObject card = CreateStretchPanel(hostAloneDialogRoot.transform, "Card", new Vector2(0.28f, 0.32f), new Vector2(0.72f, 0.68f));
                Image cardBg = card.AddComponent<Image>();
                cardBg.color = new Color(0.11f, 0.12f, 0.15f, 0.96f);

                GameObject titleObj = CreateStretchPanel(card.transform, "Title", new Vector2(0.06f, 0.68f), new Vector2(0.94f, 0.92f));
                TMP_Text title = CreateLabel(titleObj.transform, font, 28, TextAlignmentOptions.Center, new Color(1f, 0.82f, 0.3f));
                title.text = "Tất cả đồng đội đã rời khỏi trận đấu";

                GameObject bodyObj = CreateStretchPanel(card.transform, "Body", new Vector2(0.08f, 0.36f), new Vector2(0.92f, 0.66f));
                TMP_Text body = CreateLabel(bodyObj.transform, font, 20, TextAlignmentOptions.Center, Color.white);
                body.text = "Bạn hiện là người duy nhất còn lại trong phòng.\nBạn muốn tiếp tục chơi một mình hay đóng phòng về sảnh?";

                hostContinueSoloButton = CreateActionButton(card.transform, "ContinueSoloButton", font, "Chơi tiếp một mình",
                    new Vector2(0.08f, 0.1f), new Vector2(0.47f, 0.28f), new Color(0.16f, 0.56f, 0.3f, 1f));
                hostCloseRoomButton = CreateActionButton(card.transform, "CloseRoomButton", font, "Đóng phòng & Về sảnh",
                    new Vector2(0.53f, 0.1f), new Vector2(0.92f, 0.28f), new Color(0.68f, 0.2f, 0.2f, 1f));
            }
        }

        static Button CreateActionButton(Transform parent, string name, TMP_FontAsset font, string labelText, Vector2 anchorMin, Vector2 anchorMax, Color bgColor)
        {
            GameObject go = CreateStretchPanel(parent, name, anchorMin, anchorMax);
            Image image = go.AddComponent<Image>();
            image.color = bgColor;
            Button button = go.AddComponent<Button>();
            TMP_Text label = CreateLabel(go.transform, font, 20, TextAlignmentOptions.Center, Color.white);
            label.text = labelText;
            return button;
        }

        static string GetButtonLabel(Button button)
        {
            if (button == null)
                return null;

            TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
            return tmp != null ? tmp.text : null;
        }

        static void SetButtonLabel(Button button, string text)
        {
            if (button == null || string.IsNullOrEmpty(text))
                return;

            TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
                tmp.text = text;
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
