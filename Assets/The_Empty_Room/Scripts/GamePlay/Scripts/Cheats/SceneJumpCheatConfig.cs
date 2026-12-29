using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Cheats
{
    /// <summary>
    /// ScriptableObject configuration for scene-jump cheat codes.
    /// Stored under Resources so a single Inspector asset controls all codes across every scene
    /// in both the Unity Editor and standalone builds without hardcoding scenes in C#.
    /// </summary>
    [CreateAssetMenu(
        fileName = "SceneJumpCheatConfig",
        menuName = "The Empty Room/Cheats/Scene Jump Cheat Config")]
    public sealed class SceneJumpCheatConfig : ScriptableObject
    {
        public const string DefaultResourcesPath = "SceneJumpCheatConfig";
        public const string DefaultAssetPath = "Assets/The_Empty_Room/ScriptableObjects/Variables/SceneJumpCheatConfig.asset";

        [Serializable]
        public sealed class SceneCheatEntry
        {
            [Tooltip("Alphanumeric cheat code to type (letters and digits only, case-insensitive).")]
            public string cheatCode;

            [Tooltip("Exact scene name as listed in Build Settings (without .unity extension).")]
            public string sceneName;

            [Tooltip("Unlock and show the mouse cursor before loading (recommended for menu scenes).")]
            public bool unlockCursorOnLoad;

            [Tooltip("Carry the current player's inventory and selected slot into the destination scene via LocalSaveSystem (in-memory only, does not overwrite disk save).")]
            public bool preserveInventoryOnLoad;
        }

        [Header("Scene Jump Cheat Settings")]
        [Tooltip("Master switch to enable or disable all scene-jump cheat codes.")]
        [SerializeField] private bool enableSceneJumpCheats = true;

        [Tooltip("Allow jumping scenes even when a Netcode multiplayer session is actively running.")]
        [SerializeField] private bool allowDuringMultiplayer = false;

        [Tooltip("Mapping between typed cheat codes and target Build Settings scene names.")]
        [SerializeField] private List<SceneCheatEntry> entries = new List<SceneCheatEntry>();

        private static SceneJumpCheatConfig cachedDefault;

        /// <summary>
        /// Raised when this config asset is modified in the Inspector during Play Mode.
        /// </summary>
        public static event Action<SceneJumpCheatConfig> OnConfigChanged;

        public bool EnableSceneJumpCheats => enableSceneJumpCheats;
        public bool AllowDuringMultiplayer => allowDuringMultiplayer;
        public IReadOnlyList<SceneCheatEntry> Entries => entries;

        private void OnEnable()
        {
            // Automatically registers the asset when loaded via PlayerSettings Preloaded Assets.
            if (!string.IsNullOrEmpty(name))
            {
                cachedDefault = this;
            }
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                OnConfigChanged?.Invoke(this);
            }
        }

        /// <summary>
        /// Loads the shared config asset from Preloaded Assets, Resources, or anywhere in the project (Editor).
        /// Works regardless of folder location in both Editor and standalone builds.
        /// </summary>
        public static SceneJumpCheatConfig LoadDefault()
        {
            if (cachedDefault != null)
                return cachedDefault;

            cachedDefault = Resources.Load<SceneJumpCheatConfig>(DefaultResourcesPath);
            if (cachedDefault != null)
                return cachedDefault;

#if UNITY_EDITOR
            cachedDefault = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneJumpCheatConfig>(DefaultAssetPath);
            if (cachedDefault != null)
                return cachedDefault;

            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:SceneJumpCheatConfig");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                SceneJumpCheatConfig found = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneJumpCheatConfig>(path);
                if (found != null)
                {
                    cachedDefault = found;
                    return cachedDefault;
                }
            }
#endif

            return null;
        }
    }
}
