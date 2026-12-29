using System;
using System.Collections.Generic;
using TER.Items;
using TER.Player.Core;
using TER.TDKHOA.SaveSystem;
using Unity.Netcode;
using UnityEngine;
using PlayerInventory = TER.TDKHOA.Items.Inventory;

namespace TER.Cheats
{
    /// <summary>
    /// Automatically registers all scene-jump cheat codes defined in <see cref="SceneJumpCheatConfig"/>
    /// with the project's central <see cref="CheatCodes"/> system so typing a configured code jumps
    /// to its target scene from anywhere without attaching any component to scenes.
    /// </summary>
    public static class SceneJumpCheatCode
    {
        private const float TriggerCooldownSeconds = 1.0f;

        private static readonly List<IDisposable> ActiveRegistrations = new List<IDisposable>();
        private static SceneJumpCheatConfig activeConfig;
        private static float nextAllowedTriggerTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            SceneJumpCheatConfig.OnConfigChanged -= HandleConfigChanged;
            DisposeAllRegistrations();
            activeConfig = null;
            nextAllowedTriggerTime = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeFromConfig()
        {
            SceneJumpCheatConfig.OnConfigChanged -= HandleConfigChanged;
            SceneJumpCheatConfig.OnConfigChanged += HandleConfigChanged;

            activeConfig = SceneJumpCheatConfig.LoadDefault();
            if (activeConfig == null)
            {
                Debug.LogWarning(
                    $"[SceneJumpCheat] Missing config asset at '{SceneJumpCheatConfig.DefaultAssetPath}'. " +
                    "Create one via Assets > Create > The Empty Room > Cheats > Scene Jump Cheat Config.");
                return;
            }

            RegisterEntriesFromConfig(activeConfig);
        }

        private static void HandleConfigChanged(SceneJumpCheatConfig changedConfig)
        {
            if (changedConfig == null)
                return;

            activeConfig = changedConfig;
            RegisterEntriesFromConfig(activeConfig);
        }

        private static void RegisterEntriesFromConfig(SceneJumpCheatConfig config)
        {
            DisposeAllRegistrations();

            if (config == null || !config.EnableSceneJumpCheats || config.Entries == null)
                return;

            IReadOnlyList<SceneJumpCheatConfig.SceneCheatEntry> entries = config.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                SceneJumpCheatConfig.SceneCheatEntry entry = entries[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.cheatCode) || string.IsNullOrWhiteSpace(entry.sceneName))
                    continue;

                SceneJumpCheatConfig.SceneCheatEntry capturedEntry = entry;
                IDisposable registration = CheatCodes.Register(
                    capturedEntry.cheatCode,
                    () => HandleSceneCheatMatched(capturedEntry));
                ActiveRegistrations.Add(registration);
            }

            Debug.Log($"[SceneJumpCheat] Registered {ActiveRegistrations.Count} scene-jump cheat codes from '{config.name}'.");
        }

        private static void HandleSceneCheatMatched(SceneJumpCheatConfig.SceneCheatEntry entry)
        {
            if (activeConfig == null || !activeConfig.EnableSceneJumpCheats || entry == null)
                return;

            if (Time.unscaledTime < nextAllowedTriggerTime)
                return;

            if (!activeConfig.AllowDuringMultiplayer && IsMultiplayerSessionActive())
            {
                Debug.LogWarning("[SceneJumpCheat] Ignored scene jump while a multiplayer session is active.");
                return;
            }

            string targetSceneName = entry.sceneName.Trim();
            if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
            {
                Debug.LogWarning($"[SceneJumpCheat] Scene '{targetSceneName}' is not in Build Settings (code: '{entry.cheatCode}').");
                return;
            }

            nextAllowedTriggerTime = Time.unscaledTime + TriggerCooldownSeconds;
            PrepareInventoryCarryover(entry.preserveInventoryOnLoad, targetSceneName);
            PrepareRuntimeStateForSceneJump(entry.unlockCursorOnLoad);

            Debug.Log($"[SceneJumpCheat] Jumping to scene '{targetSceneName}' via cheat code '{entry.cheatCode}'.");
            GameSceneManager.Load(targetSceneName);
        }

        private static void PrepareInventoryCarryover(bool preserveInventory, string targetSceneName)
        {
            if (!preserveInventory)
            {
                LocalSaveSystem.ResetPendingLoadState();
                return;
            }

            PlayerInventory currentInventory = FindCurrentPlayerInventory();
            if (currentInventory == null || currentInventory.Items == null || currentInventory.Items.Count == 0)
            {
                LocalSaveSystem.ResetPendingLoadState();
                return;
            }

            LocalSaveData carryoverData = new LocalSaveData
            {
                SceneName = targetSceneName,
                SelectedSlot = currentInventory.SelectedSlot,
                InventoryItemIDs = new List<string>(currentInventory.Items.Count)
            };

            IReadOnlyList<ItemDefinition> items = currentInventory.Items;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition item = items[i];
                if (item != null && !string.IsNullOrWhiteSpace(item.Id))
                {
                    carryoverData.InventoryItemIDs.Add(item.Id);
                }
            }

            if (carryoverData.InventoryItemIDs.Count == 0)
            {
                LocalSaveSystem.ResetPendingLoadState();
                return;
            }

            LocalSaveSystem.PendingSaveData = carryoverData;
            LocalSaveSystem.IsLoadingFromSave = true;
            LocalSaveSystem.LoadInventoryOnly = true;

            Debug.Log($"[SceneJumpCheat] Carrying {carryoverData.InventoryItemIDs.Count} inventory item(s) into '{targetSceneName}'.");
        }

        private static PlayerInventory FindCurrentPlayerInventory()
        {
            GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
            if (taggedPlayer != null)
            {
                PlayerInventory onPlayer = taggedPlayer.GetComponent<PlayerInventory>() ??
                                           taggedPlayer.GetComponentInChildren<PlayerInventory>(true);
                if (onPlayer != null)
                    return onPlayer;
            }

            return UnityEngine.Object.FindFirstObjectByType<PlayerInventory>();
        }

        private static void PrepareRuntimeStateForSceneJump(bool unlockCursor)
        {
            Time.timeScale = 1f;
            PlayerInteractionLock.ForceInterruptAll();
            PlayerCameraController.LookLocked = false;

            if (unlockCursor)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private static bool IsMultiplayerSessionActive()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        private static void DisposeAllRegistrations()
        {
            for (int i = 0; i < ActiveRegistrations.Count; i++)
            {
                ActiveRegistrations[i]?.Dispose();
            }
            ActiveRegistrations.Clear();
        }
    }
}
