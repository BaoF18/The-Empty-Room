#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace TER.EditorTools
{
    /// <summary>
    /// Audits and repairs NGO NetworkObject GlobalObjectIdHash values and NetworkPrefabsList assets
    /// using Unity's built-in NetworkObject.OnValidate() hash calculation (never inventing fake hashes).
    /// </summary>
    public static class NetworkPrefabHashFixerEditor
    {
        private static readonly MethodInfo NetworkObjectOnValidateMethod =
            typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static readonly FieldInfo GlobalObjectIdHashField =
            typeof(NetworkObject).GetField("GlobalObjectIdHash", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static uint GetGlobalObjectIdHash(NetworkObject netObj)
        {
            if (netObj == null)
            {
                return 0;
            }

            if (GlobalObjectIdHashField != null && GlobalObjectIdHashField.GetValue(netObj) is uint reflectedHash)
            {
                return reflectedHash;
            }

            var serialized = new SerializedObject(netObj);
            var prop = serialized.FindProperty("GlobalObjectIdHash");
            return prop != null ? prop.uintValue : 0u;
        }

        [MenuItem("Tools/TER/Fix Duplicate NetworkObject Hashes")]
        public static void FixDuplicateNetworkObjectHashes()
        {
            int prefabsResynced = 0;
            int listsCleaned = 0;
            int invalidEntriesRemoved = 0;
            int duplicateEntriesRemoved = 0;
            var nestedWarnings = new List<string>();

            try
            {
                AssetDatabase.StartAssetEditing();
                prefabsResynced = ResyncAllPrefabNetworkObjectHashes(nestedWarnings);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();

            // Clean all NetworkPrefabsList assets after hashes are refreshed on disk.
            string[] listGuids = AssetDatabase.FindAssets("t:NetworkPrefabsList");
            foreach (string guid in listGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path);
                if (prefabsList == null)
                {
                    continue;
                }

                if (CleanNetworkPrefabsList(prefabsList, out int removedInvalid, out int removedDup))
                {
                    listsCleaned++;
                    invalidEntriesRemoved += removedInvalid;
                    duplicateEntriesRemoved += removedDup;
                    EditorUtility.SetDirty(prefabsList);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Run post-fix audit to confirm zero collisions and zero zero-hashes.
            string auditReport = BuildAuditReport(out int remainingCollisions, out int remainingZeroHashes, out int remainingListIssues);

            var summary = new StringBuilder();
            summary.AppendLine("[NetworkPrefabHashFixer] Completed.");
            summary.AppendLine($"- Prefab NetworkObject hashes resynced & saved: {prefabsResynced}");
            summary.AppendLine($"- NetworkPrefabsList assets cleaned: {listsCleaned} (invalid removed: {invalidEntriesRemoved}, duplicates removed: {duplicateEntriesRemoved})");
            summary.AppendLine($"- Remaining hash collisions across prefabs: {remainingCollisions}");
            summary.AppendLine($"- Remaining GlobalObjectIdHash == 0 prefabs: {remainingZeroHashes}");
            summary.AppendLine($"- Remaining NetworkPrefabsList issues: {remainingListIssues}");

            if (nestedWarnings.Count > 0)
            {
                summary.AppendLine($"- Prefabs with nested child NetworkObjects ({nestedWarnings.Count}):");
                foreach (string w in nestedWarnings)
                {
                    summary.AppendLine($"  * {w}");
                }
            }

            summary.AppendLine();
            summary.Append(auditReport);

            if (remainingCollisions == 0 && remainingZeroHashes == 0 && remainingListIssues == 0)
            {
                Debug.Log(summary.ToString());
            }
            else
            {
                Debug.LogWarning(summary.ToString());
            }

            EditorUtility.DisplayDialog(
                "TER NetworkObject Hash Fixer",
                $"Done!\n\n" +
                $"Prefabs resynced: {prefabsResynced}\n" +
                $"Lists cleaned: {listsCleaned} (invalid: {invalidEntriesRemoved}, duplicates: {duplicateEntriesRemoved})\n" +
                $"Remaining collisions: {remainingCollisions}\n" +
                $"Remaining zero hashes: {remainingZeroHashes}\n" +
                $"Remaining list issues: {remainingListIssues}",
                "OK");
        }

        [MenuItem("Tools/TER/Audit NetworkObject Hashes")]
        public static void AuditNetworkObjectHashes()
        {
            string report = BuildAuditReport(out int collisions, out int zeroHashes, out int listIssues);
            if (collisions == 0 && zeroHashes == 0 && listIssues == 0)
            {
                Debug.Log("[NetworkPrefabHashFixer] Audit PASSED (0 collisions, 0 zero hashes, 0 list issues).\n" + report);
            }
            else
            {
                Debug.LogWarning($"[NetworkPrefabHashFixer] Audit found issues (collisions={collisions}, zeroHashes={zeroHashes}, listIssues={listIssues}).\n{report}");
            }
        }

        private static int ResyncAllPrefabNetworkObjectHashes(List<string> nestedWarnings)
        {
            if (NetworkObjectOnValidateMethod == null)
            {
                Debug.LogError("[NetworkPrefabHashFixer] Could not locate NetworkObject.OnValidate via reflection.");
                return 0;
            }

            int updatedCount = 0;
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });

            foreach (string guid in prefabGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root == null)
                {
                    continue;
                }

                var allNetObjs = root.GetComponentsInChildren<NetworkObject>(true);
                if (allNetObjs.Length == 0)
                {
                    continue;
                }

                if (allNetObjs.Length > 1)
                {
                    nestedWarnings.Add($"{path} ({allNetObjs.Length} NetworkObjects)");
                }

                bool prefabChanged = false;
                foreach (var netObj in allNetObjs)
                {
                    if (netObj == null)
                    {
                        continue;
                    }

                    uint beforeHash = GetGlobalObjectIdHash(netObj);
                    NetworkObjectOnValidateMethod.Invoke(netObj, null);
                    uint afterHash = GetGlobalObjectIdHash(netObj);

                    if (afterHash != beforeHash)
                    {
                        EditorUtility.SetDirty(netObj);
                        EditorUtility.SetDirty(root);
                        prefabChanged = true;
                        Debug.Log($"[NetworkPrefabHashFixer] Updated hash for {path}: {beforeHash} -> {afterHash}");
                    }
                }

                if (prefabChanged)
                {
                    updatedCount++;
                }
            }

            return updatedCount;
        }

        private static bool CleanNetworkPrefabsList(
            NetworkPrefabsList prefabsList,
            out int removedInvalid,
            out int removedDuplicates)
        {
            removedInvalid = 0;
            removedDuplicates = 0;

            var serializedObject = new SerializedObject(prefabsList);
            var listProp = serializedObject.FindProperty("List");
            if (listProp == null || !listProp.isArray)
            {
                return false;
            }

            var seenPrefabs = new HashSet<GameObject>();
            var seenHashes = new HashSet<uint>();
            var indicesToRemove = new List<int>();

            for (int i = 0; i < listProp.arraySize; i++)
            {
                var element = listProp.GetArrayElementAtIndex(i);
                var overrideProp = element.FindPropertyRelative("Override");
                var prefabProp = element.FindPropertyRelative("Prefab");
                int overrideMode = overrideProp != null ? overrideProp.enumValueIndex : 0;

                // Only sanitize standard (Override == None) entries; leave explicit prefab/hash overrides untouched.
                if (overrideMode != 0)
                {
                    continue;
                }

                var prefab = prefabProp != null ? prefabProp.objectReferenceValue as GameObject : null;
                if (prefab == null || !prefab.TryGetComponent<NetworkObject>(out var netObj))
                {
                    indicesToRemove.Add(i);
                    removedInvalid++;
                    continue;
                }

                uint hash = GetGlobalObjectIdHash(netObj);
                if (!seenPrefabs.Add(prefab) || (hash != 0 && !seenHashes.Add(hash)))
                {
                    indicesToRemove.Add(i);
                    removedDuplicates++;
                }
            }

            if (indicesToRemove.Count == 0)
            {
                return false;
            }

            for (int i = indicesToRemove.Count - 1; i >= 0; i--)
            {
                listProp.DeleteArrayElementAtIndex(indicesToRemove[i]);
            }

            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static string BuildAuditReport(out int collisions, out int zeroHashes, out int listIssues)
        {
            collisions = 0;
            zeroHashes = 0;
            listIssues = 0;

            var sb = new StringBuilder();
            var hashToPaths = new Dictionary<uint, List<string>>();
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });

            foreach (string guid in prefabGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root == null)
                {
                    continue;
                }

                if (!root.TryGetComponent<NetworkObject>(out var netObj))
                {
                    continue;
                }

                uint hash = GetGlobalObjectIdHash(netObj);
                if (hash == 0)
                {
                    zeroHashes++;
                    sb.AppendLine($"  [ZERO HASH] {path}");
                    continue;
                }

                if (!hashToPaths.TryGetValue(hash, out var paths))
                {
                    paths = new List<string>();
                    hashToPaths[hash] = paths;
                }
                paths.Add(path);
            }

            foreach (var kv in hashToPaths)
            {
                if (kv.Value.Count > 1)
                {
                    collisions++;
                    sb.AppendLine($"  [DUPLICATE PREFAB HASH {kv.Key}] {string.Join(" | ", kv.Value)}");
                }
            }

            string[] listGuids = AssetDatabase.FindAssets("t:NetworkPrefabsList");
            foreach (string guid in listGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var listAsset = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path);
                if (listAsset == null)
                {
                    continue;
                }

                var seen = new HashSet<uint>();
                for (int i = 0; i < listAsset.PrefabList.Count; i++)
                {
                    var entry = listAsset.PrefabList[i];
                    if (entry == null || entry.Override != NetworkPrefabOverride.None)
                    {
                        continue;
                    }

                    if (entry.Prefab == null || !entry.Prefab.TryGetComponent<NetworkObject>(out var netObj))
                    {
                        listIssues++;
                        sb.AppendLine($"  [LIST INVALID] {path}[{i}] is null or missing NetworkObject");
                        continue;
                    }

                    uint entryHash = GetGlobalObjectIdHash(netObj);
                    if (entryHash == 0)
                    {
                        listIssues++;
                        sb.AppendLine($"  [LIST ZERO HASH] {path}[{i}] ({entry.Prefab.name})");
                        continue;
                    }

                    if (!seen.Add(entryHash))
                    {
                        listIssues++;
                        sb.AppendLine($"  [LIST DUPLICATE HASH] {path}[{i}] ({entry.Prefab.name}, hash={entryHash})");
                    }
                }
            }

            return sb.ToString();
        }
    }
}
#endif
