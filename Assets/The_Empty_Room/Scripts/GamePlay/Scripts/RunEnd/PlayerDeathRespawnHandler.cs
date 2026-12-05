using TER.EnemyAI;
using TER.Player.Core;
using TER.Player.Input;
using TER.TDKHOA.SaveSystem;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;

namespace TER.RunEnd
{
    /// <summary>
    /// Event-driven singleplayer death and in-place respawn handler (no Update polling).
    /// Listens to HealthComponent.OnDie to open Kiet's GameOverScreen via RunSession,
    /// then on Retry restores full health, grants post-respawn stealth/damage safety,
    /// teleports the player to SpawnPlayer, saves inventory via LocalSaveSystem, and resets Obunga if present.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Player Death Respawn Handler")]
    public class PlayerDeathRespawnHandler : MonoBehaviour
    {
        [Header("Spawn Point")]
        [Tooltip("Assign the SpawnPlayer EmptyObject directly here to avoid expensive scene searches at runtime.")]
        [SerializeField] private Transform spawnPlayer;

        [Tooltip("Fallback GameObject name searched once only if Spawn Player is left unassigned in the Inspector.")]
        [SerializeField] private string fallbackSpawnPointName = "SpawnPlayer";

        [Tooltip("Apply Spawn Player's Y-axis facing rotation when respawning.")]
        [SerializeField] private bool matchSpawnYawRotation = true;

        [Header("References (Optional - Auto-Resolved Once)")]
        [Tooltip("Player's HealthComponent. Assign directly if placed in the scene, or leave empty to bind automatically.")]
        [SerializeField] private HealthComponent playerHealth;

        [Tooltip("LocalSaveSystem used to save the player's inventory and safe position on respawn.")]
        [SerializeField] private LocalSaveSystem localSaveSystem;

        [Tooltip("ObungaPhaseManager to reset back to Phase 1 on respawn (e.g. Level 29). Leave empty on scenes without Obunga.")]
        [SerializeField] private ObungaPhaseManager obungaPhaseManager;

        [Header("Respawn Settings")]
        [Tooltip("ON: Intercept GameOverScreen's Retry button to respawn in-place without reloading the scene. OFF: Keep default scene reload on Retry.")]
        [SerializeField] private bool respawnInPlaceOnRetry = true;

        [Tooltip("Call LocalSaveSystem.UIButton_SaveGame() after teleporting to save full inventory and the safe respawn position.")]
        [SerializeField] private bool saveInventoryOnRespawn = true;

        [Tooltip("Reset ObungaPhaseManager back to Phase 1 on respawn when present in the scene.")]
        [SerializeField] private bool resetObungaOnRespawn = true;

        [Tooltip("Post-respawn safe window (seconds) during which enemies cannot see, chase, or damage the player (preserves active blackout events).")]
        [Min(0f)]
        [SerializeField] private float respawnSafeDuration = 6f;

        [Header("Lose UI Audio (Optional)")]
        [Tooltip("Optional 2D AudioSource used to play the Game Over sound. Auto-created on this GameObject if left unassigned.")]
        [SerializeField] private AudioSource loseAudioSource;

        [Tooltip("Optional 2D sound or jingle played when the Lose UI appears on player death.")]
        [SerializeField] private AudioClip loseUiClip;

        [Tooltip("Playback volume for Lose UI Clip.")]
        [Range(0f, 1f)]
        [SerializeField] private float loseUiVolume = 1f;

        [Tooltip("Stop Lose UI Clip immediately when the player clicks Retry and respawns.")]
        [SerializeField] private bool stopLoseAudioOnRespawn = true;

        [Header("Optional Events")]
        public UnityEvent OnPlayerDied;
        public UnityEvent OnPlayerRespawned;

        private Transform playerTransform;
        private bool healthSubscribed;
        private bool retrySubscribed;

        private void OnEnable()
        {
            if (IsMultiplayerActive())
                return;

            PlayerInputReader.OnLocalPlayerReady += HandleLocalPlayerReady;
            SubscribeRetryHandler();
            BindPlayerHealthIfNeeded();
        }

        private void Start()
        {
            if (IsMultiplayerActive())
                return;

            SubscribeRetryHandler();
            BindPlayerHealthIfNeeded();
            ResolveOptionalSceneReferencesOnce();
        }

        private void OnDisable()
        {
            PlayerInputReader.OnLocalPlayerReady -= HandleLocalPlayerReady;
            UnsubscribeRetryHandler();
            UnsubscribeHealth();
            StopLoseUiSound();
        }

        private void HandleLocalPlayerReady(PlayerInputReader reader)
        {
            if (reader == null || IsMultiplayerActive())
                return;

            HealthComponent health = reader.GetComponentInParent<HealthComponent>();
            if (health == null)
                health = reader.GetComponentInChildren<HealthComponent>(true);

            if (health != null)
            {
                BindPlayerHealth(health);
            }
        }

        private void HandlePlayerDied()
        {
            if (IsMultiplayerActive())
                return;

            CancelActivePlayerToolStates();

            OnPlayerDied?.Invoke();
            PlayLoseUiSound();

            if (RunSession.Instance != null)
            {
                RunSession.Instance.RequestEnd(string.Empty);
            }
            else
            {
                Debug.LogWarning("[PlayerDeathRespawnHandler] No active RunSession found in scene to display GameOverScreen.", this);
            }
        }

        private bool HandleInPlaceRetry()
        {
            if (!respawnInPlaceOnRetry || IsMultiplayerActive())
                return false;

            RespawnPlayerNow();
            return true;
        }

        /// <summary>
        /// Respawns the player in-place: restores full HP, grants respawn safety, teleports to SpawnPlayer,
        /// saves inventory via LocalSaveSystem, resets Obunga if present, and restores player controls.
        /// </summary>
        public void RespawnPlayerNow()
        {
            if (IsMultiplayerActive())
                return;

            BindPlayerHealthIfNeeded();
            ResolveOptionalSceneReferencesOnce();

            // 1. Reset RunSession, stop lose UI audio, cancel armed tools, and clear lose flags so future deaths can trigger again
            CancelActivePlayerToolStates();

            if (stopLoseAudioOnRespawn)
                StopLoseUiSound();

            if (RunSession.Instance != null)
                RunSession.Instance.ResetSession();
            LoseFlags.ClearFromPlayer();

            // 2. Restore full health (refills HP bar UI) and grant post-respawn stealth/damage safety
            if (playerHealth != null)
            {
                playerHealth.ResetHealth();
                if (respawnSafeDuration > 0f)
                {
                    playerHealth.GrantRespawnSafety(respawnSafeDuration);
                }
            }

            // 3. Teleport player to the assigned SpawnPlayer transform
            TeleportPlayerToSpawn();

            // 4. Save inventory (and safe SpawnPlayer position) via Quyen's LocalSaveSystem
            if (saveInventoryOnRespawn && localSaveSystem != null)
            {
                localSaveSystem.UIButton_SaveGame();
            }

            // 5. Reset Obunga back to Phase 1 if present on this scene (e.g. Level 29)
            if (resetObungaOnRespawn)
            {
                ResetActiveObungaInScene();
            }

            // 6. Unlock movement, camera look, and re-lock mouse cursor
            if (playerTransform != null)
            {
                PlayerMovementController movement = playerTransform.GetComponent<PlayerMovementController>();
                if (movement != null && !movement.enabled)
                    movement.enabled = true;
            }

            PlayerInteractionLock.SetBusy(false);
            PlayerCameraController.LookLocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            OnPlayerRespawned?.Invoke();

            Debug.Log($"[PlayerDeathRespawnHandler] Player respawned at '{(spawnPlayer != null ? spawnPlayer.name : "current position")}' with full HP and {respawnSafeDuration:0.0}s safety window.");
        }

        private void TeleportPlayerToSpawn()
        {
            if (playerTransform == null && playerHealth != null)
                playerTransform = playerHealth.transform;

            if (spawnPlayer == null && !string.IsNullOrWhiteSpace(fallbackSpawnPointName))
            {
                GameObject found = GameObject.Find(fallbackSpawnPointName);
                if (found != null)
                {
                    spawnPlayer = found.transform;
                    Debug.LogWarning($"[PlayerDeathRespawnHandler] Spawn Player was unassigned; fell back to finding '{fallbackSpawnPointName}'. Assign it in the Inspector to avoid scene search overhead.", this);
                }
            }

            if (playerTransform == null || spawnPlayer == null)
            {
                Debug.LogWarning("[PlayerDeathRespawnHandler] Cannot teleport player because Player or SpawnPlayer reference is missing.", this);
                return;
            }

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            bool hadEnabledController = cc != null && cc.enabled;
            if (hadEnabledController)
                cc.enabled = false;

            Rigidbody rb = playerTransform.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            playerTransform.position = spawnPlayer.position;
            if (matchSpawnYawRotation)
            {
                playerTransform.rotation = Quaternion.Euler(0f, spawnPlayer.eulerAngles.y, 0f);
            }

            Physics.SyncTransforms();

            if (hadEnabledController)
                cc.enabled = true;
        }

        private void BindPlayerHealthIfNeeded()
        {
            if (playerHealth != null)
            {
                BindPlayerHealth(playerHealth);
                return;
            }

            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj == null)
                return;

            HealthComponent health = playerObj.GetComponent<HealthComponent>();
            if (health == null)
                health = playerObj.GetComponentInParent<HealthComponent>();
            if (health == null)
                health = playerObj.GetComponentInChildren<HealthComponent>(true);

            if (health != null)
            {
                BindPlayerHealth(health);
            }
        }

        private void BindPlayerHealth(HealthComponent targetHealth)
        {
            if (targetHealth == null)
                return;

            if (playerHealth == targetHealth && healthSubscribed)
                return;

            UnsubscribeHealth();

            playerHealth = targetHealth;
            CharacterController cc = targetHealth.GetComponentInParent<CharacterController>();
            playerTransform = cc != null ? cc.transform : targetHealth.transform;
            playerHealth.OnDie.AddListener(HandlePlayerDied);
            healthSubscribed = true;
        }

        private void UnsubscribeHealth()
        {
            if (healthSubscribed && playerHealth != null)
            {
                playerHealth.OnDie.RemoveListener(HandlePlayerDied);
            }

            healthSubscribed = false;
        }

        private void SubscribeRetryHandler()
        {
            if (retrySubscribed || RunSession.Instance == null)
                return;

            RunSession.Instance.InPlaceRetryRequested += HandleInPlaceRetry;
            retrySubscribed = true;
        }

        private void UnsubscribeRetryHandler()
        {
            if (retrySubscribed && RunSession.Instance != null)
            {
                RunSession.Instance.InPlaceRetryRequested -= HandleInPlaceRetry;
            }

            retrySubscribed = false;
        }

        private void ResolveOptionalSceneReferencesOnce()
        {
            if (saveInventoryOnRespawn && (localSaveSystem == null || !localSaveSystem.gameObject.scene.IsValid()))
            {
                localSaveSystem = FindFirstObjectByType<LocalSaveSystem>();
            }

            if (resetObungaOnRespawn && (obungaPhaseManager == null || !obungaPhaseManager.gameObject.scene.IsValid()))
            {
                obungaPhaseManager = FindFirstObjectByType<ObungaPhaseManager>(FindObjectsInactive.Include);
            }
        }

        private void ResetActiveObungaInScene()
        {
            // Ignore prefab-asset references assigned in the Inspector; only reset live scene instances.
            if (obungaPhaseManager != null && obungaPhaseManager.gameObject.scene.IsValid())
            {
                obungaPhaseManager.ResetToInitialPhase();
                return;
            }

            ObungaPhaseManager[] managers = FindObjectsByType<ObungaPhaseManager>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            int resetCount = 0;
            for (int i = 0; i < managers.Length; i++)
            {
                ObungaPhaseManager manager = managers[i];
                if (manager == null || !manager.gameObject.scene.IsValid())
                    continue;

                obungaPhaseManager = manager;
                manager.ResetToInitialPhase();
                resetCount++;
            }

            if (resetCount > 0)
                return;

            // Fallback in case standalone TheWatcherEnemy / ThatThingEnemy instances exist without ObungaPhaseManager
            ThatThingEnemy[] thatThings = FindObjectsByType<ThatThingEnemy>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < thatThings.Length; i++)
            {
                if (thatThings[i] != null && thatThings[i].gameObject.scene.IsValid())
                    thatThings[i].ResetPhaseToHidden();
            }

            TheWatcherEnemy[] watchers = FindObjectsByType<TheWatcherEnemy>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < watchers.Length; i++)
            {
                if (watchers[i] != null && watchers[i].gameObject.scene.IsValid())
                    watchers[i].ResetPhaseToInitial();
            }
        }

        private void PlayLoseUiSound()
        {
            if (loseUiClip == null)
                return;

            EnsureLoseAudioSource();
            if (loseAudioSource == null)
                return;

            loseAudioSource.Stop();
            loseAudioSource.clip = loseUiClip;
            loseAudioSource.volume = Mathf.Clamp01(loseUiVolume);
            loseAudioSource.loop = false;
            loseAudioSource.Play();
        }

        private void StopLoseUiSound()
        {
            if (loseAudioSource != null && loseAudioSource.isPlaying && loseAudioSource.clip == loseUiClip)
            {
                loseAudioSource.Stop();
            }
        }

        private void EnsureLoseAudioSource()
        {
            if (loseAudioSource != null)
                return;

            loseAudioSource = GetComponent<AudioSource>();
            if (loseAudioSource == null)
            {
                loseAudioSource = gameObject.AddComponent<AudioSource>();
            }

            loseAudioSource.spatialBlend = 0f;
            loseAudioSource.playOnAwake = false;
            loseAudioSource.loop = false;
        }

        private void CancelActivePlayerToolStates()
        {
            Transform target = playerTransform != null
                ? playerTransform
                : (playerHealth != null ? playerHealth.transform : null);

            if (target == null)
                return;

            // Prevent an armed bomb fuse or active throw charge from ticking through Game Over
            // and consuming the currently selected inventory slot on respawn.
            TER.Items.PlayerBombHandler bombHandler = target.GetComponent<TER.Items.PlayerBombHandler>();
            if (bombHandler != null)
                bombHandler.CancelBombArming();

            TER.TDKHOA.Items.ItemThrowController throwController = target.GetComponent<TER.TDKHOA.Items.ItemThrowController>();
            if (throwController != null)
                throwController.CancelCharge();
        }

        private static bool IsMultiplayerActive()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }
    }
}
