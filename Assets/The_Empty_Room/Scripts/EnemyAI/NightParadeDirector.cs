using System.Collections;
using System.Collections.Generic;
using TER.Data;
using TER.Flags;
using TER.Flashlight;
using TER.Generator;
using TER.Player.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI
{
    /// <summary>
    /// Coordinates the singleplayer-only Night Parade blackout event.
    /// Uses the pre-baked NavMesh exclusively (never creates or rebuilds a NavMeshSurface).
    /// Lifecycle: Cooldown -> Warning (warning audio + map-wide light flicker) -> BlackoutActive (lights off + scattered swarm spawn) -> Restore (lights on + despawn swarm).
    /// </summary>
    [DisallowMultipleComponent]
    public class NightParadeDirector : MonoBehaviour
    {
        public enum ParadePhase
        {
            Booting,
            Cooldown,
            Warning,
            BlackoutActive,
            Disabled
        }

        private struct CachedLight
        {
            public Light light;
            public bool originalEnabled;
            public float originalIntensity;
        }

        private struct CachedEmissiveRenderer
        {
            public Renderer renderer;
            public int materialIndex;
            public Vector4 originalEmissiveLinear;
        }

        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");

        [Header("System References")]
        [Tooltip("Auto-resolved via FindFirstObjectByType<WorldGenerator> when unassigned.")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Tooltip("Temporarily suspend StoryEnemyDirector (if active) while the Night Parade event is running.")]
        [SerializeField] private bool suspendStoryDirectorDuringEvent = true;

        [Tooltip("Delay starting a new event while the player is dead or busy in inspect/puzzle UI.")]
        [SerializeField] private bool pauseTriggerWhenPlayerBusyOrDead = true;

        [Header("Permanent Shutdown Signal")]
        [Tooltip("Optional MissionEventChannel to listen for permanent shutdown. Also listens to GameFlagStore.FlagSet automatically.")]
        [SerializeField] private MissionEventChannel missionEventChannel;

        [Tooltip("Signal ID / GameFlag that permanently disables the Night Parade blackout event (e.g., after completing the terminal PC video). Leave empty to never auto-disable.")]
        [SerializeField] private string stopEventSignalId = "t05_computer_hacked";

        [Header("Event Timing (Seconds)")]
        [Tooltip("Delay (seconds) before the first blackout event starts.")]
        [Min(1f)]
        [SerializeField] private float initialDelay = 90f;

        [Tooltip("Cooldown interval (seconds) between subsequent blackout events. Defaults to 90s.")]
        [Min(5f)]
        [SerializeField] private float eventInterval = 90f;

        [Tooltip("ON: Match the warning phase duration to the length of Warning Clip before turning off lights. Falls back to Warning Duration if no clip is assigned.")]
        [SerializeField] private bool matchWarningToAudioClip = true;

        [Tooltip("Fallback warning duration (seconds) when Warning Clip is unassigned or Match Warning To Audio Clip is disabled.")]
        [Min(0.5f)]
        [SerializeField] private float warningDuration = 5f;

        [Tooltip("Duration (seconds) that lights stay off and the swarm remains active before lights restore.")]
        [Min(3f)]
        [SerializeField] private float blackoutDuration = 30f;

        [Header("Swarm Spawn Settings")]
        [Tooltip("Primary enemy prefab (must include NightParadeEnemy, NavMeshAgent, HealthComponent, and DamageDealer).")]
        [SerializeField] private GameObject enemyPrefab;

        [Tooltip("Optional additional enemy prefabs mixed into the spawned swarm.")]
        [SerializeField] private GameObject[] extraEnemyPrefabs;

        [Tooltip("Total number of enemies spawned per blackout event.")]
        [Min(1)]
        [SerializeField] private int spawnCount = 12;

        [Tooltip("ON: Scatter spawns across the floor the player is currently on. OFF: Scatter across all floors.")]
        [SerializeField] private bool focusPlayerFloorOnly = true;

        [Tooltip("Must match WorldGenerator / FloorBuilder grid dimensions.")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;

        [Tooltip("Minimum horizontal distance from the player when selecting spawn points.")]
        [Min(0f)]
        [SerializeField] private float minDistanceFromPlayer = 12f;

        [Tooltip("Maximum horizontal distance from the player (0 = scatter across the entire current floor/map).")]
        [Min(0f)]
        [SerializeField] private float maxDistanceFromPlayer = 0f;

        [Tooltip("Minimum horizontal spacing between spawned enemies to spread the swarm evenly.")]
        [Min(0f)]
        [SerializeField] private float minSpacingBetweenEnemies = 8f;

        [Tooltip("NavMesh.SamplePosition search radius around each walkable floor cell.")]
        [Min(0.2f)]
        [SerializeField] private float navSampleRadius = 2.5f;

        [Header("NavMesh Readiness (Read-Only, Pre-Baked)")]
        [Tooltip("Maximum time (seconds) to wait for the externally baked NavMesh before aborting and logging an error.")]
        [Min(1f)]
        [SerializeField] private float navMeshReadyTimeout = 10f;

        [Tooltip("Polling interval (seconds) for NavMesh.SamplePosition while waiting for NavMesh readiness.")]
        [Min(0.05f)]
        [SerializeField] private float navMeshCheckInterval = 0.25f;

        [Tooltip("Number of walkable floor cells sampled across the current floor to verify NavMesh readiness.")]
        [Min(1)]
        [SerializeField] private int navMeshProbeCount = 12;

        [Header("Map Lights (HDRP Ceiling Lights)")]
        [Tooltip("Layer mask of map lights to control. Automatically defaults to 'Ceiling Lights' when set to Nothing.")]
        [SerializeField] private LayerMask mapLightLayer;

        [Tooltip("Also flicker and turn off emissive ceiling meshes (_EmissiveColor) using MaterialPropertyBlock.")]
        [SerializeField] private bool controlEmissiveMeshes = true;

        [Tooltip("Flicker frequency during the warning phase.")]
        [Min(1f)]
        [SerializeField] private float flickerSpeed = 14f;

        [Tooltip("Minimum brightness multiplier during warning flicker.")]
        [Range(0f, 1f)]
        [SerializeField] private float flickerMinMultiplier = 0.05f;

        [Tooltip("Interval (seconds) to re-enforce blackout state on map lights in case other scripts re-enable individual lights.")]
        [Min(0.05f)]
        [SerializeField] private float enforceBlackoutInterval = 0.25f;

        [Header("Audio (2D Global Event SFX)")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioSource blackoutAmbienceSource;

        [Tooltip("Warning scream or alert sound played before lights turn off.")]
        [SerializeField] private AudioClip warningClip;

        [Tooltip("Power-outage sound played when all map lights shut off.")]
        [SerializeField] private AudioClip blackoutSnapClip;

        [Tooltip("Optional looping ambience played during the blackout phase.")]
        [SerializeField] private AudioClip blackoutAmbienceLoopClip;

        [Tooltip("Sound played when map lights turn back on at the end of the event.")]
        [SerializeField] private AudioClip lightsRestoreClip;

        public ParadePhase CurrentPhase => currentPhase;
        public int ActiveSwarmCount => activeEnemies.Count;

        private ParadePhase currentPhase = ParadePhase.Booting;
        private float phaseTimer;
        private float warningAudioGraceTimer;
        private float enforceBlackoutTimer;
        private bool lightsCurrentlyModified;
        private bool suspendedStoryDirector;
        private bool hasLoggedNavMeshError;
        private bool waitingForWarningAudio;
        private NavMeshQueryFilter enemyNavQueryFilter;

        private Transform playerTransform;
        private HealthComponent playerHealth;
        private Coroutine bootCoroutine;

        private readonly List<CachedLight> cachedLights = new List<CachedLight>(256);
        private readonly List<CachedEmissiveRenderer> cachedEmissives = new List<CachedEmissiveRenderer>(256);
        private readonly Dictionary<int, List<Vector3>> walkableCellsByFloor = new Dictionary<int, List<Vector3>>();
        private readonly List<Vector3> allWalkableCells = new List<Vector3>();
        private readonly List<Vector3> candidateBuffer = new List<Vector3>(256);
        private readonly List<Vector3> chosenSpawnPositions = new List<Vector3>(32);
        private readonly List<NightParadeEnemy> activeEnemies = new List<NightParadeEnemy>(32);

        private MaterialPropertyBlock propBlock;

        private void Awake()
        {
            if (IsMultiplayerActive())
            {
                Debug.Log("[NightParadeDirector] Multiplayer session detected -> disabling (singleplayer-only).");
                enabled = false;
                return;
            }

            propBlock = new MaterialPropertyBlock();

            if (mapLightLayer == 0)
            {
                int ceilingLightLayerIndex = LayerMask.NameToLayer("Ceiling Lights");
                if (ceilingLightLayerIndex >= 0)
                    mapLightLayer = 1 << ceilingLightLayerIndex;
            }

            EnsureAudioSources();
        }

        private void OnEnable()
        {
            if (IsMultiplayerActive())
                return;

            SubscribeShutdownSignals();
        }

        private void Start()
        {
            if (IsMultiplayerActive())
            {
                enabled = false;
                return;
            }

            if (IsStopSignalAlreadySet())
            {
                currentPhase = ParadePhase.Disabled;
                Debug.Log($"[NightParadeDirector] Disabled on start because signal/flag '{stopEventSignalId}' is already set.");
                return;
            }

            bootCoroutine = StartCoroutine(BootRoutine());
        }

        private void Update()
        {
            if (currentPhase == ParadePhase.Booting || currentPhase == ParadePhase.Disabled)
                return;

            EnsurePlayerBound();

            switch (currentPhase)
            {
                case ParadePhase.Cooldown:
                    UpdateCooldownPhase();
                    break;

                case ParadePhase.Warning:
                    UpdateWarningPhase();
                    break;

                case ParadePhase.BlackoutActive:
                    UpdateBlackoutPhase();
                    break;
            }
        }

        private void OnDisable()
        {
            UnsubscribeShutdownSignals();

            if (bootCoroutine != null)
            {
                StopCoroutine(bootCoroutine);
                bootCoroutine = null;
            }

            ForceCleanupEventState();
        }

        private void OnDestroy()
        {
            UnsubscribeShutdownSignals();
            ForceCleanupEventState();
        }

        #region Initialization

        private IEnumerator BootRoutine()
        {
            currentPhase = ParadePhase.Booting;

            if (worldGenerator == null)
                worldGenerator = FindFirstObjectByType<WorldGenerator>();

            // Wait for WorldGenerator to finish building floors, walls, ceilings, and story rooms
            while (worldGenerator == null || worldGenerator.World == null || !worldGenerator.IsReady)
            {
                if (IsMultiplayerActive())
                {
                    enabled = false;
                    yield break;
                }

                if (worldGenerator == null)
                    worldGenerator = FindFirstObjectByType<WorldGenerator>();

                yield return null;
            }

            // Wait one FixedUpdate and one frame for colliders and existing NavMesh bakers (EnemySpawner/StoryEnemyDirector)
            yield return new WaitForFixedUpdate();
            yield return null;

            BindPlayer();
            CacheWalkablePositions(worldGenerator.World);
            enemyNavQueryFilter = ResolveEnemyNavQueryFilter();

            bool navMeshReady = false;
            yield return WaitForBakedNavMeshRoutine(result => navMeshReady = result);

            if (!navMeshReady)
            {
                LogNavMeshErrorOnce($"NavMesh was not ready within {navMeshReadyTimeout:0.0}s on walkable cells of the current floor (AgentTypeID={enemyNavQueryFilter.agentTypeID}, AreaMask={enemyNavQueryFilter.areaMask}). Disabling NightParadeDirector.");
                currentPhase = ParadePhase.Disabled;
                bootCoroutine = null;
                yield break;
            }

            CacheMapLights();

            if (currentPhase == ParadePhase.Disabled || IsStopSignalAlreadySet())
            {
                StopAndDisablePermanently(playRestoreSfx: false);
                yield break;
            }

            currentPhase = ParadePhase.Cooldown;
            phaseTimer = initialDelay;
            bootCoroutine = null;

            Debug.Log($"[NightParadeDirector] Ready. Cached {cachedLights.Count} lights, {cachedEmissives.Count} emissive slots, and {allWalkableCells.Count} walkable cells. First event in {initialDelay:0.0}s.");
        }

        private IEnumerator WaitForBakedNavMeshRoutine(System.Action<bool> onCompleted)
        {
            float waited = 0f;
            float interval = Mathf.Max(0.05f, navMeshCheckInterval);
            WaitForSeconds waitStep = new WaitForSeconds(interval);

            while (waited < navMeshReadyTimeout)
            {
                EnsurePlayerBound();

                if (IsNavMeshReadyOnCurrentFloor(enemyNavQueryFilter))
                {
                    onCompleted?.Invoke(true);
                    yield break;
                }

                yield return waitStep;
                waited += interval;
            }

            EnsurePlayerBound();
            onCompleted?.Invoke(IsNavMeshReadyOnCurrentFloor(enemyNavQueryFilter));
        }

        private NavMeshQueryFilter ResolveEnemyNavQueryFilter(GameObject prefabOverride = null)
        {
            GameObject targetPrefab = prefabOverride != null ? prefabOverride : GetFirstValidEnemyPrefab();
            NavMeshAgent prefabAgent = null;

            if (targetPrefab != null)
            {
                prefabAgent = targetPrefab.GetComponent<NavMeshAgent>();
                if (prefabAgent == null)
                    prefabAgent = targetPrefab.GetComponentInChildren<NavMeshAgent>(true);
            }

            return new NavMeshQueryFilter
            {
                agentTypeID = prefabAgent != null ? prefabAgent.agentTypeID : 0,
                areaMask = prefabAgent != null ? prefabAgent.areaMask : NavMesh.AllAreas
            };
        }

        private GameObject GetFirstValidEnemyPrefab()
        {
            if (enemyPrefab != null)
                return enemyPrefab;

            if (extraEnemyPrefabs != null)
            {
                for (int i = 0; i < extraEnemyPrefabs.Length; i++)
                {
                    if (extraEnemyPrefabs[i] != null)
                        return extraEnemyPrefabs[i];
                }
            }

            return null;
        }

        private bool IsNavMeshReadyOnCurrentFloor(NavMeshQueryFilter filter)
        {
            List<Vector3> pool = ResolveSpawnCellPool();
            if (pool == null || pool.Count == 0)
                return false;

            int count = pool.Count;
            int probes = Mathf.Min(Mathf.Max(1, navMeshProbeCount), count);
            int step = Mathf.Max(1, count / probes);

            for (int i = 0, checkedCount = 0; i < count && checkedCount < probes; i += step, checkedCount++)
            {
                if (TrySampleOnSameFloor(pool[i], filter, out _))
                    return true;
            }

            return TrySampleOnSameFloor(pool[count - 1], filter, out _);
        }

        private bool TrySampleOnSameFloor(Vector3 sourcePos, NavMeshQueryFilter filter, out NavMeshHit hit)
        {
            if (!NavMesh.SamplePosition(sourcePos, out hit, navSampleRadius, filter))
                return false;

            float maxYDelta = Mathf.Max(0.5f, floorHeight * 0.45f);
            return Mathf.Abs(hit.position.y - sourcePos.y) <= maxYDelta;
        }

        private void LogNavMeshErrorOnce(string message)
        {
            if (hasLoggedNavMeshError)
                return;

            hasLoggedNavMeshError = true;
            Debug.LogError($"[NightParadeDirector] {message}");
        }

        private void EnsureAudioSources()
        {
            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.spatialBlend = 0f;
                sfxSource.playOnAwake = false;
                sfxSource.loop = false;
            }

            if (blackoutAmbienceSource == null)
            {
                blackoutAmbienceSource = gameObject.AddComponent<AudioSource>();
                blackoutAmbienceSource.spatialBlend = 0f;
                blackoutAmbienceSource.playOnAwake = false;
                blackoutAmbienceSource.loop = true;
            }
        }

        #endregion

        #region Event Phase State Machine

        private void UpdateCooldownPhase()
        {
            if (pauseTriggerWhenPlayerBusyOrDead && IsPlayerDead())
                return;

            phaseTimer -= Time.deltaTime;
            if (phaseTimer > 0f)
                return;

            if (pauseTriggerWhenPlayerBusyOrDead && IsPlayerBusyOrDead())
                return;

            BeginWarningPhase();
        }

        private void BeginWarningPhase()
        {
            enemyNavQueryFilter = ResolveEnemyNavQueryFilter();
            if (GetFirstValidEnemyPrefab() == null)
            {
                AbortEventSafely("No valid enemyPrefab assigned -> aborting Night Parade event.", disableDirector: false);
                return;
            }

            if (!IsNavMeshReadyOnCurrentFloor(enemyNavQueryFilter))
            {
                AbortEventSafely($"NavMesh is not ready on the current floor (AgentTypeID={enemyNavQueryFilter.agentTypeID}, AreaMask={enemyNavQueryFilter.areaMask}) -> aborting event before blackout.", disableDirector: false);
                return;
            }

            if (cachedLights.Count == 0 && cachedEmissives.Count == 0)
                CacheMapLights();

            currentPhase = ParadePhase.Warning;
            lightsCurrentlyModified = true;
            SetStoryDirectorSuspended(true);

            bool useClipDuration = matchWarningToAudioClip && warningClip != null && warningClip.length > 0.05f;
            float effectiveWarningDuration = useClipDuration ? warningClip.length : warningDuration;
            phaseTimer = effectiveWarningDuration;
            waitingForWarningAudio = useClipDuration;
            warningAudioGraceTimer = 0.25f;

            if (warningClip != null && sfxSource != null)
            {
                sfxSource.Stop();
                sfxSource.clip = warningClip;
                sfxSource.loop = false;
                sfxSource.Play();
            }

            Debug.Log($"[NightParadeDirector] WARNING: Map lights flickering; blackout in {effectiveWarningDuration:0.0}s{(useClipDuration ? " (matched to Warning Clip length)" : string.Empty)}.");
        }

        private void UpdateWarningPhase()
        {
            phaseTimer -= Time.deltaTime;
            ApplyWarningFlicker();

            if (phaseTimer > 0f)
                return;

            // Ensure the warning clip finishes playing (capped at 0.25s grace in case audio is muted or delayed)
            if (waitingForWarningAudio && sfxSource != null && sfxSource.clip == warningClip && sfxSource.isPlaying && warningAudioGraceTimer > 0f)
            {
                warningAudioGraceTimer -= Time.deltaTime;
                return;
            }

            waitingForWarningAudio = false;
            BeginBlackoutPhase();
        }

        private void BeginBlackoutPhase()
        {
            enemyNavQueryFilter = ResolveEnemyNavQueryFilter();
            if (!IsNavMeshReadyOnCurrentFloor(enemyNavQueryFilter))
            {
                AbortEventSafely($"NavMesh is no longer ready on the current floor before blackout (AgentTypeID={enemyNavQueryFilter.agentTypeID}, AreaMask={enemyNavQueryFilter.areaMask}) -> aborting blackout and restoring lights.", disableDirector: false);
                return;
            }

            currentPhase = ParadePhase.BlackoutActive;
            phaseTimer = blackoutDuration;
            enforceBlackoutTimer = enforceBlackoutInterval;
            lightsCurrentlyModified = true;

            SetAllMapLightsOff();
            int spawnedCount = SpawnSwarmOnMap();
            if (spawnedCount <= 0)
            {
                AbortEventSafely("Failed to spawn any valid enemies on the NavMesh -> aborting blackout and restoring all map lights.", disableDirector: false);
                return;
            }

            PlayGlobalSfx(blackoutSnapClip);
            StartBlackoutAmbience();

            Debug.Log($"[NightParadeDirector] BLACKOUT ACTIVE: Spawned {spawnedCount}/{spawnCount} enemies for {blackoutDuration:0.0}s.");
        }

        private void UpdateBlackoutPhase()
        {
            phaseTimer -= Time.deltaTime;

            enforceBlackoutTimer -= Time.deltaTime;
            if (enforceBlackoutTimer <= 0f)
            {
                enforceBlackoutTimer = enforceBlackoutInterval;
                EnforceBlackoutLightsOff();
            }

            if (phaseTimer <= 0f)
            {
                EndBlackoutAndRestore();
            }
        }

        private void EndBlackoutAndRestore()
        {
            StopWarningAudioIfPlaying();
            StopBlackoutAmbience();
            RestoreAllMapLights();
            PlayGlobalSfx(lightsRestoreClip);
            DespawnAllActiveEnemies();
            SetStoryDirectorSuspended(false);

            currentPhase = ParadePhase.Cooldown;
            phaseTimer = eventInterval;

            Debug.Log($"[NightParadeDirector] EVENT ENDED: Restored all map lights and despawned remaining enemies. Next event in {eventInterval:0.0}s.");
        }

        private void AbortEventSafely(string errorMessage, bool disableDirector)
        {
            LogNavMeshErrorOnce(errorMessage);
            ForceCleanupEventState();

            if (disableDirector)
            {
                currentPhase = ParadePhase.Disabled;
            }
            else
            {
                currentPhase = ParadePhase.Cooldown;
                phaseTimer = eventInterval;
            }
        }

        private void ForceCleanupEventState()
        {
            waitingForWarningAudio = false;
            StopWarningAudioIfPlaying();
            StopBlackoutAmbience();

            if (lightsCurrentlyModified)
            {
                RestoreAllMapLights();
            }

            DespawnAllActiveEnemies();
            SetStoryDirectorSuspended(false);
        }

        private void StopWarningAudioIfPlaying()
        {
            if (sfxSource != null && sfxSource.isPlaying && sfxSource.clip == warningClip)
            {
                sfxSource.Stop();
            }
        }

        #endregion

        #region Public & Inspector Debug Controls

        [ContextMenu("Trigger Night Parade Now")]
        public void TriggerEventNow()
        {
            if (!Application.isPlaying) return;

            if (currentPhase == ParadePhase.Booting || currentPhase == ParadePhase.Disabled)
            {
                Debug.LogWarning($"[NightParadeDirector] Cannot trigger event right now (CurrentPhase={currentPhase}).");
                return;
            }

            if (currentPhase == ParadePhase.Cooldown)
            {
                BeginWarningPhase();
            }
        }

        [ContextMenu("End Night Parade Now")]
        public void EndEventNow()
        {
            if (!Application.isPlaying) return;

            if (currentPhase == ParadePhase.Warning || currentPhase == ParadePhase.BlackoutActive)
            {
                EndBlackoutAndRestore();
            }
        }

        [ContextMenu("Disable Night Parade Permanently")]
        public void StopAndDisablePermanently()
        {
            StopAndDisablePermanently(playRestoreSfx: true);
        }

        /// <summary>
        /// Immediately cancels any active warning/blackout, restores map lights, despawns active Night Parade enemies,
        /// and prevents any future blackout events from starting.
        /// </summary>
        public void StopAndDisablePermanently(bool playRestoreSfx)
        {
            if (!Application.isPlaying)
                return;

            if (currentPhase == ParadePhase.Disabled)
                return;

            bool shouldPlayRestoreSfx = playRestoreSfx &&
                (lightsCurrentlyModified || currentPhase == ParadePhase.Warning || currentPhase == ParadePhase.BlackoutActive);

            if (bootCoroutine != null)
            {
                StopCoroutine(bootCoroutine);
                bootCoroutine = null;
            }

            ForceCleanupEventState();

            if (shouldPlayRestoreSfx && lightsRestoreClip != null && sfxSource != null)
            {
                sfxSource.PlayOneShot(lightsRestoreClip);
            }

            currentPhase = ParadePhase.Disabled;
            phaseTimer = 0f;

            Debug.Log($"[NightParadeDirector] Permanently disabled (signal '{stopEventSignalId}'). Lights restored and future blackout events cancelled.");
        }

        private void SubscribeShutdownSignals()
        {
            GameFlagStore.FlagSet -= HandleStopSignal;
            GameFlagStore.FlagSet += HandleStopSignal;

            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised -= HandleStopSignal;
                missionEventChannel.OnSignalRaised += HandleStopSignal;
            }
        }

        private void UnsubscribeShutdownSignals()
        {
            GameFlagStore.FlagSet -= HandleStopSignal;

            if (missionEventChannel != null)
            {
                missionEventChannel.OnSignalRaised -= HandleStopSignal;
            }
        }

        private bool IsStopSignalAlreadySet()
        {
            if (string.IsNullOrEmpty(stopEventSignalId))
                return false;

            GameFlagStore store = GameFlagStore.FindActiveStore();
            return store != null && store.Has(stopEventSignalId);
        }

        private void HandleStopSignal(string raisedSignalId)
        {
            if (string.IsNullOrEmpty(stopEventSignalId) || string.IsNullOrEmpty(raisedSignalId))
                return;

            if (!string.Equals(raisedSignalId, stopEventSignalId, System.StringComparison.Ordinal))
                return;

            StopAndDisablePermanently(playRestoreSfx: true);
        }

        #endregion

        #region Map Lights Control (Zero Material Cloning)

        private void CacheMapLights()
        {
            cachedLights.Clear();
            cachedEmissives.Clear();

            HashSet<Renderer> seenRenderers = new HashSet<Renderer>();

            Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < allLights.Length; i++)
            {
                Light l = allLights[i];
                if (l == null) continue;
                if (IsPlayerOrFlashlightObject(l.transform)) continue;
                if (!IsInLayerMask(l.gameObject.layer, mapLightLayer)) continue;

                cachedLights.Add(new CachedLight
                {
                    light = l,
                    originalEnabled = l.enabled,
                    originalIntensity = l.intensity
                });

                if (controlEmissiveMeshes)
                {
                    TryCacheEmissiveRenderers(l.GetComponentsInParent<Renderer>(), seenRenderers);
                }
            }

            if (controlEmissiveMeshes)
            {
                Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    Renderer r = allRenderers[i];
                    if (r == null || seenRenderers.Contains(r)) continue;
                    if (IsPlayerOrFlashlightObject(r.transform)) continue;
                    if (!IsInLayerMask(r.gameObject.layer, mapLightLayer)) continue;

                    TryCacheSingleEmissiveRenderer(r, seenRenderers);
                }
            }
        }

        private void TryCacheEmissiveRenderers(Renderer[] renderers, HashSet<Renderer> seen)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                TryCacheSingleEmissiveRenderer(renderers[i], seen);
            }
        }

        private void TryCacheSingleEmissiveRenderer(Renderer r, HashSet<Renderer> seen)
        {
            if (r == null || !seen.Add(r)) return;

            // IMPORTANT: Read sharedMaterials to avoid cloning materials across ceiling tiles.
            // Use GetVector (raw Linear HDR) and store materialIndex to prevent sRGB-to-Linear over-brightening
            // and avoid overriding non-emissive sub-materials on the same MeshRenderer.
            Material[] sharedMats = r.sharedMaterials;
            if (sharedMats == null || sharedMats.Length == 0) return;

            for (int i = 0; i < sharedMats.Length; i++)
            {
                Material mat = sharedMats[i];
                if (mat == null || !mat.HasProperty(EmissiveColorId)) continue;

                Vector4 emissiveLinear = mat.GetVector(EmissiveColorId);
                float maxRgb = Mathf.Max(emissiveLinear.x, Mathf.Max(emissiveLinear.y, emissiveLinear.z));
                if (maxRgb > 0.001f)
                {
                    cachedEmissives.Add(new CachedEmissiveRenderer
                    {
                        renderer = r,
                        materialIndex = i,
                        originalEmissiveLinear = emissiveLinear
                    });
                }
            }
        }

        private void ApplyWarningFlicker()
        {
            float noise = Mathf.PerlinNoise(Time.time * flickerSpeed, 0.37f);
            float pulse = Mathf.PerlinNoise(Time.time * flickerSpeed * 2.3f, 7.13f);

            // Produce erratic power-failure flicker while keeping multiplier within [0..1] (never brighter than original)
            float multiplier = pulse < 0.25f
                ? 0f
                : Mathf.Lerp(flickerMinMultiplier, 1f, noise);

            for (int i = 0; i < cachedLights.Count; i++)
            {
                CachedLight entry = cachedLights[i];
                if (entry.light == null || !entry.originalEnabled) continue;

                entry.light.enabled = multiplier > 0.01f;
                entry.light.intensity = entry.originalIntensity * multiplier;
            }

            if (controlEmissiveMeshes)
            {
                for (int i = 0; i < cachedEmissives.Count; i++)
                {
                    CachedEmissiveRenderer entry = cachedEmissives[i];
                    if (entry.renderer == null) continue;

                    Vector4 orig = entry.originalEmissiveLinear;
                    entry.renderer.GetPropertyBlock(propBlock, entry.materialIndex);
                    propBlock.SetVector(EmissiveColorId, new Vector4(
                        orig.x * multiplier,
                        orig.y * multiplier,
                        orig.z * multiplier,
                        orig.w));
                    entry.renderer.SetPropertyBlock(propBlock, entry.materialIndex);
                }
            }
        }

        private void SetAllMapLightsOff()
        {
            for (int i = 0; i < cachedLights.Count; i++)
            {
                CachedLight entry = cachedLights[i];
                if (entry.light == null) continue;

                entry.light.intensity = 0f;
                entry.light.enabled = false;
            }

            if (controlEmissiveMeshes)
            {
                for (int i = 0; i < cachedEmissives.Count; i++)
                {
                    CachedEmissiveRenderer entry = cachedEmissives[i];
                    if (entry.renderer == null) continue;

                    entry.renderer.GetPropertyBlock(propBlock, entry.materialIndex);
                    propBlock.SetVector(EmissiveColorId, Vector4.zero);
                    entry.renderer.SetPropertyBlock(propBlock, entry.materialIndex);
                }
            }
        }

        private void EnforceBlackoutLightsOff()
        {
            for (int i = 0; i < cachedLights.Count; i++)
            {
                Light l = cachedLights[i].light;
                if (l != null && l.enabled)
                {
                    l.intensity = 0f;
                    l.enabled = false;
                }
            }
        }

        private void RestoreAllMapLights()
        {
            for (int i = 0; i < cachedLights.Count; i++)
            {
                CachedLight entry = cachedLights[i];
                if (entry.light == null) continue;

                entry.light.intensity = entry.originalIntensity;
                entry.light.enabled = entry.originalEnabled;
            }

            if (controlEmissiveMeshes)
            {
                for (int i = 0; i < cachedEmissives.Count; i++)
                {
                    CachedEmissiveRenderer entry = cachedEmissives[i];
                    if (entry.renderer == null) continue;

                    // Clear the PropertyBlock override on the exact sub-material to restore original material appearance
                    entry.renderer.SetPropertyBlock(null, entry.materialIndex);
                }
            }

            lightsCurrentlyModified = false;
        }

        private bool IsPlayerOrFlashlightObject(Transform t)
        {
            if (t == null) return false;
            if (playerTransform != null && (t == playerTransform || t.IsChildOf(playerTransform)))
                return true;
            if (t.GetComponentInParent<FlashlightController>() != null)
                return true;

            return false;
        }

        private static bool IsInLayerMask(int layer, LayerMask mask)
        {
            return ((1 << layer) & mask.value) != 0;
        }

        #endregion

        #region Walkable Cells & Swarm Spawning

        private void CacheWalkablePositions(WorldData world)
        {
            walkableCellsByFloor.Clear();
            allWalkableCells.Clear();

            if (world == null || world.Floors == null) return;

            float halfCell = cellSize * 0.5f;

            foreach (FloorData floor in world.Floors)
            {
                if (floor == null || floor.Chunks == null) continue;

                if (!walkableCellsByFloor.TryGetValue(floor.FloorIndex, out List<Vector3> floorList))
                {
                    floorList = new List<Vector3>(128);
                    walkableCellsByFloor[floor.FloorIndex] = floorList;
                }

                foreach (ChunkData chunk in floor.Chunks)
                {
                    if (chunk == null || chunk.Grid == null) continue;

                    GridData grid = chunk.Grid;
                    for (int x = 0; x < grid.GridWidth; x++)
                    {
                        for (int y = 0; y < grid.GridHeight; y++)
                        {
                            CellData cell = grid.GetCell(x, y);
                            if (cell != null && cell.Floor != null && cell.Floor.Walkable)
                            {
                                Vector3 pos = new Vector3(
                                    cell.CellX * cellSize + halfCell,
                                    floor.FloorIndex * floorHeight,
                                    cell.CellY * cellSize + halfCell
                                );
                                floorList.Add(pos);
                                allWalkableCells.Add(pos);
                            }
                        }
                    }
                }
            }
        }

        private int SpawnSwarmOnMap()
        {
            DespawnAllActiveEnemies();

            if (GetFirstValidEnemyPrefab() == null)
            {
                Debug.LogWarning("[NightParadeDirector] No enemyPrefab assigned in Inspector -> skipping swarm spawn.");
                return 0;
            }

            List<Vector3> sourcePool = ResolveSpawnCellPool();
            if (sourcePool == null || sourcePool.Count == 0)
            {
                Debug.LogWarning("[NightParadeDirector] No walkable floor cells found for swarm spawning.");
                return 0;
            }

            candidateBuffer.Clear();
            chosenSpawnPositions.Clear();

            Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;
            float minDistSqr = minDistanceFromPlayer * minDistanceFromPlayer;
            float maxDistSqr = maxDistanceFromPlayer > 0f ? maxDistanceFromPlayer * maxDistanceFromPlayer : float.MaxValue;

            for (int i = 0; i < sourcePool.Count; i++)
            {
                Vector3 pos = sourcePool[i];
                if (playerTransform != null)
                {
                    Vector3 delta = pos - playerPos;
                    delta.y = 0f;
                    float sqrDist = delta.sqrMagnitude;
                    if (sqrDist < minDistSqr || sqrDist > maxDistSqr)
                        continue;
                }

                candidateBuffer.Add(pos);
            }

            // Fallback to the full pool if the map is smaller than minDistanceFromPlayer
            if (candidateBuffer.Count == 0)
            {
                candidateBuffer.AddRange(sourcePool);
            }

            ShuffleList(candidateBuffer);

            // Pass 1: Maintain target spacing between enemies
            TrySelectSpawnPoints(candidateBuffer, minSpacingBetweenEnemies, spawnCount, enemyNavQueryFilter);

            // Pass 2: Relax spacing on tight maps if not enough spawn points were found
            if (chosenSpawnPositions.Count < spawnCount && minSpacingBetweenEnemies > 1f)
            {
                TrySelectSpawnPoints(candidateBuffer, minSpacingBetweenEnemies * 0.4f, spawnCount, enemyNavQueryFilter);
            }

            for (int i = 0; i < chosenSpawnPositions.Count; i++)
            {
                GameObject prefab = PickEnemyPrefab(i);
                if (prefab == null) continue;

                Vector3 spawnPos = chosenSpawnPositions[i];
                NavMeshQueryFilter prefabFilter = ResolveEnemyNavQueryFilter(prefab);
                if (prefabFilter.agentTypeID != enemyNavQueryFilter.agentTypeID || prefabFilter.areaMask != enemyNavQueryFilter.areaMask)
                {
                    if (!TrySampleOnSameFloor(spawnPos, prefabFilter, out NavMeshHit variantHit))
                        continue;
                    spawnPos = variantHit.position;
                }

                Quaternion randomYaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                GameObject obj = Instantiate(prefab, spawnPos, randomYaw, transform);

                NightParadeEnemy enemy = obj.GetComponent<NightParadeEnemy>();
                NavMeshAgent agent = obj.GetComponent<NavMeshAgent>();

                if (enemy == null || agent == null || !agent.isActiveAndEnabled)
                {
                    Debug.LogWarning($"[NightParadeDirector] Prefab '{prefab.name}' is missing NightParadeEnemy or an enabled NavMeshAgent -> destroying instance.");
                    obj.SetActive(false);
                    Destroy(obj);
                    continue;
                }

                bool warped = agent.Warp(spawnPos);
                if (!warped || !agent.isOnNavMesh)
                {
                    Debug.LogWarning($"[NightParadeDirector] NavMeshAgent.Warp failed or agent is not on NavMesh at {spawnPos} -> destroying instance.");
                    obj.SetActive(false);
                    Destroy(obj);
                    continue;
                }

                enemy.OnRemovedFromWorld += HandleEnemyRemoved;
                activeEnemies.Add(enemy);
            }

            return activeEnemies.Count;
        }

        private List<Vector3> ResolveSpawnCellPool()
        {
            if (!focusPlayerFloorOnly || playerTransform == null)
                return allWalkableCells;

            int playerFloor = ResolveFloorIndex(playerTransform.position.y);
            if (walkableCellsByFloor.TryGetValue(playerFloor, out List<Vector3> floorCells) && floorCells.Count > 0)
                return floorCells;

            // Fallback to all walkable cells if the player's current floor has no cached cells
            return allWalkableCells;
        }

        private int ResolveFloorIndex(float worldY)
        {
            float height = floorHeight > 0.01f ? floorHeight : 5f;
            return Mathf.RoundToInt(worldY / height);
        }

        private void TrySelectSpawnPoints(List<Vector3> shuffledCandidates, float minSpacing, int targetCount, NavMeshQueryFilter filter)
        {
            float spacingSqr = minSpacing * minSpacing;

            for (int i = 0; i < shuffledCandidates.Count && chosenSpawnPositions.Count < targetCount; i++)
            {
                Vector3 candidate = shuffledCandidates[i];

                if (!TrySampleOnSameFloor(candidate, filter, out NavMeshHit hit))
                    continue;

                if (IsTooCloseToExisting(hit.position, spacingSqr))
                    continue;

                chosenSpawnPositions.Add(hit.position);
            }
        }

        private bool IsTooCloseToExisting(Vector3 pos, float minSpacingSqr)
        {
            if (minSpacingSqr <= 0.0001f) return false;

            for (int i = 0; i < chosenSpawnPositions.Count; i++)
            {
                Vector3 delta = chosenSpawnPositions[i] - pos;
                delta.y = 0f;
                if (delta.sqrMagnitude < minSpacingSqr)
                    return true;
            }

            return false;
        }

        private GameObject PickEnemyPrefab(int index)
        {
            bool hasExtra = extraEnemyPrefabs != null && extraEnemyPrefabs.Length > 0;
            if (!hasExtra) return enemyPrefab;

            int total = (enemyPrefab != null ? 1 : 0) + extraEnemyPrefabs.Length;
            if (total <= 0) return null;

            int slot = Random.Range(0, total);
            if (enemyPrefab != null)
            {
                if (slot == 0) return enemyPrefab;
                return extraEnemyPrefabs[slot - 1] != null ? extraEnemyPrefabs[slot - 1] : enemyPrefab;
            }

            return extraEnemyPrefabs[index % extraEnemyPrefabs.Length];
        }

        private void HandleEnemyRemoved(NightParadeEnemy enemy)
        {
            if (enemy == null) return;
            enemy.OnRemovedFromWorld -= HandleEnemyRemoved;
            activeEnemies.Remove(enemy);
        }

        private void DespawnAllActiveEnemies()
        {
            for (int i = activeEnemies.Count - 1; i >= 0; i--)
            {
                NightParadeEnemy enemy = activeEnemies[i];
                if (enemy != null)
                {
                    enemy.OnRemovedFromWorld -= HandleEnemyRemoved;
                    enemy.DespawnByEvent();
                }
            }

            activeEnemies.Clear();
        }

        private static void ShuffleList(List<Vector3> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                Vector3 tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        #endregion

        #region Helpers

        private void EnsurePlayerBound()
        {
            if (playerTransform == null)
                BindPlayer();
        }

        private void BindPlayer()
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
                playerHealth = playerObj.GetComponentInParent<HealthComponent>();
            }
        }

        private bool IsPlayerDead()
        {
            return playerHealth != null && playerHealth.IsDead;
        }

        private bool IsPlayerBusyOrDead()
        {
            return IsPlayerDead() || PlayerInteractionLock.IsBusy;
        }

        private void SetStoryDirectorSuspended(bool suspend)
        {
            if (!suspendStoryDirectorDuringEvent) return;
            if (suspendedStoryDirector == suspend) return;

            if (StoryEnemyDirector.Instance != null)
            {
                StoryEnemyDirector.Instance.SetHardSuspended(suspend);
                suspendedStoryDirector = suspend;
            }
            else if (!suspend)
            {
                suspendedStoryDirector = false;
            }
        }

        private void PlayGlobalSfx(AudioClip clip)
        {
            if (clip != null && sfxSource != null)
                sfxSource.PlayOneShot(clip);
        }

        private void StartBlackoutAmbience()
        {
            if (blackoutAmbienceSource == null || blackoutAmbienceLoopClip == null) return;

            blackoutAmbienceSource.clip = blackoutAmbienceLoopClip;
            blackoutAmbienceSource.loop = true;
            blackoutAmbienceSource.Play();
        }

        private void StopBlackoutAmbience()
        {
            if (blackoutAmbienceSource != null && blackoutAmbienceSource.isPlaying)
                blackoutAmbienceSource.Stop();
        }

        private static bool IsMultiplayerActive()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        #endregion
    }
}
