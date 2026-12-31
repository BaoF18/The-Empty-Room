using System.Collections;
using System.Collections.Generic;
using TER.Generator;
using TER.Player.Core;
using TER.RunEnd;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameSceneManager : MonoBehaviour
{
    public static GameSceneManager Instance { get; private set; }

    /// <summary>
    /// True while a scene transition or full-screen busy loading overlay is active.
    /// </summary>
    public bool IsBusyOrLoading => isLoading || isBusyOverlayActive;

    [SerializeField] private CanvasGroup fadeCanvasGroup;
    [SerializeField] private float fadeDuration = 1.0f;
    [SerializeField] private float minimumVisibleTime = 0.5f;

    private bool isLoading;
    private bool isBusyOverlayActive;
    private bool keepOverlayAfterSceneLoad;
    private string keepOverlayStatusMessage;
    private string busyStatusMessage = "Đang tải...";
    private float currentProgress;
    private bool networkHooked;
    private bool networkLocalSceneLoaded;
    private bool networkSyncCompleted;
    private bool networkLoadFinished;
    private string networkTargetSceneName;
    private AsyncOperation networkAsync;
    private Coroutine activeLoadCoroutine;
    private Coroutine busyOverlayCoroutine;
    private NetworkManager hookedManager;
    private NetworkSceneManager hookedSceneManager;
    private Image progressFill;
    private Text progressLabel;
    private static Sprite whiteSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (Instance != null)
            return;

        GameObject root = new GameObject("GameSceneManager");
        root.AddComponent<GameSceneManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureOverlay();
        StartCoroutine(WatchNetworkSceneLoads());
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        UnhookNetworkSceneLoads();
    }

    /// <summary>
    /// Public static entry point to trigger a scene transition.
    /// Routes to the instance coroutine if available; falls back to a direct synchronous load.
    /// </summary>
    public static void Load(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return;

        if (Instance != null)
        {
            Instance.LoadScene(sceneName);
            return;
        }

        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// Displays the existing loading overlay for non-scene async operations (e.g. creating a room)
    /// while blocking UI raycasts to prevent double-click spam.
    /// </summary>
    public static void ShowLoadingOverlay(string statusMessage = "Đang tải...")
    {
        if (!Application.isPlaying)
            return;

        if (Instance == null)
            EnsureInstance();

        if (Instance != null)
            Instance.ShowBusyOverlay(statusMessage);
    }

    /// <summary>
    /// Hides the loading overlay previously opened via <see cref="ShowLoadingOverlay"/>.
    /// Does not interfere if an actual scene transition is currently running.
    /// </summary>
    public static void HideLoadingOverlay()
    {
        if (Instance != null)
            Instance.HideBusyOverlay();
    }

    /// <summary>
    /// Shows the existing FadeCanvas loading overlay with an animated progress readout.
    /// </summary>
    public void ShowBusyOverlay(string statusMessage = "Đang tải...", float fadeInSeconds = 0.15f)
    {
        if (isLoading)
            return;

        if (fadeCanvasGroup == null)
            EnsureOverlay();
        if (fadeCanvasGroup == null)
            return;

        if (busyOverlayCoroutine != null)
        {
            StopCoroutine(busyOverlayCoroutine);
            busyOverlayCoroutine = null;
        }

        isBusyOverlayActive = true;
        fadeCanvasGroup.blocksRaycasts = true;
        fadeCanvasGroup.interactable = true;
        busyOverlayCoroutine = StartCoroutine(BusyOverlayShowRoutine(statusMessage, fadeInSeconds));
    }

    /// <summary>
    /// Smoothly hides the busy loading overlay unless a full scene load has taken over.
    /// </summary>
    public void HideBusyOverlay(float fadeOutSeconds = 0.15f)
    {
        keepOverlayAfterSceneLoad = false;
        keepOverlayStatusMessage = null;

        if (!isBusyOverlayActive && busyOverlayCoroutine == null)
            return;

        if (busyOverlayCoroutine != null)
        {
            StopCoroutine(busyOverlayCoroutine);
            busyOverlayCoroutine = null;
        }

        isBusyOverlayActive = false;

        if (isLoading || fadeCanvasGroup == null)
            return;

        busyOverlayCoroutine = StartCoroutine(BusyOverlayHideRoutine(fadeOutSeconds));
    }

    /// <summary>
    /// Prepares the persistent loading overlay right before calling NetworkManager.SceneManager.LoadScene
    /// so there is no black flash or progress jump-back when the Netcode Load event fires.
    /// </summary>
    public static void BeginNetworkSceneTransition(string sceneName, string statusMessage = "Đang tải màn chơi...")
    {
        if (!Application.isPlaying)
            return;

        MapSyncManager.ResetMapReadyState();

        if (Instance == null)
            EnsureInstance();

        if (Instance != null)
            Instance.PrepareNetworkTransition(sceneName, statusMessage);
    }

    public void PrepareNetworkTransition(string sceneName, string statusMessage = "Đang tải màn chơi...")
    {
        networkTargetSceneName = sceneName;
        networkLocalSceneLoaded = false;
        networkSyncCompleted = false;
        networkLoadFinished = false;
        MapSyncManager.ResetMapReadyState();

        if (isLoading)
            return;

        if (isBusyOverlayActive)
        {
            busyStatusMessage = string.IsNullOrWhiteSpace(statusMessage) ? "Đang tải màn chơi..." : statusMessage.Trim();
            SetProgress(Mathf.Max(currentProgress, 0.12f), busyStatusMessage + " " + Mathf.RoundToInt(Mathf.Max(currentProgress, 0.12f) * 100f) + "%");
            return;
        }

        ShowBusyOverlay(statusMessage, 0.15f);
    }

    private void StopBusyOverlayForSceneLoad()
    {
        if (busyOverlayCoroutine != null)
        {
            StopCoroutine(busyOverlayCoroutine);
            busyOverlayCoroutine = null;
        }

        isBusyOverlayActive = false;
    }

    private IEnumerator BusyOverlayShowRoutine(string statusMessage, float fadeInSeconds)
    {
        busyStatusMessage = string.IsNullOrWhiteSpace(statusMessage) ? "Đang tải..." : statusMessage.Trim();
        float startAlpha = fadeCanvasGroup != null ? fadeCanvasGroup.alpha : 0f;
        float fadeElapsed = 0f;
        float progressElapsed = 0f;
        float startProgress = startAlpha > 0.1f ? Mathf.Clamp(currentProgress, 0.05f, 0.85f) : 0.05f;

        SetProgress(startProgress, busyStatusMessage + " " + Mathf.RoundToInt(startProgress * 100f) + "%");

        while (isBusyOverlayActive && !isLoading)
        {
            float dt = Time.unscaledDeltaTime;
            progressElapsed += dt;

            if (fadeCanvasGroup != null && fadeCanvasGroup.alpha < 1f)
            {
                if (fadeInSeconds <= 0f)
                {
                    fadeCanvasGroup.alpha = 1f;
                }
                else
                {
                    fadeElapsed += dt;
                    fadeCanvasGroup.alpha = Mathf.Lerp(startAlpha, 1f, Mathf.Clamp01(fadeElapsed / fadeInSeconds));
                }
            }

            // Asymptotically approach 90% so the bar keeps moving smoothly while waiting on network APIs.
            float progress = Mathf.Max(startProgress, 0.05f + 0.85f * (1f - Mathf.Exp(-progressElapsed * 0.85f)));
            SetProgress(progress, busyStatusMessage + " " + Mathf.RoundToInt(progress * 100f) + "%");
            yield return null;
        }

        busyOverlayCoroutine = null;
    }

    private IEnumerator BusyOverlayHideRoutine(float fadeOutSeconds)
    {
        yield return Fade(0f, fadeOutSeconds);
        if (fadeCanvasGroup != null && !isLoading && !isBusyOverlayActive)
            fadeCanvasGroup.interactable = false;

        busyOverlayCoroutine = null;
    }

    /// <summary>
    /// Instance-level guard that starts the async scene-load coroutine.
    /// Prevents overlapping loads by checking the <c>isLoading</c> flag.
    /// </summary>
    public void LoadScene(string sceneName)
    {
        if (isLoading || string.IsNullOrWhiteSpace(sceneName))
            return;

        StopBusyOverlayForSceneLoad();
        keepOverlayAfterSceneLoad = false;
        keepOverlayStatusMessage = null;
        isLoading = true;
        activeLoadCoroutine = StartCoroutine(LoadSceneRoutine(sceneName));
    }

    /// <summary>
    /// Cancels any stalled network scene-load overlay (e.g. when the host disconnects mid-transition)
    /// and immediately starts loading the requested local scene.
    /// </summary>
    public void ForceLoadScene(string sceneName)
    {
        ForceLoadSceneInternal(sceneName, keepOverlay: false, overlayStatus: null);
    }

    /// <summary>
    /// Loads the target scene while keeping the solid loading overlay opaque after activation,
    /// handing off seamlessly to the busy overlay until the target scene calls <see cref="HideLoadingOverlay"/>.
    /// Prevents intermediate panels (e.g. LobbyPanel) from flashing before auto-join finishes.
    /// </summary>
    public void ForceLoadSceneKeepingOverlay(string sceneName, string statusMessage = "Đang vào phòng...")
    {
        ForceLoadSceneInternal(sceneName, keepOverlay: true, overlayStatus: statusMessage);
    }

    private void ForceLoadSceneInternal(string sceneName, bool keepOverlay, string overlayStatus)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return;

        StopBusyOverlayForSceneLoad();
        if (activeLoadCoroutine != null)
        {
            StopCoroutine(activeLoadCoroutine);
            activeLoadCoroutine = null;
        }

        networkAsync = null;
        networkLoadFinished = false;
        keepOverlayAfterSceneLoad = keepOverlay;
        keepOverlayStatusMessage = overlayStatus;
        isLoading = true;
        activeLoadCoroutine = StartCoroutine(LoadSceneRoutine(sceneName));
    }

    /// <summary>
    /// Core scene-transition coroutine:
    /// 1. Fades screen to black.
    /// 2. Detaches the Player from its current scene hierarchy and marks it
    ///    DontDestroyOnLoad so it survives the scene unload.
    /// 3. Loads the target scene asynchronously, holding activation until the
    ///    minimum visible time has elapsed.
    /// 4. Activates the new scene, then calls <see cref="SettleLoadedPlayer"/>
    ///    to reposition the carried player at the spawn point.
    /// 5. Waits for the world generator (if any), then fades back in.
    /// </summary>
    private IEnumerator LoadSceneRoutine(string sceneName)
    {
        SetProgress(0f, null);
        yield return Fade(1f);

        // Disabled: Do not detach or carry the player across the scene boundary.
        // GameObject player = GameObject.FindGameObjectWithTag("Player");
        // if (player != null)
        // {
        //     player.transform.SetParent(null);
        //     DontDestroyOnLoad(player);
        // }

        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(sceneName);
        if (asyncLoad == null)
        {
            Debug.LogError("Không load được scene: " + sceneName);
            yield return Fade(0f);
            isLoading = false;
            yield break;
        }

        // Hold scene activation until loading is visually complete.
        asyncLoad.allowSceneActivation = false;
        float elapsed = 0f;

        while (asyncLoad.progress < 0.9f)
        {
            elapsed += Time.unscaledDeltaTime;
            SetProgress(asyncLoad.progress / 0.9f, null);
            yield return null;
        }

        SetProgress(1f, null);
        while (elapsed < minimumVisibleTime)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        // Allow Unity to fully switch to the new scene.
        asyncLoad.allowSceneActivation = true;
        while (!asyncLoad.isDone)
            yield return null;

        // Disabled: Do not settle/reposition carried player; still finish RunRestart state.
        // SettleLoadedPlayer(player);
        RunRestart.Finish();
        yield return WaitForWorldReady();

        if (keepOverlayAfterSceneLoad)
        {
            string handoffMessage = string.IsNullOrWhiteSpace(keepOverlayStatusMessage)
                ? "Đang tải..."
                : keepOverlayStatusMessage;
            keepOverlayAfterSceneLoad = false;
            keepOverlayStatusMessage = null;
            activeLoadCoroutine = null;
            isLoading = false;
            ShowBusyOverlay(handoffMessage, fadeInSeconds: 0f);
            yield break;
        }

        yield return Fade(0f);
        activeLoadCoroutine = null;
        isLoading = false;
    }

    private IEnumerator WatchNetworkSceneLoads()
    {
        while (true)
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkSceneManager sceneMgr = manager != null ? manager.SceneManager : null;
            if (manager != null && sceneMgr != null && (manager != hookedManager || sceneMgr != hookedSceneManager))
            {
                UnhookNetworkSceneLoads();
                sceneMgr.OnSceneEvent += OnNetworkSceneEvent;
                hookedManager = manager;
                hookedSceneManager = sceneMgr;
                networkHooked = true;
            }
            else if (sceneMgr == null && hookedSceneManager != null)
            {
                UnhookNetworkSceneLoads();
            }

            yield return null;
        }
    }

    private void UnhookNetworkSceneLoads()
    {
        if (hookedSceneManager != null)
        {
            hookedSceneManager.OnSceneEvent -= OnNetworkSceneEvent;
        }

        hookedSceneManager = null;
        hookedManager = null;
        networkHooked = false;
    }

    private void OnNetworkSceneEvent(SceneEvent sceneEvent)
    {
        NetworkManager manager = NetworkManager.Singleton;
        bool isLocalClient = manager == null || sceneEvent.ClientId == manager.LocalClientId;

        switch (sceneEvent.SceneEventType)
        {
            case SceneEventType.Load:
                if (!isLocalClient)
                    return;

                MapSyncManager.ResetMapReadyState();
                networkTargetSceneName = sceneEvent.SceneName;
                networkAsync = sceneEvent.AsyncOperation;
                networkLocalSceneLoaded = false;
                networkSyncCompleted = false;
                networkLoadFinished = false;

                if (isLoading)
                    return;

                StopBusyOverlayForSceneLoad();
                isLoading = true;
                activeLoadCoroutine = StartCoroutine(NetworkLoadRoutine());
                break;

            case SceneEventType.LoadComplete:
                if (!isLocalClient)
                    return;

                networkLocalSceneLoaded = true;
                networkAsync = null;
                break;

            case SceneEventType.Synchronize:
                if (!isLocalClient)
                    return;

                networkSyncCompleted = false;
                if (isBusyOverlayActive)
                    busyStatusMessage = "Đang đồng bộ phòng...";
                break;

            case SceneEventType.SynchronizeComplete:
                if (!isLocalClient)
                    return;

                networkSyncCompleted = true;
                break;

            case SceneEventType.LoadEventCompleted:
                networkLocalSceneLoaded = true;
                networkSyncCompleted = true;
                networkLoadFinished = true;
                if (!string.IsNullOrEmpty(sceneEvent.SceneName))
                    networkTargetSceneName = sceneEvent.SceneName;
                break;
        }
    }

    private IEnumerator NetworkLoadRoutine()
    {
        if (fadeCanvasGroup == null)
            EnsureOverlay();

        bool alreadyOpaque = fadeCanvasGroup != null && fadeCanvasGroup.alpha >= 0.95f;
        float initialProgress = alreadyOpaque ? Mathf.Clamp(currentProgress, 0.15f, 0.60f) : 0.10f;

        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.blocksRaycasts = true;
            fadeCanvasGroup.interactable = true;
        }

        SetProgress(initialProgress, "Đang tải bản đồ... " + Mathf.RoundToInt(initialProgress * 100f) + "%");
        if (!alreadyOpaque)
        {
            yield return Fade(1f, 0.2f);
        }

        float elapsed = 0f;
        bool abortedByDisconnect = false;

        // Phase 1: Local async scene loading (10% -> 65%).
        while (!networkLocalSceneLoaded && !networkLoadFinished && elapsed < 60f)
        {
            if (!NetworkSessionActive())
            {
                abortedByDisconnect = true;
                break;
            }

            elapsed += Time.unscaledDeltaTime;
            float sceneNorm = networkAsync != null ? Mathf.Clamp01(networkAsync.progress / 0.9f) : 0f;
            float mapped = Mathf.Lerp(0.15f, 0.65f, sceneNorm);
            float display = Mathf.Max(currentProgress, mapped);
            SetProgress(display, "Đang tải bản đồ... " + Mathf.RoundToInt(display * 100f) + "%");
            yield return null;
        }

        // Phase 2: Wait for Netcode scene synchronization / LoadEventCompleted across clients (65% -> 80%).
        float syncElapsed = 0f;
        while (!abortedByDisconnect && !networkLoadFinished && !networkSyncCompleted && elapsed < 60f)
        {
            if (!NetworkSessionActive())
            {
                abortedByDisconnect = true;
                break;
            }

            elapsed += Time.unscaledDeltaTime;
            syncElapsed += Time.unscaledDeltaTime;
            float mapped = Mathf.Lerp(0.65f, 0.80f, Mathf.Clamp01(syncElapsed / 3f));
            float display = Mathf.Max(currentProgress, mapped);
            SetProgress(display, "Đang đồng bộ dữ liệu mạng... " + Mathf.RoundToInt(display * 100f) + "%");
            yield return null;
        }

        if (abortedByDisconnect)
        {
            yield return Fade(0f, 0.2f);
            if (fadeCanvasGroup != null)
                fadeCanvasGroup.interactable = false;
            networkAsync = null;
            activeLoadCoroutine = null;
            isLoading = false;
            yield break;
        }

        // Phase 3: Wait for MapSyncManager.IsMapReady (procedural maze + items + player spawn) & local PlayerObject (80% -> 98%).
        yield return WaitForMultiplayerMapAndPlayerReady();

        SetProgress(1f, "Sẵn sàng!");
        // Let 1 frame settle after camera & spawn activation so the first visible frame never flickers.
        yield return null;

        while (elapsed < minimumVisibleTime)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return Fade(0f, 0.3f);
        if (fadeCanvasGroup != null)
            fadeCanvasGroup.interactable = false;
        networkAsync = null;
        networkTargetSceneName = null;
        activeLoadCoroutine = null;
        isLoading = false;
    }

    private IEnumerator WaitForMultiplayerMapAndPlayerReady()
    {
        // Give newly loaded scene objects one frame to initialize Awake/OnNetworkSpawn.
        yield return null;

        string activeScene = !string.IsNullOrEmpty(networkTargetSceneName)
            ? networkTargetSceneName
            : SceneManager.GetActiveScene().name;

        bool isLobbyScene = activeScene == "Multiplayer" || activeScene == "Multiplayer 1";
        if (isLobbyScene)
            yield break;

        float elapsed = 0f;
        const float timeout = 25f;

        while (elapsed < timeout)
        {
            if (!NetworkSessionActive())
                yield break;

            MapSyncManager mapSync = FindAnyObjectByType<MapSyncManager>();
            WorldGenerator generator = mapSync == null ? FindAnyObjectByType<WorldGenerator>() : null;

            bool mapReady = mapSync != null
                ? MapSyncManager.IsMapReady
                : (generator == null || generator.IsReady);

            bool playerReady = NetworkManager.Singleton != null
                && NetworkManager.Singleton.LocalClient != null
                && NetworkManager.Singleton.LocalClient.PlayerObject != null;

            if (mapReady && playerReady)
                yield break;

            elapsed += Time.unscaledDeltaTime;
            float mapped = Mathf.Lerp(0.80f, 0.96f, Mathf.Clamp01(elapsed / 4.5f));
            float display = Mathf.Max(currentProgress, mapped);
            SetProgress(display, "Đang dựng map & chuẩn bị nhân vật... " + Mathf.RoundToInt(display * 100f) + "%");
            yield return null;
        }
    }

    private IEnumerator WaitForWorldReady()
    {
        yield return null;

        float elapsed = 0f;
        const float timeout = 20f;
        while (elapsed < timeout)
        {
            WorldGenerator generator = FindAnyObjectByType<WorldGenerator>();
            if (generator == null || generator.IsReady)
                yield break;

            if (!generator.GenerationStarted && !NetworkSessionActive() && elapsed > 0.5f)
                yield break;

            SetProgress(1f, "Đang dựng map...");
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private static bool NetworkSessionActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    /// <summary>
    /// Kept as a public entry point for external callers (e.g. GameOverScreen, SettingMenuController).
    /// Player repositioning is disabled; only signals <see cref="RunRestart"/> completion.
    /// </summary>
    public static void SettleLoadedPlayer(GameObject player = null)
    {
        // Disabled: Do not find or reposition the player across scenes.
        // if (player == null)
        //     player = GameObject.FindGameObjectWithTag("Player");
        //
        // PlacePlayer(player);
        RunRestart.Finish();
    }

    private IEnumerator Fade(float targetAlpha)
    {
        yield return Fade(targetAlpha, fadeDuration);
    }

    private IEnumerator Fade(float targetAlpha, float duration)
    {
        if (fadeCanvasGroup == null)
            yield break;

        fadeCanvasGroup.blocksRaycasts = true;
        float startAlpha = fadeCanvasGroup.alpha;

        if (duration <= 0f)
        {
            fadeCanvasGroup.alpha = targetAlpha;
            fadeCanvasGroup.blocksRaycasts = targetAlpha > 0.01f;
            yield break;
        }

        float time = 0f;
        while (time < duration)
        {
            time += Time.unscaledDeltaTime;
            fadeCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(time / duration));
            yield return null;
        }

        fadeCanvasGroup.alpha = targetAlpha;
        fadeCanvasGroup.blocksRaycasts = targetAlpha > 0.01f;
    }

    private void SetProgress(float progress, string status)
    {
        progress = Mathf.Clamp01(progress);
        currentProgress = progress;
        if (progressFill != null)
            progressFill.rectTransform.anchorMax = new Vector2(Mathf.Max(progress, 0.02f), 1f);

        if (progressLabel == null)
            return;

        if (string.IsNullOrEmpty(status))
            progressLabel.text = "Đang tải... " + Mathf.RoundToInt(progress * 100f) + "%";
        else
            progressLabel.text = status;
    }

    private void EnsureOverlay()
    {
        if (fadeCanvasGroup != null && !fadeCanvasGroup.gameObject.scene.IsValid())
        {
            CanvasGroup copy = Instantiate(fadeCanvasGroup, transform);
            copy.name = "FadeCanvas";
            fadeCanvasGroup = copy;
        }
        else if (fadeCanvasGroup != null && fadeCanvasGroup.transform.parent != transform)
        {
            fadeCanvasGroup.transform.SetParent(transform, false);
        }

        if (fadeCanvasGroup == null)
            fadeCanvasGroup = CreateCanvas();

        RectTransform rect = fadeCanvasGroup.transform as RectTransform;
        if (rect != null)
        {
            rect.localScale = Vector3.one;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        Canvas canvas = fadeCanvasGroup.GetComponent<Canvas>();
        if (canvas != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
        }

        CanvasScaler scaler = fadeCanvasGroup.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = fadeCanvasGroup.gameObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        if (fadeCanvasGroup.GetComponent<GraphicRaycaster>() == null)
            fadeCanvasGroup.gameObject.AddComponent<GraphicRaycaster>();

        fadeCanvasGroup.alpha = 0f;
        fadeCanvasGroup.interactable = false;
        fadeCanvasGroup.blocksRaycasts = false;
        BuildLoadingReadout(fadeCanvasGroup.transform);
    }

    private CanvasGroup CreateCanvas()
    {
        GameObject canvasObject = new GameObject("FadeCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        canvasObject.AddComponent<CanvasScaler>();
        canvasObject.AddComponent<GraphicRaycaster>();

        CanvasGroup group = canvasObject.AddComponent<CanvasGroup>();
        Image backdrop = CreateImage("FadeImage", canvasObject.transform, Color.black);
        RectTransform backdropRect = backdrop.rectTransform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = Vector2.zero;
        backdropRect.offsetMax = Vector2.zero;
        return group;
    }

    private void BuildLoadingReadout(Transform parent)
    {
        Transform existing = parent.Find("LoadingReadout");
        if (existing != null)
        {
            progressFill = existing.Find("Bar/Fill").GetComponent<Image>();
            progressLabel = existing.Find("Label").GetComponent<Text>();
            return;
        }

        RectTransform root = CreateRect("LoadingReadout", parent);
        root.anchorMin = new Vector2(0.5f, 0.18f);
        root.anchorMax = new Vector2(0.5f, 0.18f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(560f, 90f);

        Text label = CreateLabel(root);
        progressLabel = label;

        RectTransform bar = CreateRect("Bar", root);
        bar.anchorMin = new Vector2(0.5f, 0f);
        bar.anchorMax = new Vector2(0.5f, 0f);
        bar.pivot = new Vector2(0.5f, 0f);
        bar.sizeDelta = new Vector2(560f, 10f);
        bar.anchoredPosition = Vector2.zero;

        Image track = CreateImage("Track", bar, new Color(1f, 1f, 1f, 0.25f));
        Stretch(track.rectTransform);

        Image fill = CreateImage("Fill", bar, Color.white);
        Stretch(fill.rectTransform);
        fill.rectTransform.anchorMax = new Vector2(0.02f, 1f);
        progressFill = fill;

        SetProgress(0f, null);
    }

    private static Text CreateLabel(Transform parent)
    {
        RectTransform rect = CreateRect("Label", parent);
        rect.anchorMin = new Vector2(0f, 0.2f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Text label = rect.gameObject.AddComponent<Text>();
        label.font = BuiltinFont();
        label.fontSize = 32;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.text = "Đang tải...";
        return label;
    }

    private static Font BuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return font;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        RectTransform rect = CreateRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = WhiteSprite();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject item = new GameObject(name, typeof(RectTransform));
        item.transform.SetParent(parent, false);
        return item.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Sprite WhiteSprite()
    {
        if (whiteSprite != null)
            return whiteSprite;

        Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, Color.white);
        texture.Apply();
        whiteSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        return whiteSprite;
    }

    /* Disabled: Player placement and duplicate-player cleanup across scene transitions.
    private static void PlacePlayer(GameObject player)
    {
        if (player == null)
            return;

        DestroyDuplicatePlayers(player);

        GameObject spawn = GameObject.Find("PlayerSpawn");
        if (spawn == null)
        {
            if (RunRestart.RequiresSpawn)
                Debug.LogWarning("Cần một object tên PlayerSpawn nằm ngoài vùng thua để retry không gắn lại cờ.");
            return;
        }

        CharacterController body = player.GetComponent<CharacterController>();
        bool reactivateBody = body != null && body.enabled && !RunRestart.IsPending;
        if (body != null)
            body.enabled = false;

        player.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);

        if (reactivateBody)
            body.enabled = true;
    }

    private static void DestroyDuplicatePlayers(GameObject kept)
    {
        GameObject[] activePlayers = GameObject.FindGameObjectsWithTag("Player");
        for (int i = 0; i < activePlayers.Length; i++)
            DestroyIfDuplicate(activePlayers[i], kept);

        PlayerMovementController[] bodies = Object.FindObjectsByType<PlayerMovementController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i] != null)
                DestroyIfDuplicate(bodies[i].gameObject, kept);
        }
    }

    private static void DestroyIfDuplicate(GameObject candidate, GameObject kept)
    {
        if (candidate == null || candidate == kept)
            return;

        NetworkObject networkObject = candidate.GetComponent<NetworkObject>();
        if (networkObject != null && networkObject.IsSpawned)
            return;

        Object.Destroy(candidate);
    }
    */
}
