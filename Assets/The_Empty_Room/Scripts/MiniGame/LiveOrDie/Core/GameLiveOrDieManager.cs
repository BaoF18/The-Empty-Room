using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;
using TER.RunEnd;

public class GameLiveOrDieManager : MonoBehaviour
{
    private static bool skipRuleIntroAfterDeath = false;

    /// <summary>
    /// True after the player dies inside LiveOrDie so respawns/reloads skip the rule intro
    /// and resume the lingering countdown immediately.
    /// </summary>
    public static bool ShouldSkipRuleIntroOnRespawn => skipRuleIntroAfterDeath;

    public static void MarkSkipRuleIntroOnNextLoad()
    {
        skipRuleIntroAfterDeath = true;
    }

    public static void ClearRuleIntroSkipFlag()
    {
        skipRuleIntroAfterDeath = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticLiveOrDieState()
    {
        skipRuleIntroAfterDeath = false;
    }

    private enum HudVisualState
    {
        None,
        Intro,
        PausedReading,
        TimerSafe,
        TimerWarning,
        TimerCritical,
        Hunted
    }

    [Header("Rules & Triggers")]
    public AudioClip audioRuleIntro;
    public GameObject triggerRuleObject;
    public float maxConnectionDistance = 15f;
    [Header("Game State")]
    public bool isGameActive = false;

    [Header("Lighting System")]
    public List<Light> lightsToTurnOn = new List<Light>();

    public AudioSource audioSource;

    [Header("Victory & Timer Audio")]
    public AudioClip audioVictory;
    public AudioClip audioTenSecondsLeft;

    [Header("Door Audio (Shared Across All Maze Doors)")]
    [Tooltip("3D sound played whenever the player opens a maze door.")]
    public AudioClip doorOpenSound;
    [Tooltip("3D sound played when the previous room door slams shut behind the player.")]
    public AudioClip doorSlamSound;
    [Tooltip("Optional separate clip for Josephus distant exit locking (falls back to Door Slam Sound if empty).")]
    public AudioClip josephusLockSound;
    [Range(0f, 1f)]
    public float doorSfxVolume = 1f;
    [Tooltip("Play a subtle distant echo slam when Josephus seals an outer exit door.")]
    public bool playJosephusDistantSlam = true;
    [Min(0f)]
    [Tooltip("Delay (seconds) after room transition so the distant Josephus lock sound does not overlap the room door slamming right behind you.")]
    public float josephusSlamDelay = 0.35f;
    [Range(0f, 1f)]
    public float josephusSlamVolume = 0.45f;
    [Range(0.5f, 1.5f)]
    public float josephusSlamPitch = 0.82f;

    [Header("Lingering Countdown Ambience OST")]
    [Tooltip("Ticking ambience OST played in sync with the lingering countdown clock.")]
    public AudioClip lingeringAmbienceOst;
    [Tooltip("Optional dedicated AudioSource for the lingering OST (auto-created if left empty so it never collides with intro/victory clips).")]
    public AudioSource lingeringAudioSource;
    public AudioType lingeringAudioType = AudioType.Ambient;
    [Range(0f, 1f)]
    public float lingeringOstVolume = 1f;
    [Tooltip("Restart OST from sample 0 on the DSP clock each time the player enters a new room so the ticking stays 1:1 with the 30s countdown.")]
    public bool restartOstOnRoomTransition = true;
    [Min(1f)]
    [Tooltip("Seconds allowed per room before the player enters HUNTED (lingering) state.")]
    public float roomStayDuration = 30f;

    [Header("Dynamic Audio Stitching")]
    public AudioClip audioMonsterCountBase;
    public AudioClip[] numberAudios;
    public AudioClip audioRemainingDoorsBase;

    [Header("References")]
    public AudioLiveOrDieManager audioSystem;
    public MonsterLiveOrDieManager monsterManager;

    [Header("Player State")]
    public RoomNode currentRoom;
    private float playerStayTimer = 0f;
    private bool hasWarned10Sec = false;
    private double lingeringTimerDspStart = 0d;
    private bool hasSyncedDspClock = false;
    private bool isLingeringPausedByTimeScale = false;
    private double pauseStartedDsp = 0d;

    /// <summary>
    /// Current elapsed seconds in the active room, locked to the audio DSP clock when the lingering OST is playing.
    /// </summary>
    public float PlayerStayElapsed => playerStayTimer;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>();
    [Min(1)]
    [Tooltip("Number of steps to advance before locking the next remaining exit door on each room transition (1 = sequential).")]
    public int josephusStepK = 1;
    private readonly List<DoorController> remainingExitDoors = new List<DoorController>();
    private int josephusCursor = 0;
    private bool josephusPoolInitialized = false;

    [Header("UI System")]
    [SerializeField] private TextMeshProUGUI countdownTextUI;

    // Runtime-styled HUD elements (built cleanly on top of LiveOrDieMinigameScreen)
    private GameObject hudRootPanel;
    private Image hudBorderImage;
    private Image hudBackgroundImage;
    private Image hudAccentBarImage;
    private TextMeshProUGUI hudHeaderText;
    private GameObject hudSkipPromptGroup;
    private Image hudSkipKeycapBg;
    private Image hudSkipKeycapBorder;
    private TextMeshProUGUI hudSkipKeycapText;
    private TextMeshProUGUI hudSkipActionText;
    private GameObject hudProgressGroup;
    private Image hudProgressFillImage;
    private RectTransform hudProgressFillRect;
    private TextMeshProUGUI hudSubStatusText;
    private HudVisualState lastHudState = HudVisualState.None;
    private int lastDisplayedSeconds = -1;

    private RunSession subscribedRunSession;
    private PlayerDeathRespawnHandler subscribedRespawnHandler;

    // Using a raw list instead of a Dictionary to prevent mathematical coordinate overlapping issues
    [HideInInspector]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
        AudioManager.RegisterManagedSource(audioSource, AudioType.SFX);

        if (triggerRuleObject != null)
        {
            AudioSource[] ruleSources = triggerRuleObject.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < ruleSources.Length; i++)
            {
                AudioManager.RegisterManagedSource(ruleSources[i], AudioType.Voice);
            }
        }

        PreloadLingeringOst();
        LocateCountdownUI();
        InitializeMazeGrid();
        InitializeMonstersManager();
        RegisterRemainingSceneAudioSources();
        SubscribeDeathAndRespawnEvents();

        if (currentRoom != null)
        {
            UpdateBFSScreens();
        }

        if (skipRuleIntroAfterDeath)
        {
            SkipRuleTriggerAndStartImmediately();
        }
    }

    private void OnDisable()
    {
        UnsubscribeDeathAndRespawnEvents();
        StopLingeringOst();
    }

    private void SubscribeDeathAndRespawnEvents()
    {
        subscribedRunSession = RunSession.Instance ?? FindFirstObjectByType<RunSession>();
        if (subscribedRunSession != null)
        {
            subscribedRunSession.Ended -= HandleRunEnded;
            subscribedRunSession.Ended += HandleRunEnded;
        }

        subscribedRespawnHandler = FindFirstObjectByType<PlayerDeathRespawnHandler>();
        if (subscribedRespawnHandler != null)
        {
            subscribedRespawnHandler.OnPlayerRespawned.RemoveListener(ResumeCountdownAfterRespawn);
            subscribedRespawnHandler.OnPlayerRespawned.AddListener(ResumeCountdownAfterRespawn);
        }
    }

    private void UnsubscribeDeathAndRespawnEvents()
    {
        if (subscribedRunSession != null)
        {
            subscribedRunSession.Ended -= HandleRunEnded;
            subscribedRunSession = null;
        }

        if (subscribedRespawnHandler != null)
        {
            subscribedRespawnHandler.OnPlayerRespawned.RemoveListener(ResumeCountdownAfterRespawn);
            subscribedRespawnHandler = null;
        }
    }

    private void HandleRunEnded(string _)
    {
        MarkSkipRuleIntroOnNextLoad();
        StopLingeringOst();
    }

    /// <summary>
    /// Resumes the lingering countdown immediately after an in-place respawn without replaying rule audio.
    /// </summary>
    public void ResumeCountdownAfterRespawn()
    {
        MarkSkipRuleIntroOnNextLoad();
        StopAndDisableRuleTriggers();
        isGameActive = true;
        SetCurrentRoomDoorsLocked(false);
        ResetAndStartLingeringTimer(forceRestartAudio: true);
        Debug.Log("<color=green>LIVE OR DIE RESPAWN: Skipped rule intro and resumed lingering countdown.</color>");
    }

    private void SkipRuleTriggerAndStartImmediately()
    {
        StopAndDisableRuleTriggers();
        StartGameAfterIntro();
        Debug.Log("<color=green>LIVE OR DIE RETRY: Skipped rule intro after previous death and started lingering countdown.</color>");
    }

    private void StopAndDisableRuleTriggers()
    {
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.Stop();
        }

        if (audioSystem != null && audioSystem.TryGetComponent<AudioSource>(out AudioSource sysAudio))
        {
            sysAudio.Stop();
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopVoice();
        }

        if (triggerRuleObject != null)
        {
            AudioSource[] triggerAudios = triggerRuleObject.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < triggerAudios.Length; i++)
            {
                if (triggerAudios[i] != null) triggerAudios[i].Stop();
            }
            triggerRuleObject.SetActive(false);
        }

        RuleTrigger[] triggers = FindObjectsByType<RuleTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i] != null)
            {
                if (triggers[i].audioSource != null) triggers[i].audioSource.Stop();
                Destroy(triggers[i].gameObject);
            }
        }
    }

    private void Update()
    {
        HandleIntroSkip(); // TÍNH NĂNG SKIP ĐƯỢC THÊM VÀO ĐÂY
        HandlePlayerIdleTimer();
    }

    /// <summary>
    /// Listens for player input to skip the introductory rules and force-start the game.
    /// </summary>
    private void HandleIntroSkip()
    {
        if (!isGameActive && !PlayerInteractionLock.IsBusy)
        {
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return))
            {
                Debug.Log("<color=yellow>INTRO SKIPPED by player! Forcing game start.</color>");

                StopAndDisableRuleTriggers();
                StartGameAfterIntro();
            }
        }
    }

    /// <summary>
    /// Dynamically locates the TextMeshPro UI component for the countdown timer and upgrades
    /// LiveOrDieMinigameScreen into a sleek top-center tactical HUD panel with progress bar and keycap prompt.
    /// </summary>
    private void LocateCountdownUI()
    {
        Canvas targetCanvas = null;

        if (countdownTextUI != null)
        {
            targetCanvas = countdownTextUI.GetComponentInParent<Canvas>();
        }
        else
        {
            GameObject minigameScreen = GameObject.Find("LiveOrDieMinigameScreen");
            if (minigameScreen != null)
            {
                targetCanvas = minigameScreen.GetComponent<Canvas>();
                Transform[] allChildren = minigameScreen.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < allChildren.Length; i++)
                {
                    if (allChildren[i].name == "Countdown")
                    {
                        countdownTextUI = allChildren[i].GetComponent<TextMeshProUGUI>();
                        break;
                    }
                }
            }
        }

        if (targetCanvas == null)
        {
            targetCanvas = CreateFallbackHudCanvas();
        }
        else
        {
            ConfigureHudCanvasScaler(targetCanvas.gameObject);
        }

        if (countdownTextUI == null)
        {
            GameObject textGo = new GameObject("Countdown");
            textGo.transform.SetParent(targetCanvas.transform, false);
            countdownTextUI = textGo.AddComponent<TextMeshProUGUI>();
        }

        BuildStyledLiveOrDieHud(targetCanvas, countdownTextUI);
    }

    private static Canvas CreateFallbackHudCanvas()
    {
        GameObject canvasGo = new GameObject("LiveOrDieMinigameScreen");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        ConfigureHudCanvasScaler(canvasGo);
        canvasGo.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private static void ConfigureHudCanvasScaler(GameObject canvasGo)
    {
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = canvasGo.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
    }

    private void BuildStyledLiveOrDieHud(Canvas canvas, TextMeshProUGUI mainText)
    {
        if (canvas == null || mainText == null)
            return;

        if (hudRootPanel != null)
            return;

        TMP_FontAsset sharedFont = mainText.font != null ? mainText.font : TMP_Settings.defaultFontAsset;

        // Outer border frame anchored cleanly at top-center so it never overlaps health/missions/hotbar.
        hudRootPanel = new GameObject("LiveOrDieHudPanel");
        hudRootPanel.layer = canvas.gameObject.layer;
        hudRootPanel.transform.SetParent(canvas.transform, false);

        RectTransform panelRect = hudRootPanel.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 1f);
        panelRect.anchorMax = new Vector2(0.5f, 1f);
        panelRect.pivot = new Vector2(0.5f, 1f);
        panelRect.anchoredPosition = new Vector2(0f, -24f);
        panelRect.sizeDelta = new Vector2(460f, 124f);

        hudBorderImage = hudRootPanel.AddComponent<Image>();
        hudBorderImage.color = new Color(0.95f, 0.72f, 0.29f, 0.72f);
        hudBorderImage.raycastTarget = false;

        Shadow panelShadow = hudRootPanel.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
        panelShadow.effectDistance = new Vector2(0f, -6f);

        // Inner dark glass backdrop inset 2px to create a sharp 2px border without external textures.
        GameObject bgGo = new GameObject("Backdrop");
        bgGo.layer = canvas.gameObject.layer;
        bgGo.transform.SetParent(hudRootPanel.transform, false);
        RectTransform bgRect = bgGo.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(2f, 2f);
        bgRect.offsetMax = new Vector2(-2f, -2f);

        hudBackgroundImage = bgGo.AddComponent<Image>();
        hudBackgroundImage.color = new Color(0.043f, 0.055f, 0.075f, 0.88f);
        hudBackgroundImage.raycastTarget = false;

        // Slim top accent bar inside the panel.
        GameObject accentGo = new GameObject("TopAccentBar");
        accentGo.layer = canvas.gameObject.layer;
        accentGo.transform.SetParent(bgGo.transform, false);
        RectTransform accentRect = accentGo.AddComponent<RectTransform>();
        accentRect.anchorMin = new Vector2(0f, 1f);
        accentRect.anchorMax = new Vector2(1f, 1f);
        accentRect.pivot = new Vector2(0.5f, 1f);
        accentRect.anchoredPosition = Vector2.zero;
        accentRect.sizeDelta = new Vector2(0f, 3f);

        hudAccentBarImage = accentGo.AddComponent<Image>();
        hudAccentBarImage.color = new Color(0.95f, 0.72f, 0.29f, 1f);
        hudAccentBarImage.raycastTarget = false;

        // Eyebrow header label ("AUDIO BRIEFING" / "ROOM LINGERING TIMER" / "TIME EXPIRED").
        GameObject headerGo = new GameObject("HeaderLabel");
        headerGo.layer = canvas.gameObject.layer;
        headerGo.transform.SetParent(bgGo.transform, false);
        hudHeaderText = headerGo.AddComponent<TextMeshProUGUI>();
        RectTransform headerRect = hudHeaderText.rectTransform;
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = new Vector2(0f, -11f);
        headerRect.sizeDelta = new Vector2(-28f, 22f);

        if (sharedFont != null) hudHeaderText.font = sharedFont;
        hudHeaderText.fontSize = 14f;
        hudHeaderText.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        hudHeaderText.characterSpacing = 3f;
        hudHeaderText.alignment = TextAlignmentOptions.Center;
        hudHeaderText.raycastTarget = false;

        // Re-parent and style the existing Countdown TextMeshProUGUI as the centerpiece readout.
        mainText.transform.SetParent(bgGo.transform, false);
        RectTransform mainRect = mainText.rectTransform;
        mainRect.anchorMin = new Vector2(0f, 0.5f);
        mainRect.anchorMax = new Vector2(1f, 0.5f);
        mainRect.pivot = new Vector2(0.5f, 0.5f);
        mainRect.anchoredPosition = new Vector2(0f, 2f);
        mainRect.sizeDelta = new Vector2(-24f, 48f);
        mainRect.localScale = Vector3.one;
        mainRect.localRotation = Quaternion.identity;

        mainText.alignment = TextAlignmentOptions.Center;
        mainText.fontStyle = FontStyles.Bold;
        mainText.textWrappingMode = TextWrappingModes.NoWrap;
        mainText.overflowMode = TextOverflowModes.Overflow;
        mainText.raycastTarget = false;

        // Bottom Group A: Intro Skip Keycap Prompt ([Z] SKIP BRIEFING).
        hudSkipPromptGroup = new GameObject("SkipPromptGroup");
        hudSkipPromptGroup.layer = canvas.gameObject.layer;
        hudSkipPromptGroup.transform.SetParent(bgGo.transform, false);
        RectTransform skipRect = hudSkipPromptGroup.AddComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(0.5f, 0f);
        skipRect.anchorMax = new Vector2(0.5f, 0f);
        skipRect.pivot = new Vector2(0.5f, 0f);
        skipRect.anchoredPosition = new Vector2(0f, 12f);
        skipRect.sizeDelta = new Vector2(310f, 28f);

        // Keycap outer border.
        GameObject keycapBorderGo = new GameObject("KeycapBorder");
        keycapBorderGo.layer = canvas.gameObject.layer;
        keycapBorderGo.transform.SetParent(hudSkipPromptGroup.transform, false);
        RectTransform keycapBorderRect = keycapBorderGo.AddComponent<RectTransform>();
        keycapBorderRect.anchorMin = new Vector2(0f, 0.5f);
        keycapBorderRect.anchorMax = new Vector2(0f, 0.5f);
        keycapBorderRect.pivot = new Vector2(0f, 0.5f);
        keycapBorderRect.anchoredPosition = new Vector2(18f, 0f);
        keycapBorderRect.sizeDelta = new Vector2(34f, 26f);

        hudSkipKeycapBorder = keycapBorderGo.AddComponent<Image>();
        hudSkipKeycapBorder.color = new Color(0.96f, 0.75f, 0.30f, 0.95f);
        hudSkipKeycapBorder.raycastTarget = false;

        GameObject keycapInnerGo = new GameObject("KeycapFill");
        keycapInnerGo.layer = canvas.gameObject.layer;
        keycapInnerGo.transform.SetParent(keycapBorderGo.transform, false);
        RectTransform keycapInnerRect = keycapInnerGo.AddComponent<RectTransform>();
        keycapInnerRect.anchorMin = Vector2.zero;
        keycapInnerRect.anchorMax = Vector2.one;
        keycapInnerRect.offsetMin = new Vector2(1.5f, 1.5f);
        keycapInnerRect.offsetMax = new Vector2(-1.5f, -1.5f);

        hudSkipKeycapBg = keycapInnerGo.AddComponent<Image>();
        hudSkipKeycapBg.color = new Color(0.16f, 0.13f, 0.06f, 0.95f);
        hudSkipKeycapBg.raycastTarget = false;

        GameObject keycapTextGo = new GameObject("KeycapText");
        keycapTextGo.layer = canvas.gameObject.layer;
        keycapTextGo.transform.SetParent(keycapInnerGo.transform, false);
        hudSkipKeycapText = keycapTextGo.AddComponent<TextMeshProUGUI>();
        RectTransform keycapTextRect = hudSkipKeycapText.rectTransform;
        keycapTextRect.anchorMin = Vector2.zero;
        keycapTextRect.anchorMax = Vector2.one;
        keycapTextRect.offsetMin = Vector2.zero;
        keycapTextRect.offsetMax = Vector2.zero;

        if (sharedFont != null) hudSkipKeycapText.font = sharedFont;
        hudSkipKeycapText.text = "Z";
        hudSkipKeycapText.fontSize = 15f;
        hudSkipKeycapText.fontStyle = FontStyles.Bold;
        hudSkipKeycapText.color = new Color(1f, 0.87f, 0.52f, 1f);
        hudSkipKeycapText.alignment = TextAlignmentOptions.Center;
        hudSkipKeycapText.raycastTarget = false;

        GameObject skipLabelGo = new GameObject("SkipLabel");
        skipLabelGo.layer = canvas.gameObject.layer;
        skipLabelGo.transform.SetParent(hudSkipPromptGroup.transform, false);
        hudSkipActionText = skipLabelGo.AddComponent<TextMeshProUGUI>();
        RectTransform skipLabelRect = hudSkipActionText.rectTransform;
        skipLabelRect.anchorMin = new Vector2(0f, 0.5f);
        skipLabelRect.anchorMax = new Vector2(1f, 0.5f);
        skipLabelRect.pivot = new Vector2(0f, 0.5f);
        skipLabelRect.anchoredPosition = new Vector2(62f, 0f);
        skipLabelRect.sizeDelta = new Vector2(-68f, 24f);

        if (sharedFont != null) hudSkipActionText.font = sharedFont;
        hudSkipActionText.text = "BỎ QUA LUẬT  <color=#8A95A5><size=82%>(HOẶC ENTER)</size></color>";
        hudSkipActionText.fontSize = 14f;
        hudSkipActionText.fontStyle = FontStyles.Bold;
        hudSkipActionText.characterSpacing = 1.5f;
        hudSkipActionText.color = new Color(0.92f, 0.91f, 0.86f, 0.95f);
        hudSkipActionText.alignment = TextAlignmentOptions.MidlineLeft;
        hudSkipActionText.raycastTarget = false;

        // Bottom Group B: Smooth Lingering Countdown Progress Bar + Sub-status text.
        hudProgressGroup = new GameObject("ProgressGroup");
        hudProgressGroup.layer = canvas.gameObject.layer;
        hudProgressGroup.transform.SetParent(bgGo.transform, false);
        RectTransform progGroupRect = hudProgressGroup.AddComponent<RectTransform>();
        progGroupRect.anchorMin = new Vector2(0f, 0f);
        progGroupRect.anchorMax = new Vector2(1f, 0f);
        progGroupRect.pivot = new Vector2(0.5f, 0f);
        progGroupRect.anchoredPosition = new Vector2(0f, 14f);
        progGroupRect.sizeDelta = new Vector2(-36f, 20f);

        GameObject trackGo = new GameObject("ProgressTrack");
        trackGo.layer = canvas.gameObject.layer;
        trackGo.transform.SetParent(hudProgressGroup.transform, false);
        RectTransform trackRect = trackGo.AddComponent<RectTransform>();
        trackRect.anchorMin = new Vector2(0f, 0.5f);
        trackRect.anchorMax = new Vector2(1f, 0.5f);
        trackRect.pivot = new Vector2(0.5f, 0.5f);
        trackRect.anchoredPosition = Vector2.zero;
        trackRect.sizeDelta = new Vector2(0f, 7f);

        Image trackImage = trackGo.AddComponent<Image>();
        trackImage.color = new Color(1f, 1f, 1f, 0.12f);
        trackImage.raycastTarget = false;

        GameObject fillGo = new GameObject("ProgressFill");
        fillGo.layer = canvas.gameObject.layer;
        fillGo.transform.SetParent(trackGo.transform, false);
        hudProgressFillRect = fillGo.AddComponent<RectTransform>();
        hudProgressFillRect.anchorMin = new Vector2(0f, 0f);
        hudProgressFillRect.anchorMax = new Vector2(1f, 1f);
        hudProgressFillRect.offsetMin = Vector2.zero;
        hudProgressFillRect.offsetMax = Vector2.zero;

        hudProgressFillImage = fillGo.AddComponent<Image>();
        hudProgressFillImage.color = new Color(0.32f, 0.84f, 0.88f, 1f);
        hudProgressFillImage.raycastTarget = false;

        // Compact red alert subtitle shown when HUNTED.
        GameObject subStatusGo = new GameObject("SubStatusText");
        subStatusGo.layer = canvas.gameObject.layer;
        subStatusGo.transform.SetParent(bgGo.transform, false);
        hudSubStatusText = subStatusGo.AddComponent<TextMeshProUGUI>();
        RectTransform subRect = hudSubStatusText.rectTransform;
        subRect.anchorMin = new Vector2(0f, 0f);
        subRect.anchorMax = new Vector2(1f, 0f);
        subRect.pivot = new Vector2(0.5f, 0f);
        subRect.anchoredPosition = new Vector2(0f, 12f);
        subRect.sizeDelta = new Vector2(-24f, 20f);

        if (sharedFont != null) hudSubStatusText.font = sharedFont;
        hudSubStatusText.text = "RỜI KHỎI PHÒNG NÀY NGAY LẬP TỨC";
        hudSubStatusText.fontSize = 13f;
        hudSubStatusText.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        hudSubStatusText.characterSpacing = 2.5f;
        hudSubStatusText.color = new Color(1f, 0.55f, 0.55f, 0.95f);
        hudSubStatusText.alignment = TextAlignmentOptions.Center;
        hudSubStatusText.raycastTarget = false;
        hudSubStatusText.gameObject.SetActive(false);

        lastHudState = HudVisualState.None;
        lastDisplayedSeconds = -1;
    }

    /// <summary>
    /// Detects whether rooms have distinct per-room Transform pivots (new map)
    /// versus sharing a collapsed map-origin pivot (legacy map).
    /// </summary>
    private static bool HasDistinctRoomPivots(RoomNode[] rooms)
    {
        if (rooms == null || rooms.Length < 2)
            return false;

        Vector3 firstPivot = rooms[0].transform.position;
        for (int i = 1; i < rooms.Length; i++)
        {
            if (rooms[i] != null && (rooms[i].transform.position - firstPivot).sqrMagnitude > 1f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Scans the map, initializes hex coordinates for AI, and automatically links rooms.
    /// Uses exact per-room Transform pivots when available, falling back to mesh bounds center on legacy maps.
    /// </summary>
    private void InitializeMazeGrid()
    {
        RoomNode[] rooms = FindObjectsByType<RoomNode>(FindObjectsSortMode.None);
        allRoomsInMaze = new List<RoomNode>(rooms);
        allExitDoors.Clear();

        bool useRoomPivots = HasDistinctRoomPivots(rooms);

        // Update hex grid coordinates from each room's logical center.
        foreach (var room in rooms)
        {
            Vector3 realCenter = room.GetLogicalCenter(useRoomPivots);
            room.gridCoordinate = HexGridMath.WorldToHex(realCenter);
        }

        // Radar logic: Scan for neighboring rooms with a strict distance threshold
        foreach (var room in rooms)
        {
            foreach (var conn in room.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    RoomNode closestNeighbor = null;
                    float minDistance = float.MaxValue;

                    Renderer doorRender = conn.localDoor.doorObject.GetComponent<Renderer>();
                    Vector3 doorCenter = doorRender != null ? doorRender.bounds.center : conn.localDoor.doorObject.transform.position;

                    foreach (var otherRoom in rooms)
                    {
                        if (otherRoom == room) continue;

                        Vector3 roomCenter = otherRoom.GetLogicalCenter(useRoomPivots);
                        float dist = Vector3.Distance(doorCenter, roomCenter);

                        if (dist < minDistance)
                        {
                            minDistance = dist;
                            closestNeighbor = otherRoom;
                        }
                    }

                    DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();

                    // Secure link ONLY if the closest room is within the strict corridor distance
                    if (closestNeighbor != null && minDistance <= maxConnectionDistance)
                    {
                        conn.connectedRoom = closestNeighbor;
                        if (dc != null)
                        {
                            dc.targetRoom = closestNeighbor;
                            dc.isDoorExit = false;
                        }
                        conn.localDoor.isDoorExit = false;
                    }
                    else
                    {
                        // EXPLICIT NULLIFICATION: Forces the door to face the void
                        conn.connectedRoom = null;
                        conn.localDoor.isDoorExit = true;
                        if (dc != null)
                        {
                            dc.targetRoom = null;
                            dc.isDoorExit = true;

                            // TỰ ĐỘNG GOM VÀO DANH SÁCH JOSEPHUS ĐỂ CHỜ KHÓA
                            if (!allExitDoors.Contains(dc))
                            {
                                allExitDoors.Add(dc);
                            }
                        }
                    }
                }
            }
        }

        InitializeJosephusPool();

        Debug.Log($"<color=cyan>Live Or Die: Grid initialized with {allRoomsInMaze.Count} rooms (pivotMode={useRoomPivots}, exits={allExitDoors.Count}). Auto-linking completed!</color>");

        if (currentRoom == null && rooms.Length > 0)
        {
            currentRoom = rooms[0];
        }
    }

    public void InitializeMonstersManager()
    {
        if (monsterManager != null && currentRoom != null)
        {
            monsterManager.InitializeMonsters(allRoomsInMaze, currentRoom);
        }
    }

    /// <summary>
    /// Tracks player idle time. If the game hasn't officially started (during intro), 
    /// pauses the timer and displays the styled audio briefing & skip prompt.
    /// </summary>
    private void HandlePlayerIdleTimer()
    {
        if (hudRootPanel != null && !hudRootPanel.activeSelf)
        {
            hudRootPanel.SetActive(true);
        }

        if (countdownTextUI != null && !countdownTextUI.gameObject.activeSelf)
        {
            countdownTextUI.gameObject.SetActive(true);
        }

        // PAUSE TIMER DURING INTRO & SHOW SKIP PROMPT
        if (!isGameActive)
        {
            UpdateHudForIntro();
            return;
        }

        // Keep DSP-anchored timer and OST cleanly paused while Time.timeScale is 0 (Pause/Settings)
        // or while the player is reading the in-world Rule inspect UI (PlayerInteractionLock.IsBusy).
        bool isPausedByReadingUi = PlayerInteractionLock.IsBusy;
        if (Time.timeScale <= 0f || isPausedByReadingUi)
        {
            if (!isLingeringPausedByTimeScale)
            {
                isLingeringPausedByTimeScale = true;
                pauseStartedDsp = AudioSettings.dspTime;
                if (lingeringAudioSource != null && lingeringAudioSource.isPlaying)
                    lingeringAudioSource.Pause();
            }

            if (isPausedByReadingUi && Time.timeScale > 0f && lastHudState != HudVisualState.PausedReading)
            {
                lastHudState = HudVisualState.PausedReading;
                if (hudHeaderText != null)
                {
                    hudHeaderText.text = "TẠM DỪNG - ĐANG ĐỌC LUẬT";
                    hudHeaderText.color = new Color(0.96f, 0.78f, 0.36f, 1f);
                }
            }
            return;
        }

        if (isLingeringPausedByTimeScale)
        {
            isLingeringPausedByTimeScale = false;
            double pauseDuration = AudioSettings.dspTime - pauseStartedDsp;
            lingeringTimerDspStart += pauseDuration;
            if (lingeringAudioSource != null)
                lingeringAudioSource.UnPause();
        }

        if (hasSyncedDspClock && lingeringAudioSource != null)
        {
            AudioManager.SetManagedSourceVolume(lingeringAudioSource, lingeringOstVolume, lingeringAudioType);
            playerStayTimer = Mathf.Max(0f, (float)(AudioSettings.dspTime - lingeringTimerDspStart));
        }
        else
        {
            playerStayTimer += Time.deltaTime;
        }

        float stayLimit = Mathf.Max(1f, roomStayDuration);
        float remainingTime = Mathf.Max(0f, stayLimit - playerStayTimer);

        UpdateHudForCountdown(remainingTime, stayLimit);

        float warnAt = stayLimit - 10f;
        if (warnAt > 0f && playerStayTimer >= warnAt && playerStayTimer < stayLimit && !hasWarned10Sec)
        {
            hasWarned10Sec = true;
            if (audioTenSecondsLeft != null)
            {
                PlayManagedOneShot2D(audioTenSecondsLeft, AudioType.SFX);
            }
        }
    }

    private void UpdateHudForIntro()
    {
        float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 3.4f);
        Color accent = new Color(0.96f, 0.74f, 0.28f, 1f);

        if (lastHudState != HudVisualState.Intro)
        {
            lastHudState = HudVisualState.Intro;
            lastDisplayedSeconds = -1;

            if (hudHeaderText != null)
            {
                hudHeaderText.text = "HƯỚNG DẪN LUẬT CHƠI";
                hudHeaderText.color = accent;
            }

            if (countdownTextUI != null)
            {
                countdownTextUI.fontSize = 25f;
                countdownTextUI.characterSpacing = 2f;
                countdownTextUI.text = "LẮNG NGHE LUẬT CHƠI";
                countdownTextUI.color = new Color(0.97f, 0.94f, 0.86f, 1f);
            }

            if (hudSkipPromptGroup != null) hudSkipPromptGroup.SetActive(true);
            if (hudProgressGroup != null) hudProgressGroup.SetActive(false);
            if (hudSubStatusText != null) hudSubStatusText.gameObject.SetActive(false);
            if (hudBackgroundImage != null) hudBackgroundImage.color = new Color(0.05f, 0.055f, 0.072f, 0.88f);
        }

        if (hudBorderImage != null)
            hudBorderImage.color = new Color(accent.r, accent.g, accent.b, 0.55f * pulse + 0.2f);
        if (hudAccentBarImage != null)
            hudAccentBarImage.color = new Color(accent.r, accent.g, accent.b, pulse);
        if (hudSkipKeycapBorder != null)
            hudSkipKeycapBorder.color = new Color(accent.r, accent.g, accent.b, 0.65f + 0.35f * pulse);
    }

    private void UpdateHudForCountdown(float remainingTime, float stayLimit)
    {
        float ratio = Mathf.Clamp01(remainingTime / stayLimit);

        if (remainingTime <= 0f)
        {
            float alertPulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
            Color crimson = new Color(1f, 0.22f, 0.22f, 1f);

            if (lastHudState != HudVisualState.Hunted)
            {
                lastHudState = HudVisualState.Hunted;
                lastDisplayedSeconds = 0;

                if (hudHeaderText != null)
                {
                    hudHeaderText.text = "HẾT THỜI GIAN";
                    hudHeaderText.color = crimson;
                }

                if (countdownTextUI != null)
                {
                    countdownTextUI.fontSize = 34f;
                    countdownTextUI.characterSpacing = 4f;
                    countdownTextUI.text = "BỊ SĂN ĐUỔI!";
                    countdownTextUI.color = crimson;
                }

                if (hudSkipPromptGroup != null) hudSkipPromptGroup.SetActive(false);
                if (hudProgressGroup != null) hudProgressGroup.SetActive(false);
                if (hudSubStatusText != null) hudSubStatusText.gameObject.SetActive(true);
            }

            if (hudBorderImage != null)
                hudBorderImage.color = new Color(crimson.r, crimson.g, crimson.b, 0.45f + 0.55f * alertPulse);
            if (hudAccentBarImage != null)
                hudAccentBarImage.color = new Color(crimson.r, crimson.g, crimson.b, 0.65f + 0.35f * alertPulse);
            if (hudBackgroundImage != null)
                hudBackgroundImage.color = new Color(0.11f + 0.08f * alertPulse, 0.025f, 0.03f, 0.90f);
            if (hudSubStatusText != null)
                hudSubStatusText.color = new Color(1f, 0.62f, 0.62f, 0.55f + 0.45f * alertPulse);

            return;
        }

        HudVisualState targetState = remainingTime <= 5f
            ? HudVisualState.TimerCritical
            : (remainingTime <= 10f ? HudVisualState.TimerWarning : HudVisualState.TimerSafe);

        Color accentColor;
        if (targetState == HudVisualState.TimerCritical)
            accentColor = new Color(1f, 0.27f, 0.27f, 1f);
        else if (targetState == HudVisualState.TimerWarning)
            accentColor = new Color(1f, 0.64f, 0.20f, 1f);
        else
            accentColor = new Color(0.32f, 0.84f, 0.88f, 1f);

        int displaySeconds = Mathf.CeilToInt(remainingTime);
        bool stateChanged = lastHudState != targetState;

        if (stateChanged)
        {
            lastHudState = targetState;

            if (hudHeaderText != null)
            {
                hudHeaderText.text = targetState == HudVisualState.TimerSafe
                    ? "THỜI GIAN CÒN LẠI TRONG PHÒNG"
                    : (targetState == HudVisualState.TimerWarning ? "CẢNH BÁO - SANG PHÒNG KHÁC" : "NGUY HIỂM - RỜI PHÒNG NGAY");
                hudHeaderText.color = accentColor;
            }

            if (countdownTextUI != null)
            {
                countdownTextUI.fontSize = 42f;
                countdownTextUI.characterSpacing = 1f;
                countdownTextUI.color = targetState == HudVisualState.TimerSafe
                    ? new Color(0.96f, 0.98f, 1f, 1f)
                    : accentColor;
            }

            if (hudSkipPromptGroup != null) hudSkipPromptGroup.SetActive(false);
            if (hudProgressGroup != null) hudProgressGroup.SetActive(true);
            if (hudSubStatusText != null) hudSubStatusText.gameObject.SetActive(false);
            if (hudBackgroundImage != null) hudBackgroundImage.color = new Color(0.043f, 0.055f, 0.075f, 0.88f);
        }

        if (stateChanged || displaySeconds != lastDisplayedSeconds)
        {
            lastDisplayedSeconds = displaySeconds;
            if (countdownTextUI != null)
            {
                countdownTextUI.text = $"<mspace=0.62em>{displaySeconds:00}</mspace><size=48%><color=#8EA2B5> GIÂY</color></size>";
            }
        }

        if (hudProgressFillRect != null)
        {
            hudProgressFillRect.anchorMax = new Vector2(ratio, 1f);
        }

        float pulseAlpha = targetState == HudVisualState.TimerCritical
            ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f)
            : 0.82f;

        if (hudProgressFillImage != null)
            hudProgressFillImage.color = accentColor;
        if (hudAccentBarImage != null)
            hudAccentBarImage.color = new Color(accentColor.r, accentColor.g, accentColor.b, pulseAlpha);
        if (hudBorderImage != null)
            hudBorderImage.color = new Color(accentColor.r, accentColor.g, accentColor.b, targetState == HudVisualState.TimerSafe ? 0.50f : pulseAlpha);
    }

    private void PlayManagedOneShot2D(AudioClip clip, AudioType type)
    {
        if (clip == null) return;

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX_2D(clip, 1f, type);
            return;
        }

        if (audioSource != null)
        {
            AudioManager.RegisterManagedSource(audioSource, type);
            audioSource.PlayOneShot(clip);
        }
    }

    /// <summary>
    /// Plays the shared door open SFX in 3D at the interacted door, routed through AudioManager (SFX).
    /// </summary>
    public void PlayDoorOpenSound(Vector3 worldPosition)
    {
        if (doorOpenSound == null) return;
        TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(doorOpenSound, worldPosition, doorSfxVolume, 2.5f, 20f, AudioType.SFX);
    }

    /// <summary>
    /// Plays the shared door slam SFX in 3D when the previous room door seals behind the player.
    /// </summary>
    public void PlayDoorSlamSound(Vector3 worldPosition)
    {
        if (doorSlamSound == null) return;
        TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(doorSlamSound, worldPosition, doorSfxVolume, 3f, 24f, AudioType.SFX);
    }

    /// <summary>
    /// Plays a delayed, slightly lower-pitched distant slam echo when Josephus locks an outer exit door.
    /// </summary>
    private void PlayJosephusLockSlamSound(Vector3 doorWorldPosition)
    {
        if (!playJosephusDistantSlam) return;
        AudioClip clip = josephusLockSound != null ? josephusLockSound : doorSlamSound;
        if (clip == null) return;

        StartCoroutine(PlayJosephusSlamDelayedRoutine(clip, doorWorldPosition));
    }

    private IEnumerator PlayJosephusSlamDelayedRoutine(AudioClip clip, Vector3 doorWorldPosition)
    {
        if (josephusSlamDelay > 0f)
            yield return new WaitForSeconds(josephusSlamDelay);

        if (clip == null) yield break;

        GameObject tempObj = new GameObject("TempJosephusDoorSlam");
        tempObj.transform.position = doorWorldPosition;
        AudioSource src = tempObj.AddComponent<AudioSource>();
        src.clip = clip;
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0.35f; // Subtle directional cue while remaining audible across the whole maze.
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 8f;
        src.maxDistance = 80f;
        src.dopplerLevel = 0f;
        src.pitch = Mathf.Clamp(josephusSlamPitch, 0.5f, 1.5f);
        AudioManager.RegisterManagedSource(src, AudioType.SFX, Mathf.Clamp01(josephusSlamVolume * doorSfxVolume));
        src.Play();

        float lifeTime = (clip.length / Mathf.Max(0.1f, src.pitch)) + 0.15f;
        Destroy(tempObj, lifeTime);
    }

    /// <summary>
    /// Temporarily locks or unlocks all doors in the current room. 
    /// Used to trap the player during the introductory rules audio.
    /// </summary>
    public void SetCurrentRoomDoorsLocked(bool lockState)
    {
        if (currentRoom == null) return;

        foreach (var conn in currentRoom.connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorObject != null)
            {
                DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
                if (dc != null)
                {
                    dc.isLocked = lockState;

                    // Sync with physical interactable script to update UI prompts ("Cửa đang khóa")
                    var interactable = dc.GetComponent<TER.Doors.DoorInteractable>();
                    if (interactable != null) interactable.Locked = lockState;
                }
            }
        }
    }

    /// <summary>
    /// Officially starts the game loop, unlocking the starting room and starting the 30s timer
    /// synchronized on the audio DSP clock with the lingering ambience OST.
    /// </summary>
    public void StartGameAfterIntro()
    {
        if (isGameActive)
            return;

        isGameActive = true;
        SetCurrentRoomDoorsLocked(false);
        ResetAndStartLingeringTimer(forceRestartAudio: true);
        Debug.Log("<color=green>GAME STARTED: Starting doors unlocked, timer & lingering OST are now ticking in sync!</color>");
    }

    private void PreloadLingeringOst()
    {
        if (lingeringAmbienceOst != null && lingeringAmbienceOst.loadState == AudioDataLoadState.Unloaded)
        {
            lingeringAmbienceOst.LoadAudioData();
        }
    }

    private void EnsureLingeringAudioSource()
    {
        if (lingeringAudioSource != null)
        {
            AudioManager.RegisterManagedSource(lingeringAudioSource, lingeringAudioType, lingeringOstVolume);
            return;
        }

        GameObject ostChild = new GameObject("LingeringOstAudioSource");
        ostChild.transform.SetParent(transform, false);
        lingeringAudioSource = ostChild.AddComponent<AudioSource>();
        lingeringAudioSource.playOnAwake = false;
        lingeringAudioSource.loop = true;
        lingeringAudioSource.spatialBlend = 0f;
        AudioManager.RegisterManagedSource(lingeringAudioSource, lingeringAudioType, lingeringOstVolume);
    }

    private float ResolveLingeringVolume()
    {
        return Mathf.Clamp01(lingeringOstVolume) * AudioManager.GetChannelVolume(lingeringAudioType);
    }

    private void ResetAndStartLingeringTimer(bool forceRestartAudio)
    {
        playerStayTimer = 0f;
        hasWarned10Sec = false;
        isLingeringPausedByTimeScale = false;

        if (lingeringAmbienceOst == null)
        {
            hasSyncedDspClock = false;
            return;
        }

        EnsureLingeringAudioSource();
        if (lingeringAudioSource == null)
        {
            hasSyncedDspClock = false;
            return;
        }

        PreloadLingeringOst();
        AudioManager.SetManagedSourceVolume(lingeringAudioSource, lingeringOstVolume, lingeringAudioType);
        lingeringAudioSource.loop = true;

        if (forceRestartAudio || restartOstOnRoomTransition || !lingeringAudioSource.isPlaying || lingeringAudioSource.clip != lingeringAmbienceOst)
        {
            lingeringAudioSource.Stop();
            lingeringAudioSource.clip = lingeringAmbienceOst;
            lingeringAudioSource.time = 0f;

            // Schedule both playback and countdown origin on the same DSP timestamp so frame spikes never drift the tick.
            double scheduledStart = AudioSettings.dspTime + 0.02d;
            lingeringAudioSource.PlayScheduled(scheduledStart);
            lingeringTimerDspStart = scheduledStart;
        }
        else
        {
            // Keep audio playing continuously while re-anchoring the room timer to the current DSP timestamp.
            lingeringTimerDspStart = AudioSettings.dspTime;
        }

        hasSyncedDspClock = true;
    }

    /// <summary>
    /// Stops the lingering ambience OST cleanly (e.g. on victory, jumpscare, or scene exit).
    /// </summary>
    public void StopLingeringOst()
    {
        hasSyncedDspClock = false;
        isLingeringPausedByTimeScale = false;

        if (lingeringAudioSource != null && lingeringAudioSource.isPlaying)
        {
            lingeringAudioSource.Stop();
        }
    }

    /// <summary>
    /// Initializes the active Josephus elimination pool from all discovered outer exit doors.
    /// </summary>
    private void InitializeJosephusPool()
    {
        remainingExitDoors.Clear();
        josephusCursor = 0;
        josephusPoolInitialized = true;

        if (allExitDoors == null) return;

        foreach (var door in allExitDoors)
        {
            if (door != null && !door.isLocked && !remainingExitDoors.Contains(door))
            {
                remainingExitDoors.Add(door);
            }
        }
    }

    /// <summary>
    /// Locks one remaining exit door per call using the Josephus elimination step
    /// and disables BFS exit status on rooms whose outer exit doors are all sealed.
    /// </summary>
    public void ApplyJosephusLockRule(int stepK)
    {
        TryLockNextExitDoor(stepK);
    }

    private bool TryLockNextExitDoor(int stepK)
    {
        if (!josephusPoolInitialized)
        {
            InitializeJosephusPool();
        }

        if (remainingExitDoors.Count == 0)
        {
            return false;
        }

        int safeStep = Mathf.Max(1, stepK);
        josephusCursor = (josephusCursor + safeStep - 1) % remainingExitDoors.Count;

        DoorController lockedDoor = remainingExitDoors[josephusCursor];
        remainingExitDoors.RemoveAt(josephusCursor);

        if (lockedDoor != null)
        {
            lockedDoor.LockByJosephus();
            RefreshRoomExitStatus(lockedDoor);
            PlayJosephusLockSlamSound(lockedDoor.transform.position);
        }

        if (remainingExitDoors.Count > 0)
        {
            josephusCursor %= remainingExitDoors.Count;
            return false;
        }

        josephusCursor = 0;
        return true;
    }

    /// <summary>
    /// Clears isExitRoom on a room once none of its outer exit doors remain unlocked,
    /// preventing BFS door displays from directing the player toward dead-end exit rooms.
    /// </summary>
    private void RefreshRoomExitStatus(DoorController lockedDoor)
    {
        if (lockedDoor == null) return;

        RoomNode ownerRoom = lockedDoor.currentRoom;
        if (ownerRoom == null && allRoomsInMaze != null)
        {
            foreach (var room in allRoomsInMaze)
            {
                if (room == null) continue;
                foreach (var conn in room.connections)
                {
                    if (conn.localDoor != null && conn.localDoor.doorObject == lockedDoor.gameObject)
                    {
                        ownerRoom = room;
                        break;
                    }
                }
                if (ownerRoom != null) break;
            }
        }

        if (ownerRoom == null || !ownerRoom.isExitRoom) return;

        foreach (var conn in ownerRoom.connections)
        {
            if (conn.localDoor == null || conn.localDoor.doorObject == null) continue;

            DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();
            if (dc != null && dc.isDoorExit && !dc.isLocked)
            {
                return;
            }
        }

        ownerRoom.isExitRoom = false;
    }

    /// <summary>
    /// Triggers when the player fully transitions into a new room (opens the second corridor door).
    /// Seals all doors in the previous room, updates player location, and resets survival rules.
    /// </summary>
    public void OnPlayerEnterNewRoom(RoomNode newRoom)
    {
        // 1. SEAL THE PREVIOUS ROOM: Close all doors in the old room to prevent backtracking
        if (currentRoom != null && currentRoom != newRoom)
        {
            foreach (var conn in currentRoom.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorObject != null)
                {
                    DoorController oldDoor = conn.localDoor.doorObject.GetComponent<DoorController>();
                    if (oldDoor != null)
                    {
                        oldDoor.CloseDoorLogic();
                    }
                }
            }
        }

        // 2. UPDATE PLAYER LOCATION & RESYNC LINGERING TIMER + OST ON THE DSP CLOCK
        currentRoom = newRoom;
        ResetAndStartLingeringTimer(forceRestartAudio: false);

        // 3. LOCK ONE EXIT DOOR BEFORE UPDATING BFS SCREENS SO DEAD ENDS DISPLAY IMMEDIATELY
        bool sealedFinalExit = TryLockNextExitDoor(josephusStepK);

        // 4. ADVANCE MONSTERS & REFRESH BFS SCREENS
        if (monsterManager != null)
        {
            monsterManager.OnPlayerMovedRoom();

            // If the final exit door was just sealed, summon a hunter immediately unless one is already here.
            if (sealedFinalExit && !HasActiveMonsterInRoom(currentRoom))
            {
                monsterManager.TriggerPenaltySpawn();
            }
        }
        else
        {
            UpdateBFSScreens();
        }
    }

    private bool HasActiveMonsterInRoom(RoomNode room)
    {
        if (monsterManager == null || room == null) return false;

        foreach (var monster in monsterManager.activeMonsters)
        {
            if (monster != null && monster.currentRoom == room)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Recalculates shortest paths to exits globally and updates UI text on all doors.
    /// Follows the strict hexagonal maze design rules.
    /// </summary>
    public void UpdateBFSScreens()
    {
        if (allRoomsInMaze == null || allRoomsInMaze.Count == 0) return;

        Dictionary<RoomNode, int> distances = PathfinderLiveOrDie.CalculateDistancesFromExits(allRoomsInMaze);

        foreach (var room in allRoomsInMaze)
        {
            foreach (var conn in room.connections)
            {
                if (conn.localDoor != null && conn.localDoor.doorDistanceText != null)
                {
                    RoomNode targetRoom = conn.connectedRoom;

                    // RULE 1: Outermost doors leading to the void OR manually flagged exits
                    if (targetRoom == null || conn.localDoor.isDoorExit)
                    {
                        DoorController dc = conn.localDoor.doorObject.GetComponent<DoorController>();

                        // Đổi chữ EXIT thành X nếu thuật toán Josephus đã khóa cánh cửa này
                        if (dc != null && dc.isLocked)
                        {
                            conn.localDoor.doorDistanceText.text = "DEAD END";
                        }
                        else
                        {
                            conn.localDoor.doorDistanceText.text = "EXIT";
                        }

                        conn.localDoor.isDoorExit = true;
                        continue;
                    }

                    // RULE 2: Standard corridor doors leading to another room
                    if (distances.TryGetValue(targetRoom, out int displayDist) && displayDist >= 0)
                    {
                        // RULE 3: Apply the monster penalty modifier
                        if (targetRoom.hasMonster)
                        {
                            displayDist -= 1;
                        }

                        displayDist = Mathf.Max(0, displayDist);
                        conn.localDoor.doorDistanceText.text = displayDist.ToString();
                    }
                    else
                    {
                        conn.localDoor.doorDistanceText.text = "X";
                    }
                }
            }
        }
    }

    /// <summary>
    /// Ensures every remaining standalone AudioSource inside the LiveOrDie scene is registered
    /// with AudioManager so UI Settings sliders control all scene audio without leaving stray sources out.
    /// </summary>
    private void RegisterRemainingSceneAudioSources()
    {
        UnityEngine.SceneManagement.Scene activeScene = gameObject.scene;
        Transform audioManagerRoot = AudioManager.Instance != null ? AudioManager.Instance.transform : null;

        AudioSource[] sceneSources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneSources.Length; i++)
        {
            AudioSource src = sceneSources[i];
            if (src == null || src.gameObject.scene != activeScene)
                continue;

            if (audioManagerRoot != null && src.transform.IsChildOf(audioManagerRoot))
                continue;

            if (src.GetComponent<AmbientSoundController>() != null)
                continue;

            if (AudioManager.IsManagedSource(src))
                continue;

            AudioType inferredType = InferSceneAudioType(src);
            AudioManager.RegisterManagedSource(src, inferredType);
        }
    }

    private static AudioType InferSceneAudioType(AudioSource src)
    {
        string objName = src.gameObject.name;
        string clipName = src.clip != null ? src.clip.name : string.Empty;

        if (ContainsIgnoreCase(objName, "voice") || ContainsIgnoreCase(objName, "rule") || ContainsIgnoreCase(clipName, "rule"))
            return AudioType.Voice;

        if (ContainsIgnoreCase(objName, "bgm") || ContainsIgnoreCase(objName, "music") || ContainsIgnoreCase(clipName, "bgm") || ContainsIgnoreCase(clipName, "music"))
            return AudioType.BGM;

        if (ContainsIgnoreCase(objName, "ambient") || ContainsIgnoreCase(objName, "ost") || (src.loop && src.spatialBlend < 0.5f))
            return AudioType.Ambient;

        return AudioType.SFX;
    }

    private static bool ContainsIgnoreCase(string source, string value)
    {
        return !string.IsNullOrEmpty(source)
            && source.IndexOf(value, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Plays the victory audio and loads the target scene after the audio finishes.
    /// </summary>
    public void PlayVictoryAudio()
    {
        StopLingeringOst();

        if (audioVictory != null && audioSource != null)
        {
            AudioManager.RegisterManagedSource(audioSource, AudioType.SFX);
            audioSource.clip = audioVictory;
            audioSource.Play();
            Debug.Log("<color=green>VICTORY AUDIO PLAYING: Awaiting player to jump into the void...</color>");
        }
    }

    private IEnumerator LoadSceneAfterAudioRoutine(float delay)
    {
        yield return new WaitForSeconds(delay);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        GameSceneManager.Load("TestUI");
    }
}