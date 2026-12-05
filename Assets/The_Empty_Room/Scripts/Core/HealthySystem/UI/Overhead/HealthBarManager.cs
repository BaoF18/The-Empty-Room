using System;
using System.Collections.Generic;
using TER.Player.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Centralized Screen-Space 2D health bar coordinator (Genshin Impact style).
    /// Renders all overhead enemy health bars on a single ScreenSpaceOverlay Canvas using an Object Pool
    /// with zero per-frame allocations, combat-aware visibility, hysteresis, smooth fade, and throttled LoS checks.
    /// Purely client-local: works identically in Singleplayer and Netcode Multiplayer.
    /// </summary>
    [DisallowMultipleComponent]
    public class HealthBarManager : MonoBehaviour
    {
        private sealed class TargetEntry
        {
            public IHealthBarTarget target;
            public OverheadHealthBarView activeView;
            public bool isLookedAt;
            public bool lastLosClear;
            public bool isOnScreen;
            public bool wantsVisible;
            public bool selectedThisFrame;
            public float nextLosCheckTime;
            public float keepVisibleUntilTime;
            public float targetAlpha;
            public float sortScore;
            public Vector2 screenPos;
            public float screenScale;
        }

        private static HealthBarManager instance;
        private static bool isApplicationQuitting;
        private static readonly Comparison<TargetEntry> CandidateScoreDescending = CompareCandidatePriority;

        [Header("Canvas & Prefabs (Optional — Auto-Created If Unassigned)")]
        [Tooltip("Optional ScreenSpaceOverlay Canvas. Automatically created at runtime when left empty.")]
        [SerializeField] private Canvas overlayCanvas;

        [Tooltip("Sorting order for the auto-created overlay canvas. Keep negative so menus, inventory, and terminal UI stay on top.")]
        [SerializeField] private int canvasSortingOrder = -10;

        [Tooltip("Optional custom OverheadHealthBarView prefab. Uses a built-in minimal Genshin-style 2D bar when left empty.")]
        [SerializeField] private OverheadHealthBarView overheadBarPrefab;

        [Tooltip("Optional pinned HUD bar for targets with Style = Boss. Auto-created at top of screen when Auto Create Default Boss Bar is enabled.")]
        [SerializeField] private HealthBarViewBase bossBarView;

        [Tooltip("Automatically creates a pinned top-of-screen Boss HUD bar at runtime if Boss Bar View is unassigned.")]
        [SerializeField] private bool autoCreateDefaultBossBar = true;

        [Tooltip("Minimum visibility distance (meters) used for Boss HUD bars so large boss arenas keep the bar visible.")]
        [Min(5f)]
        [SerializeField] private float bossVisibilityDistance = 24f;

        [Header("Pooling & Crowd Clutter Cap")]
        [Tooltip("Initial pool size of overhead health bar widgets.")]
        [Min(1)]
        [SerializeField] private int initialPoolSize = 8;

        [Tooltip("Maximum number of overhead health bars shown simultaneously (prevents visual clutter in large swarms).")]
        [Min(1)]
        [SerializeField] private int maxConcurrentOverheadBars = 6;

        [Header("Visibility Rules (Genshin Style)")]
        [Tooltip("Maximum distance (meters) to display a damaged/in-combat enemy's health bar.")]
        [Min(1f)]
        [SerializeField] private float maxVisibilityDistance = 14f;

        [Tooltip("Maximum distance (meters) to display a full-health (100%) enemy's bar when looking at it.")]
        [Min(1f)]
        [SerializeField] private float fullHealthLookDistance = 10f;

        [Tooltip("Dot product threshold to START showing a full-health enemy's bar (0.72 ≈ ~44 deg cone).")]
        [Range(0.3f, 0.99f)]
        [SerializeField] private float lookEnterThreshold = 0.72f;

        [Tooltip("Dot product threshold to STOP counting as looked-at (lower than Enter to prevent edge flickering).")]
        [Range(0.2f, 0.95f)]
        [SerializeField] private float lookExitThreshold = 0.56f;

        [Tooltip("Seconds to keep an enemy's bar prominently visible after taking damage.")]
        [Min(0.5f)]
        [SerializeField] private float damagedHoldDuration = 4.5f;

        [Tooltip("Brief hold duration (seconds) after looking away before fading out to eliminate flickering.")]
        [Min(0f)]
        [SerializeField] private float hideHoldDuration = 0.6f;

        [Tooltip("Hide all enemy health bars while the player is locked in puzzle/terminal/inspect UI.")]
        [SerializeField] private bool hideWhenPlayerBusy = true;

        [Header("Line of Sight (Throttled)")]
        [Tooltip("Layers that block health bar visibility (defaults to Wall, Door, Wardrobes, Default when set to Nothing).")]
        [SerializeField] private LayerMask obstacleLayers;

        [Tooltip("Seconds between line-of-sight raycasts per target (staggered across targets).")]
        [Min(0.05f)]
        [SerializeField] private float losCheckInterval = 0.14f;

        [Header("Fade, Focus & Scale")]
        [Tooltip("Alpha fade-in speed (alpha units per second).")]
        [Min(0.5f)]
        [SerializeField] private float fadeInSpeed = 7f;

        [Tooltip("Alpha fade-out speed (alpha units per second).")]
        [Min(0.5f)]
        [SerializeField] private float fadeOutSpeed = 4.5f;

        [Tooltip("Alpha for secondary in-combat enemies that are not currently focused by the player.")]
        [Range(0.2f, 1f)]
        [SerializeField] private float unfocusedAlpha = 0.68f;

        [Tooltip("Scale multiplier when an enemy is close.")]
        [Range(0.5f, 1.5f)]
        [SerializeField] private float nearScale = 1.0f;

        [Tooltip("Scale multiplier when an enemy is at Max Visibility Distance.")]
        [Range(0.4f, 1.2f)]
        [SerializeField] private float farScale = 0.85f;

        private readonly List<TargetEntry> entries = new List<TargetEntry>(32);
        private readonly Dictionary<IHealthBarTarget, TargetEntry> entryLookup = new Dictionary<IHealthBarTarget, TargetEntry>(32);
        private readonly List<TargetEntry> overheadCandidates = new List<TargetEntry>(32);
        private readonly Stack<OverheadHealthBarView> overheadPool = new Stack<OverheadHealthBarView>(16);
        private readonly RaycastHit[] raycastHitBuffer = new RaycastHit[8];

        private Camera cachedCamera;
        private Transform overheadContainer;
        private bool isInitialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            isApplicationQuitting = false;
        }

        /// <summary>
        /// Registers a target with the centralized health bar manager (auto-bootstraps a runtime manager if none exists in the scene).
        /// </summary>
        public static void Register(IHealthBarTarget target)
        {
            if (target == null || isApplicationQuitting)
                return;

            HealthBarManager mgr = EnsureInstance();
            if (mgr != null)
                mgr.RegisterInternal(target);
        }

        /// <summary>
        /// Unregisters a target and immediately returns any assigned health bar widget to the pool.
        /// </summary>
        public static void Unregister(IHealthBarTarget target)
        {
            if (target == null || instance == null)
                return;

            instance.UnregisterInternal(target);
        }

        private static HealthBarManager EnsureInstance()
        {
            if (instance != null)
                return instance;

            if (isApplicationQuitting)
                return null;

            instance = FindFirstObjectByType<HealthBarManager>();
            if (instance != null)
            {
                instance.EnsureInitialized();
                return instance;
            }

            GameObject go = new GameObject("HealthBarManager (Auto)");
            instance = go.AddComponent<HealthBarManager>();
            instance.EnsureInitialized();
            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[HealthBarManager] Duplicate instance detected in scene -> disabling extra copy.");
                enabled = false;
                return;
            }

            instance = this;
            EnsureInitialized();
        }

        private void OnApplicationQuit()
        {
            isApplicationQuitting = true;
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;

            for (int i = 0; i < entries.Count; i++)
            {
                TargetEntry e = entries[i];
                if (e.activeView != null)
                {
                    e.activeView.Unbind();
                    e.activeView = null;
                }
            }

            entries.Clear();
            entryLookup.Clear();
            overheadCandidates.Clear();
            overheadPool.Clear();
        }

        private void EnsureInitialized()
        {
            if (isInitialized)
                return;

            isInitialized = true;

            if (obstacleLayers.value == 0)
            {
                obstacleLayers = LayerMask.GetMask("Wall", "Door", "Wardrobes", "Default");
            }

            EnsureOverlayCanvas();
            PrewarmPool();

            if (bossBarView == null && autoCreateDefaultBossBar)
            {
                bossBarView = BossHealthBarView.CreateDefaultView(overheadContainer);
            }

            if (bossBarView != null)
            {
                bossBarView.SetAlphaImmediate(0f);
                bossBarView.gameObject.SetActive(false);
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (overlayCanvas == null)
                overlayCanvas = GetComponent<Canvas>();

            if (overlayCanvas == null)
            {
                GameObject canvasObj = new GameObject("HealthBars_OverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasObj.transform.SetParent(transform, false);

                overlayCanvas = canvasObj.GetComponent<Canvas>();
                overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                overlayCanvas.sortingOrder = canvasSortingOrder;
                overlayCanvas.pixelPerfect = false;

                CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            overheadContainer = overlayCanvas.transform;
            overlayCanvas.enabled = false;
        }

        private void PrewarmPool()
        {
            int count = Mathf.Max(1, initialPoolSize);
            for (int i = 0; i < count; i++)
            {
                OverheadHealthBarView view = CreateOverheadView();
                view.gameObject.SetActive(false);
                overheadPool.Push(view);
            }
        }

        private OverheadHealthBarView CreateOverheadView()
        {
            OverheadHealthBarView view = overheadBarPrefab != null
                ? Instantiate(overheadBarPrefab, overheadContainer, false)
                : OverheadHealthBarView.CreateDefaultView(overheadContainer);

            view.SetAlphaImmediate(0f);
            return view;
        }

        private void RegisterInternal(IHealthBarTarget target)
        {
            EnsureInitialized();

            if (entryLookup.ContainsKey(target))
                return;

            TargetEntry entry = new TargetEntry
            {
                target = target,
                nextLosCheckTime = Time.time + UnityEngine.Random.Range(0f, Mathf.Max(0.05f, losCheckInterval)),
                keepVisibleUntilTime = -999f,
                lastLosClear = false
            };

            entries.Add(entry);
            entryLookup.Add(target, entry);
        }

        private void UnregisterInternal(IHealthBarTarget target)
        {
            if (!entryLookup.TryGetValue(target, out TargetEntry entry))
                return;

            if (entry.activeView != null)
            {
                ReleaseOverheadView(entry);
            }

            if (bossBarView != null && bossBarView.BoundTarget == target)
            {
                bossBarView.Unbind();
                bossBarView.gameObject.SetActive(false);
            }

            entryLookup.Remove(target);
            entries.Remove(entry);
        }

        private void LateUpdate()
        {
            if (!isInitialized)
                return;

            if (entries.Count == 0 && (bossBarView == null || !bossBarView.gameObject.activeSelf))
            {
                if (overlayCanvas != null && overlayCanvas.enabled)
                    overlayCanvas.enabled = false;
                return;
            }

            Camera cam = ResolveActiveCamera();
            bool suppressAll = cam == null || (hideWhenPlayerBusy && PlayerInteractionLock.IsBusy);
            if (suppressAll)
            {
                HideAllImmediately();
                return;
            }

            float now = Time.time;
            float dt = Time.deltaTime;
            Vector3 camPos = cam.transform.position;
            Vector3 camForward = cam.transform.forward;
            float screenW = Screen.width;
            float screenH = Screen.height;
            const float screenPadding = 48f;

            overheadCandidates.Clear();
            TargetEntry bestBossCandidate = null;

            // Phase 1: Evaluate visibility, throttled LoS, and screen projection for all registered targets
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                TargetEntry entry = entries[i];
                IHealthBarTarget target = entry.target;

                if (target == null || target.TargetTransform == null)
                {
                    if (entry.activeView != null) ReleaseOverheadView(entry);
                    if (target != null) entryLookup.Remove(target);
                    entries.RemoveAt(i);
                    continue;
                }

                entry.wantsVisible = false;
                entry.selectedThisFrame = false;
                entry.isOnScreen = false;

                if (!target.IsAlive || target.IsSuppressed)
                {
                    entry.isLookedAt = false;
                    entry.keepVisibleUntilTime = -999f;
                    continue;
                }

                float effectiveMaxDist = target.MaxVisibilityDistanceOverride > 0f
                    ? target.MaxVisibilityDistanceOverride
                    : (target.Style == HealthBarStyle.Boss ? Mathf.Max(maxVisibilityDistance, bossVisibilityDistance) : maxVisibilityDistance);

                Vector3 losPoint = target.GetWorldLineOfSightPoint();
                Vector3 toLos = losPoint - camPos;
                float sqrDist = toLos.sqrMagnitude;
                if (sqrDist > effectiveMaxDist * effectiveMaxDist)
                {
                    entry.isLookedAt = false;
                    continue;
                }

                float dist = Mathf.Sqrt(sqrDist);
                Vector3 dir = dist > 0.001f ? toLos / dist : camForward;
                float dot = Vector3.Dot(camForward, dir);

                // Hysteresis for look alignment
                if (entry.isLookedAt)
                    entry.isLookedAt = dot >= lookExitThreshold;
                else
                    entry.isLookedAt = dot >= lookEnterThreshold;

                bool recentlyDamaged = now - target.LastDamagedTime <= damagedHoldDuration;
                bool isDamaged = target.HealthNormalized < 0.999f || recentlyDamaged;

                // Handle Boss HUD target separately when a dedicated Boss view is configured
                if (target.Style == HealthBarStyle.Boss && bossBarView != null)
                {
                    bool bossQualifies = isDamaged || (dist <= effectiveMaxDist && dot > 0.2f);
                    if (bossQualifies)
                    {
                        if (now >= entry.nextLosCheckTime)
                        {
                            entry.nextLosCheckTime = now + losCheckInterval;
                            entry.lastLosClear = IsLineOfSightClear(camPos, dir, dist, target.TargetTransform);
                        }

                        if (entry.lastLosClear || recentlyDamaged)
                        {
                            entry.sortScore = (recentlyDamaged ? 1000f : 0f) + (isDamaged ? 400f : 0f) - dist * 10f;
                            if (bestBossCandidate == null || entry.sortScore > bestBossCandidate.sortScore)
                            {
                                bestBossCandidate = entry;
                            }
                        }
                    }
                    continue;
                }

                // Project overhead anchor to 2D screen space
                Vector3 anchorPos = target.GetWorldAnchorPosition();
                Vector3 projected = cam.WorldToScreenPoint(anchorPos);
                if (projected.z <= 0.05f ||
                    projected.x < -screenPadding || projected.x > screenW + screenPadding ||
                    projected.y < -screenPadding || projected.y > screenH + screenPadding)
                {
                    entry.isOnScreen = false;
                    continue;
                }

                entry.isOnScreen = true;
                entry.screenPos = new Vector2(projected.x, projected.y);
                entry.screenScale = Mathf.Lerp(nearScale, farScale, Mathf.InverseLerp(3f, effectiveMaxDist, dist));

                bool qualifiesNow = isDamaged || (dist <= fullHealthLookDistance && entry.isLookedAt);
                if (qualifiesNow)
                {
                    if (now >= entry.nextLosCheckTime)
                    {
                        entry.nextLosCheckTime = now + losCheckInterval;
                        entry.lastLosClear = IsLineOfSightClear(camPos, dir, dist, target.TargetTransform);
                    }

                    if (entry.lastLosClear)
                    {
                        entry.keepVisibleUntilTime = now + hideHoldDuration;
                    }
                }

                if (now <= entry.keepVisibleUntilTime && entry.lastLosClear)
                {
                    entry.wantsVisible = true;
                    entry.targetAlpha = (entry.isLookedAt || recentlyDamaged) ? 1f : unfocusedAlpha;
                    entry.sortScore =
                        (recentlyDamaged ? 1000f : 0f) +
                        (isDamaged ? 400f : 0f) +
                        (entry.isLookedAt ? 250f * dot : 0f) -
                        dist * 10f;

                    overheadCandidates.Add(entry);
                }
            }

            // Phase 2: Cap simultaneous overhead bars by priority to prevent swarm clutter
            if (overheadCandidates.Count > maxConcurrentOverheadBars)
            {
                overheadCandidates.Sort(CandidateScoreDescending);
            }

            int allowedCount = Mathf.Min(overheadCandidates.Count, maxConcurrentOverheadBars);
            for (int i = 0; i < allowedCount; i++)
            {
                overheadCandidates[i].selectedThisFrame = true;
            }

            // Phase 3: Update active views, fade out unselected views, and toggle overlay canvas
            bool anyViewActive = false;

            for (int i = 0; i < entries.Count; i++)
            {
                TargetEntry entry = entries[i];

                if (entry.selectedThisFrame)
                {
                    if (entry.activeView == null)
                    {
                        entry.activeView = AcquireOverheadView(entry.target);
                    }

                    entry.activeView.SetScreenTransform(entry.screenPos, entry.screenScale);
                    entry.activeView.MoveAlphaTowards(entry.targetAlpha, fadeInSpeed, dt);
                    entry.activeView.TickVisuals(dt);
                    anyViewActive = true;
                }
                else if (entry.activeView != null)
                {
                    bool releaseImmediately = !entry.target.IsAlive || entry.target.IsSuppressed || !entry.isOnScreen;
                    if (releaseImmediately)
                    {
                        ReleaseOverheadView(entry);
                    }
                    else
                    {
                        // Keep tracking screen position while fading out smoothly
                        entry.activeView.SetScreenTransform(entry.screenPos, entry.screenScale);
                        entry.activeView.TickVisuals(dt);
                        float remainingAlpha = entry.activeView.MoveAlphaTowards(0f, fadeOutSpeed, dt);
                        if (remainingAlpha <= 0.001f)
                        {
                            ReleaseOverheadView(entry);
                        }
                        else
                        {
                            anyViewActive = true;
                        }
                    }
                }
            }

            // Phase 4: Optional Boss HUD bar
            if (bossBarView != null)
            {
                if (bestBossCandidate != null)
                {
                    if (!bossBarView.gameObject.activeSelf)
                        bossBarView.gameObject.SetActive(true);

                    if (bossBarView.BoundTarget != bestBossCandidate.target)
                        bossBarView.Bind(bestBossCandidate.target);

                    bossBarView.MoveAlphaTowards(1f, fadeInSpeed, dt);
                    bossBarView.TickVisuals(dt);
                    anyViewActive = true;
                }
                else if (bossBarView.gameObject.activeSelf)
                {
                    bossBarView.TickVisuals(dt);
                    float remainingAlpha = bossBarView.MoveAlphaTowards(0f, fadeOutSpeed, dt);
                    if (remainingAlpha <= 0.001f)
                    {
                        bossBarView.Unbind();
                        bossBarView.gameObject.SetActive(false);
                    }
                    else
                    {
                        anyViewActive = true;
                    }
                }
            }

            if (overlayCanvas != null && overlayCanvas.enabled != anyViewActive)
            {
                overlayCanvas.enabled = anyViewActive;
            }
        }

        private OverheadHealthBarView AcquireOverheadView(IHealthBarTarget target)
        {
            OverheadHealthBarView view = overheadPool.Count > 0
                ? overheadPool.Pop()
                : CreateOverheadView();

            view.gameObject.SetActive(true);
            view.Bind(target);
            view.SetAlphaImmediate(0f);
            return view;
        }

        private void ReleaseOverheadView(TargetEntry entry)
        {
            if (entry.activeView == null)
                return;

            entry.activeView.Unbind();
            entry.activeView.gameObject.SetActive(false);
            overheadPool.Push(entry.activeView);
            entry.activeView = null;
        }

        private void HideAllImmediately()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].activeView != null)
                    ReleaseOverheadView(entries[i]);
            }

            if (bossBarView != null && bossBarView.gameObject.activeSelf)
            {
                bossBarView.Unbind();
                bossBarView.gameObject.SetActive(false);
            }

            if (overlayCanvas != null && overlayCanvas.enabled)
                overlayCanvas.enabled = false;
        }

        private Camera ResolveActiveCamera()
        {
            if (cachedCamera != null && cachedCamera.isActiveAndEnabled)
                return cachedCamera;

            cachedCamera = Camera.main;
            return cachedCamera != null && cachedCamera.isActiveAndEnabled ? cachedCamera : null;
        }

        private bool IsLineOfSightClear(Vector3 origin, Vector3 direction, float distance, Transform targetRoot)
        {
            if (obstacleLayers.value == 0 || distance <= 0.15f)
                return true;

            if (HasBlockingObstacleAlongRay(origin, direction, distance, targetRoot))
                return false;

            // Reverse cast catches single-sided non-convex MeshCollider walls when queriesHitBackfaces is disabled.
            Vector3 targetPoint = origin + direction * distance;
            if (HasBlockingObstacleAlongRay(targetPoint, -direction, distance, targetRoot))
                return false;

            return true;
        }

        private bool HasBlockingObstacleAlongRay(Vector3 origin, Vector3 direction, float distance, Transform targetRoot)
        {
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                raycastHitBuffer,
                distance,
                obstacleLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = raycastHitBuffer[i].transform;
                if (hitTransform == null)
                    continue;

                // Ignore hits belonging to the target entity itself
                if (hitTransform == targetRoot || hitTransform.IsChildOf(targetRoot))
                    continue;

                return true;
            }

            return false;
        }

        private static int CompareCandidatePriority(TargetEntry a, TargetEntry b)
        {
            return b.sortScore.CompareTo(a.sortScore);
        }
    }
}
