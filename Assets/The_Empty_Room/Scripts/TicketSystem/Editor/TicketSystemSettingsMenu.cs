#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TER.TicketSystem.Editor
{
    /// <summary>
    /// Editor utility that creates (or migrates/selects) the shared TicketSystemSettings asset
    /// under ScriptableObjects/Item and registers it in PlayerSettings Preloaded Assets so
    /// standalone builds load it automatically without needing a Resources folder.
    /// </summary>
    public static class TicketSystemSettingsMenu
    {
        private const string TargetFolder = "Assets/The_Empty_Room/ScriptableObjects/Item";
        private const string TargetAssetPath = TicketSystemSettings.DefaultAssetPath;
        private const string LegacyResourcesAssetPath = "Assets/The_Empty_Room/Resources/TicketSystemSettings.asset";

        [MenuItem("Tools/The Empty Room/Create or Select Ticket System Settings")]
        public static void CreateOrSelectSharedSettings()
        {
            EnsureFolderExists(TargetFolder);

            TicketSystemSettings asset = AssetDatabase.LoadAssetAtPath<TicketSystemSettings>(TargetAssetPath);
            if (asset == null)
            {
                asset = TryMigrateLegacyAsset() ?? CreateNewSettingsAsset();
            }

            RegisterInPreloadedAssets(asset);

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private static TicketSystemSettings TryMigrateLegacyAsset()
        {
            TicketSystemSettings legacy = AssetDatabase.LoadAssetAtPath<TicketSystemSettings>(LegacyResourcesAssetPath);
            if (legacy == null)
                return null;

            string moveError = AssetDatabase.MoveAsset(LegacyResourcesAssetPath, TargetAssetPath);
            if (!string.IsNullOrEmpty(moveError))
            {
                Debug.LogWarning($"[TicketSystem] Could not move legacy settings asset: {moveError}");
                return legacy;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[TicketSystem] Moved TicketSystemSettings to '{TargetAssetPath}'.");
            return AssetDatabase.LoadAssetAtPath<TicketSystemSettings>(TargetAssetPath);
        }

        private static TicketSystemSettings CreateNewSettingsAsset()
        {
            TicketSystemSettings asset = ScriptableObject.CreateInstance<TicketSystemSettings>();
            AssetDatabase.CreateAsset(asset, TargetAssetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[TicketSystem] Created shared settings asset at '{TargetAssetPath}'.");
            return asset;
        }

        private static void RegisterInPreloadedAssets(Object asset)
        {
            if (asset == null)
                return;

            Object[] currentAssets = PlayerSettings.GetPreloadedAssets();
            var updatedAssets = new List<Object>(currentAssets.Length + 1);
            bool alreadyRegistered = false;

            for (int i = 0; i < currentAssets.Length; i++)
            {
                Object entry = currentAssets[i];
                if (entry == null)
                    continue;

                if (entry == asset)
                {
                    alreadyRegistered = true;
                }

                updatedAssets.Add(entry);
            }

            if (!alreadyRegistered)
            {
                updatedAssets.Add(asset);
                PlayerSettings.SetPreloadedAssets(updatedAssets.ToArray());
                AssetDatabase.SaveAssets();
                Debug.Log("[TicketSystem] Registered TicketSystemSettings in PlayerSettings Preloaded Assets for standalone builds.");
            }
        }

        private static void EnsureFolderExists(string folderPath)
        {
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
                AssetDatabase.Refresh();
            }
        }
    }
}
#endif
