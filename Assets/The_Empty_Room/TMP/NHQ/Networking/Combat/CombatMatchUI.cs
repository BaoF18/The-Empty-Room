using System;
using System.Collections;
using System.Collections.Generic;
using TER.Interaction;
using TER.Player.Core;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.Services;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace TER.Combat
{
    /// <summary>
    /// Hiện HUD và các panel theo phase của CombatFloorDirector,
    /// kèm HUD Sinh tồn (Downed 40s), Chế độ Khán giả (Spectator 1-4) và Thống kê Kill cá nhân.
    /// </summary>
    public class CombatMatchUI : MonoBehaviour
    {
        [Serializable]
        public struct PlayerStatusSlot
        {
            [Tooltip("PlayerNContainer. Hidden when this slot has no player.")]
            public GameObject root;
            [Tooltip("Player name only. The spectated row gets a ▶ prefix.")]
            public TMP_Text nameText;
            [Tooltip("Click target on the row. Keys 1–4 still select a player.")]
            public Button selectButton;
            public GameObject live;
            public GameObject help;
            public GameObject death;
            [Tooltip("Seconds remaining while Help is shown.")]
            public TMP_Text helpTimerText;
        }

        [Header("Director")]
        [Tooltip("Để trống thì tự tìm CombatFloorDirector trong scene.")]
        [SerializeField] private CombatFloorDirector director;

        [Header("HUD (Góc trên trái - GDD Mục 4)")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private TMP_Text hudTimeText;
        [SerializeField] private TMP_Text hudTeamCoinText;
        [SerializeField] private string timeFormat = "Thời gian: {0}";

        [Header("Số quái đã tiêu diệt")]
        [FormerlySerializedAs("hudText")]
        [Tooltip("Kill count. Hidden during GoToElevator once an elevator UI is assigned.")]
        [SerializeField] private TMP_Text hudKillText;
        [SerializeField] private string killFormat = "Số quái đã giết: {0}/{1}";

        [Header("Thang máy")]
        [Tooltip("Elevator UI root. Shown only during GoToElevator.")]
        [SerializeField] private GameObject elevatorPromptRoot;
        [Tooltip("Optional. When assigned, the script writes elevatorPrompt into it.")]
        [SerializeField] private TMP_Text elevatorPromptText;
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
        [Tooltip("Rows Player1–Player4. Assign each container, name, status objects, and select button.")]
        [SerializeField] private PlayerStatusSlot[] playerStatusSlots = new PlayerStatusSlot[4];
        [Tooltip("Shown while the local player looks at a downed teammate. Label text stays as authored.")]
        [SerializeField] private GameObject reviveAimRoot;
        [Tooltip("Shown while the local player is holding revive. Label text stays as authored.")]
        [SerializeField] private GameObject reviveProgressRoot;
        [Tooltip("Receives the percent only, for example 34%.")]
        [SerializeField] private TMP_Text revivePercentText;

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
            SetActive(elevatorPromptRoot, false);
            if (elevatorPromptText != null)
                elevatorPromptText.gameObject.SetActive(false);
            if (hudKillText != null)
                hudKillText.gameObject.SetActive(false);
            HideCustomStatusSlots();
            SetActive(briefingRoot, false);
            SetActive(briefingWaitingText != null ? briefingWaitingText.gameObject : null, false);
            SetActive(gameOverRoot, false);
            SetActive(victoryRoot, false);
            SetActive(downedBannerRoot, false);
            SetActive(spectatorBannerRoot, false);
            SetActive(teamStatusPanelRoot, false);
            SetActive(reviveAimRoot, false);
            SetActive(reviveProgressRoot, false);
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

            BindSpectateClicks();

            PlayerSurvivalState.OnAnySurvivalStateChanged += RefreshSurvivalUI;
            PlayerSpectatorController.OnSpectatorChanged += RefreshSurvivalUI;
            PlayerVisibilityController.OnActivePlayersChanged += RefreshSurvivalUI;

            TryBind();
        }

        void Update()
        {
            if (!bound)
                TryBind();

            if (modalApplied)
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }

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

            UnbindSpectateClicks();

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

            PlayerInteractor.HasCustomReviveAimPanel = false;
            PlayerInteractor.HasCustomReviveProgressPanel = false;
            SetActive(reviveAimRoot, false);
            SetActive(reviveProgressRoot, false);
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
            bool showElevator = current == CombatPhase.GoToElevator;
            // Existing scenes have no elevator UI yet. Keep the prompt on the kill text until one is assigned.
            bool hasElevatorUi = elevatorPromptRoot != null || elevatorPromptText != null;
            bool showKillText = current == CombatPhase.Combat || (showElevator && !hasElevatorUi);

            SetActive(hudRoot, showHud);
            SetActive(elevatorPromptRoot, showElevator);
            if (elevatorPromptText != null)
            {
                elevatorPromptText.gameObject.SetActive(showElevator);
                if (showElevator)
                    elevatorPromptText.text = elevatorPrompt;
            }

            if (hudKillText != null)
                hudKillText.gameObject.SetActive(showHud && showKillText);

            if (showHud)
            {
                string timeLine = string.Format(timeFormat, FormatTime(director.timeLeftSeconds.Value));
                if (hudTimeText != null)
                    hudTimeText.text = timeLine;

                if (hudKillText != null && showKillText)
                {
                    string killLine = showElevator && !hasElevatorUi
                        ? elevatorPrompt
                        : string.Format(killFormat, director.kills.Value, director.requiredKills.Value);
                    hudKillText.text = hudTimeText != null ? killLine : killLine + "\n" + timeLine;
                }

                if (hudTeamCoinText != null)
                    hudTeamCoinText.text = $"Xu đội: {director.teamCoins.Value}";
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
                HideCustomStatusSlots();
                ApplyRevivePanels(null, false);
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

            for (int i = 0; i < snapshots.Count; i++)
            {
                if (snapshots[i].IsBeingSpectated)
                {
                    spectatedName = snapshots[i].DisplayName;
                    break;
                }
            }

            ApplyStatusSlots(snapshots, isLocalDead);

            SetActive(spectatorBannerRoot, isLocalDead);
            if (isLocalDead && spectatorTargetText != null)
            {
                spectatorTargetText.text = string.IsNullOrEmpty(spectatedName)
                    ? "CHẾ ĐỘ KHÁN GIẢ — Giữ góc nhìn tại vị trí tử trận"
                    : $"CHẾ ĐỘ KHÁN GIẢ — Đang xem: {spectatedName} (Nhấn 1–4 hoặc chọn bên cạnh)";
            }

            ApplyRevivePanels(localSurvival, true);
        }

        void ApplyRevivePanels(PlayerSurvivalState localSurvival, bool inMatch)
        {
            bool customAim = inMatch && reviveAimRoot != null;
            bool customProgress = inMatch && reviveProgressRoot != null && revivePercentText != null;
            PlayerInteractor.HasCustomReviveAimPanel = customAim;
            PlayerInteractor.HasCustomReviveProgressPanel = customProgress;

            PlayerInteractor interactor = localSurvival != null
                ? localSurvival.GetComponent<PlayerInteractor>()
                : null;
            float progress = interactor != null ? interactor.CurrentReviveProgress : 0f;
            bool reviving = customProgress && progress > 0.01f;
            bool aiming = customAim && interactor != null && interactor.IsAimingAtDownedTeammate && !reviving;

            SetActive(reviveProgressRoot, reviving);
            if (reviving)
                revivePercentText.text = Mathf.RoundToInt(progress * 100f) + "%";

            SetActive(reviveAimRoot, aiming);
        }

        void HideCustomStatusSlots()
        {
            if (playerStatusSlots == null)
                return;

            for (int i = 0; i < playerStatusSlots.Length; i++)
                SetActive(playerStatusSlots[i].root, false);
        }

        void ApplyStatusSlots(List<PlayerSlotSnapshot> snapshots, bool isLocalDead)
        {
            int count = playerStatusSlots != null ? playerStatusSlots.Length : 0;
            for (int i = 0; i < count; i++)
            {
                PlayerStatusSlot slot = playerStatusSlots[i];
                bool occupied = i < snapshots.Count;
                SetActive(slot.root, occupied);
                if (slot.selectButton != null)
                    slot.selectButton.gameObject.SetActive(occupied);

                if (!occupied)
                    continue;

                PlayerSlotSnapshot snap = snapshots[i];
                if (slot.nameText != null)
                {
                    string name = snap.DisplayName ?? string.Empty;
                    slot.nameText.text = snap.IsBeingSpectated ? "▶ " + name : name;
                }

                bool downed = snap.Status == SurvivalStatus.Downed;
                bool dead = snap.Status == SurvivalStatus.Dead;
                SetActive(slot.live, !downed && !dead);
                SetActive(slot.help, downed);
                SetActive(slot.death, dead);
                if (downed && slot.helpTimerText != null)
                    slot.helpTimerText.text = Mathf.CeilToInt(snap.BleedOutRemaining).ToString();

                if (slot.selectButton != null)
                    slot.selectButton.interactable = isLocalDead && !snap.IsLocal && !dead;
            }
        }

        void BindSpectateClicks()
        {
            if (playerStatusSlots == null)
                return;

            for (int i = 0; i < playerStatusSlots.Length; i++)
            {
                int slotIdx = i;
                Button button = playerStatusSlots[i].selectButton;
                if (button != null)
                    button.onClick.AddListener(() => OnSpectateSlotClicked(slotIdx));
            }
        }

        void UnbindSpectateClicks()
        {
            if (playerStatusSlots == null)
                return;

            for (int i = 0; i < playerStatusSlots.Length; i++)
            {
                Button button = playerStatusSlots[i].selectButton;
                if (button != null)
                    button.onClick.RemoveAllListeners();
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
            bool missingToast = teammateToastRoot == null || teammateToastText == null;
            bool missingHostDialog = hostAloneDialogRoot == null || hostContinueSoloButton == null || hostCloseRoomButton == null;
            if (!missingBanner && !missingToast && !missingHostDialog)
                return;

            TMP_FontAsset font = hudKillText != null ? hudKillText.font : TMP_Settings.defaultFontAsset;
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

            if (missingToast)
            {
                teammateToastRoot = CreateStretchPanel(canvas.transform, "TeammateLeftToast", new Vector2(0.28f, 0.86f), new Vector2(0.72f, 0.93f));
                Image toastBg = teammateToastRoot.AddComponent<Image>();
                toastBg.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
                teammateToastText = CreateLabel(teammateToastRoot.transform, font, 22, TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.35f));
            }

            if (missingHostDialog)
            {
                // Place the modal dialog on its own high-order Canvas so HUD/Crosshair canvases cannot render over it or intercept clicks.
                Canvas dialogCanvas = TER.Interaction.OverlayCanvas.Create("HostAloneDialogCanvas", 200);
                dialogCanvas.transform.SetParent(transform, false);

                hostAloneDialogRoot = CreateStretchPanel(dialogCanvas.transform, "HostAloneDialog", new Vector2(0f, 0f), new Vector2(1f, 1f));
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
            button.targetGraphic = image;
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
