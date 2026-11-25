#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TER.Items;
using UnityEditor;
using UnityEngine;

namespace TER.EditorTools
{
    /// <summary>
    /// Editor utility that configures hiding-capable wardrobe/cabinet/toilet prefabs:
    /// - Assigns the Wardrobes layer and Things tag across the prefab hierarchy.
    /// - Generates hollow surrounding BoxColliders (back, left, right, top) aligned to world meters
    ///   so players can enter and hide while blocking enemy line-of-sight raycasts from every angle.
    /// - Repairs off-hinge door pivots (unpacking model prefab variants while preserving the prefab GUID)
    ///   and attaches BoxCollider + ItemInteractableMover swinging outward around the hinge edge.
    /// </summary>
    public static class WardrobePrefabAutoSetupTool
    {
        private const string BodyCollidersContainerName = "BodyColliders";
        private const string DoorPivotName = "DoorPivot";
        private const string WardrobesLayerName = "Wardrobes";
        private const string ThingsTag = "Things";
        private const float DefaultWallThickness = 0.08f;
        private const float DefaultOpenAngleDegrees = 95f;

        private const string ModernWardrobePath = "Assets/The_Empty_Room/Prefabs/LV29/Interior/ModerWardrobe/ModernWardrobe.prefab";
        private const string OuthouseToiletPath = "Assets/The_Empty_Room/Prefabs/LV29/Interior/Toilet/Outhousetoilet.prefab";
        private const string OldLocketPath = "Assets/The_Empty_Room/Prefabs/LV29/Interior/OldLocket/OldLocket.prefab";

        private static readonly string[] TargetPrefabPaths =
        {
            ModernWardrobePath,
            OuthouseToiletPath,
            OldLocketPath
        };

        [MenuItem("Tools/TER/Wardrobe Setup/Fix Pivots & Setup Toilet + OldLocket")]
        public static void FixPivotsAndSetupToiletAndOldLocket()
        {
            int processed = 0;
            if (SetupPrefabWithAutoDoorPivot(OuthouseToiletPath, "Door"))
                processed++;
            if (SetupPrefabWithAutoDoorPivot(OldLocketPath, "Object013"))
                processed++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[WardrobePrefabAutoSetupTool] Completed auto-pivot & full setup for {processed}/2 prefabs (Outhousetoilet, OldLocket).");
        }

        [MenuItem("Tools/TER/Wardrobe Setup/Setup Target 3 Prefabs (ModernWardrobe, Toilet, OldLocket)")]
        public static void SetupTargetThreePrefabs()
        {
            int processed = 0;
            if (SetupPrefabInPlace(ModernWardrobePath))
                processed++;
            if (SetupPrefabWithAutoDoorPivot(OuthouseToiletPath, "Door"))
                processed++;
            if (SetupPrefabWithAutoDoorPivot(OldLocketPath, "Object013"))
                processed++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[WardrobePrefabAutoSetupTool] Completed setup for {processed}/{TargetPrefabPaths.Length} target prefabs.");
        }

        [MenuItem("Tools/TER/Wardrobe Setup/Setup Selected Prefab(s)")]
        public static void SetupSelectedPrefabs()
        {
            UnityEngine.Object[] selection = Selection.objects;
            if (selection == null || selection.Length == 0)
            {
                Debug.LogWarning("[WardrobePrefabAutoSetupTool] Select one or more prefab assets in the Project window first.");
                return;
            }

            int processed = 0;
            foreach (UnityEngine.Object obj in selection)
            {
                string path = AssetDatabase.GetAssetPath(obj);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (SetupPrefabInPlace(path))
                    processed++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[WardrobePrefabAutoSetupTool] Completed setup for {processed} selected prefab(s).");
        }

        /// <summary>
        /// Instantiates a prefab temporarily, unpacks it if needed to create a hinge-aligned DoorPivot,
        /// reparents the door (plus any small handle/lock attachments on the door face) under DoorPivot,
        /// rebuilds hollow BodyColliders, sets Layer/Tag, and saves back to the exact same prefab path (preserving GUID).
        /// </summary>
        private static bool SetupPrefabWithAutoDoorPivot(string prefabPath, string explicitDoorName)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
            {
                Debug.LogWarning($"[WardrobePrefabAutoSetupTool] Prefab not found at '{prefabPath}'. Skipping.");
                return false;
            }

            int wardrobesLayer = LayerMask.NameToLayer(WardrobesLayerName);
            if (wardrobesLayer < 0)
            {
                Debug.LogError($"[WardrobePrefabAutoSetupTool] Layer '{WardrobesLayerName}' does not exist in Project Settings -> Tags and Layers.");
                return false;
            }

            bool hasThingsTag = IsTagDefined(ThingsTag);

            GameObject tempRoot = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            if (tempRoot == null)
                return false;

            try
            {
                tempRoot.transform.position = Vector3.zero;

                if (PrefabUtility.IsAnyPrefabInstanceRoot(tempRoot))
                {
                    PrefabUtility.UnpackPrefabInstance(tempRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }

                MeshRenderer[] allRenderers = tempRoot.GetComponentsInChildren<MeshRenderer>(true);
                if (allRenderers.Length == 0)
                {
                    Debug.LogWarning($"[WardrobePrefabAutoSetupTool] '{tempRoot.name}' has no MeshRenderers. Skipping.");
                    return false;
                }

                Transform doorTransform = FindTransformByExactName(tempRoot.transform, explicitDoorName);
                if (doorTransform == null)
                {
                    List<Transform> autoDoors = FindDoorRoots(tempRoot.transform);
                    if (autoDoors.Count > 0)
                        doorTransform = autoDoors[0];
                }

                if (doorTransform == null)
                {
                    Debug.LogWarning($"[WardrobePrefabAutoSetupTool] '{tempRoot.name}': Could not find door '{explicitDoorName}'. Falling back to body-only setup.");
                    return false;
                }

                MeshRenderer doorRenderer = doorTransform.GetComponentInChildren<MeshRenderer>(true);
                if (doorRenderer == null)
                {
                    Debug.LogWarning($"[WardrobePrefabAutoSetupTool] '{tempRoot.name}': Door '{doorTransform.name}' has no MeshRenderer.");
                    return false;
                }

                Bounds doorBounds = doorRenderer.bounds;

                // Identify small sibling accessories physically sitting on the door face (e.g., handle/lock on OldLocket)
                List<Transform> doorAttachments = FindDoorAttachments(tempRoot.transform, doorTransform, doorBounds);
                HashSet<MeshRenderer> doorRendererSet = new HashSet<MeshRenderer>();
                foreach (MeshRenderer r in doorTransform.GetComponentsInChildren<MeshRenderer>(true))
                    doorRendererSet.Add(r);
                foreach (Transform att in doorAttachments)
                {
                    foreach (MeshRenderer r in att.GetComponentsInChildren<MeshRenderer>(true))
                        doorRendererSet.Add(r);
                }

                // Compute body wall bounds excluding door, door attachments, and roof/hinge overhangs
                bool hasWallBounds = TryComputeBounds(allRenderers, r => !doorRendererSet.Contains(r) && !IsOverhangMesh(r.name), out Bounds wallBounds);
                if (!hasWallBounds)
                    hasWallBounds = TryComputeBounds(allRenderers, r => !doorRendererSet.Contains(r), out wallBounds);
                if (!hasWallBounds)
                    TryComputeBounds(allRenderers, _ => true, out wallBounds);

                // Match vertical span with door bounds
                Vector3 min = wallBounds.min;
                Vector3 max = wallBounds.max;
                min.y = Mathf.Min(min.y, doorBounds.min.y);
                max.y = Mathf.Max(max.y, doorBounds.max.y);
                wallBounds.SetMinMax(min, max);

                Vector3 frontDir = ResolveFrontDirection(wallBounds, true, doorBounds, tempRoot.name);

                // Determine exact hinge world position using either an existing 'hinges' mesh or opposite side of handle attachments
                Vector3 hingeWorldPos = ComputeDoorHingeWorldPosition(tempRoot.transform, doorBounds, frontDir, doorAttachments);

                // Create or reuse upright 1:1 DoorPivot at the hinge edge
                Transform existingPivot = tempRoot.transform.Find(DoorPivotName);
                Transform doorPivot;
                if (existingPivot != null)
                {
                    // Temporarily detach children before moving pivot so we can reposition cleanly
                    List<Transform> existingChildren = new List<Transform>();
                    for (int i = existingPivot.childCount - 1; i >= 0; i--)
                    {
                        Transform child = existingPivot.GetChild(i);
                        child.SetParent(tempRoot.transform, true);
                        existingChildren.Add(child);
                    }
                    doorPivot = existingPivot;
                }
                else
                {
                    GameObject pivotGo = new GameObject(DoorPivotName);
                    pivotGo.transform.SetParent(tempRoot.transform, false);
                    doorPivot = pivotGo.transform;
                }

                // Place DoorPivot in upright world space at the exact hinge edge
                doorPivot.position = hingeWorldPos;
                doorPivot.rotation = Quaternion.identity;
                Vector3 rootScale = tempRoot.transform.lossyScale;
                doorPivot.localScale = new Vector3(
                    Mathf.Abs(rootScale.x) > 1e-6f ? 1f / rootScale.x : 1f,
                    Mathf.Abs(rootScale.y) > 1e-6f ? 1f / rootScale.y : 1f,
                    Mathf.Abs(rootScale.z) > 1e-6f ? 1f / rootScale.z : 1f
                );

                // Reparent door and its attachments under DoorPivot while preserving exact world pose
                doorTransform.SetParent(doorPivot, true);
                foreach (Transform att in doorAttachments)
                {
                    att.SetParent(doorPivot, true);
                }

                // Ensure door has a solid BoxCollider
                BoxCollider doorBox = doorTransform.GetComponent<BoxCollider>();
                if (doorBox == null)
                {
                    doorBox = doorTransform.gameObject.AddComponent<BoxCollider>();
                }
                doorBox.isTrigger = false;
                if (doorTransform.GetComponent<MeshFilter>() == null)
                {
                    FitBoxColliderToWorldBounds(doorBox, doorTransform, doorBounds);
                }

                // Configure ItemInteractableMover on the door to rotate DoorPivot outward around world Y
                bool isToilet = tempRoot.name.IndexOf("toilet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                tempRoot.name.IndexOf("outhouse", StringComparison.OrdinalIgnoreCase) >= 0;
                string openPrompt = isToilet ? "Nhấn E — Mở cửa" : "Nhấn E — Mở tủ";
                string closePrompt = isToilet ? "Nhấn E — Đóng cửa" : "Nhấn E — Đóng tủ";

                // Remove any mover on DoorPivot itself to avoid duplicates; place mover on doorTransform (hit by PlayerInteractor)
                ItemInteractableMover pivotMover = doorPivot.GetComponent<ItemInteractableMover>();
                if (pivotMover != null)
                    UnityEngine.Object.DestroyImmediate(pivotMover);

                ItemInteractableMover mover = doorTransform.GetComponent<ItemInteractableMover>();
                if (mover == null)
                    mover = doorTransform.gameObject.AddComponent<ItemInteractableMover>();

                Vector3 openOffset = ComputeOutwardSwingEuler(doorPivot, doorRenderer, frontDir, DefaultOpenAngleDegrees);
                ApplyMoverSettings(mover, doorPivot, openOffset, openPrompt, closePrompt);

                // Rebuild hollow surrounding colliders with front face open on the exact frontDir
                RebuildHollowBodyColliders(tempRoot.transform, wallBounds, frontDir, DefaultWallThickness);

                // Apply Wardrobes layer and Things tag everywhere
                ApplyLayerAndTagRecursive(tempRoot.transform, wardrobesLayer, hasThingsTag ? ThingsTag : null);

                // Refresh LODGroup bounds if present
                LODGroup lodGroup = tempRoot.GetComponent<LODGroup>();
                if (lodGroup != null)
                    lodGroup.RecalculateBounds();

                PrefabUtility.SaveAsPrefabAsset(tempRoot, prefabPath);

                string attNames = doorAttachments.Count > 0 ? string.Join(", ", doorAttachments.ConvertAll(a => a.name)) : "none";
                Debug.Log($"[WardrobePrefabAutoSetupTool] Auto-pivot saved '{tempRoot.name}' | Door='{doorTransform.name}' | Attachments=[{attNames}] | FrontDir={frontDir} | HingePos={hingeWorldPos:F3} | OpenOffset={openOffset} | BodyBounds={wallBounds.size:F2}");
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempRoot);
            }
        }

        private static bool SetupPrefabInPlace(string prefabPath)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                Debug.LogWarning($"[WardrobePrefabAutoSetupTool] Prefab not found at '{prefabPath}'. Skipping.");
                return false;
            }

            int wardrobesLayer = LayerMask.NameToLayer(WardrobesLayerName);
            if (wardrobesLayer < 0)
            {
                Debug.LogError($"[WardrobePrefabAutoSetupTool] Layer '{WardrobesLayerName}' does not exist in Project Settings -> Tags and Layers.");
                return false;
            }

            bool hasThingsTag = IsTagDefined(ThingsTag);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
                return false;

            try
            {
                MeshRenderer[] allRenderers = root.GetComponentsInChildren<MeshRenderer>(true);
                if (allRenderers.Length == 0)
                {
                    Debug.LogWarning($"[WardrobePrefabAutoSetupTool] '{root.name}' has no MeshRenderers. Skipping.");
                    return false;
                }

                List<Transform> doorRoots = FindDoorRoots(root.transform);
                HashSet<MeshRenderer> doorRendererSet = new HashSet<MeshRenderer>();
                foreach (Transform door in doorRoots)
                {
                    foreach (MeshRenderer r in door.GetComponentsInChildren<MeshRenderer>(true))
                        doorRendererSet.Add(r);
                }

                bool hasWallBounds = TryComputeBounds(allRenderers, r => !doorRendererSet.Contains(r) && !IsOverhangMesh(r.name), out Bounds wallBounds);
                if (!hasWallBounds)
                    hasWallBounds = TryComputeBounds(allRenderers, r => !doorRendererSet.Contains(r), out wallBounds);
                if (!hasWallBounds)
                    TryComputeBounds(allRenderers, _ => true, out wallBounds);

                bool hasFullBounds = TryComputeBounds(allRenderers, _ => true, out Bounds fullBounds);
                Bounds doorBounds = default;
                bool hasDoorBounds = doorRendererSet.Count > 0 && TryComputeBounds(allRenderers, r => doorRendererSet.Contains(r), out doorBounds);

                if (hasDoorBounds)
                {
                    Vector3 min = wallBounds.min;
                    Vector3 max = wallBounds.max;
                    min.y = Mathf.Min(min.y, doorBounds.min.y);
                    max.y = Mathf.Max(max.y, doorBounds.max.y);
                    wallBounds.SetMinMax(min, max);
                }
                else if (hasFullBounds)
                {
                    wallBounds = fullBounds;
                }

                Vector3 frontDir = ResolveFrontDirection(wallBounds, hasDoorBounds, doorBounds, root.name);
                RebuildHollowBodyColliders(root.transform, wallBounds, frontDir, DefaultWallThickness);

                bool isToilet = root.name.IndexOf("toilet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                root.name.IndexOf("outhouse", StringComparison.OrdinalIgnoreCase) >= 0;
                string openPrompt = isToilet ? "Nhấn E — Mở cửa" : "Nhấn E — Mở tủ";
                string closePrompt = isToilet ? "Nhấn E — Đóng cửa" : "Nhấn E — Đóng tủ";

                int configuredDoors = 0;
                foreach (Transform door in doorRoots)
                {
                    if (EnsureDoorInteractivePreserveExisting(door, frontDir, openPrompt, closePrompt))
                        configuredDoors++;
                }

                ApplyLayerAndTagRecursive(root.transform, wardrobesLayer, hasThingsTag ? ThingsTag : null);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"[WardrobePrefabAutoSetupTool] Saved '{root.name}' ({prefabPath}) | FrontDir={frontDir} | BodyBoundsSize={wallBounds.size:F2} | DoorsFound={doorRoots.Count} (newly configured={configuredDoors}).");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Transform FindTransformByExactName(Transform root, string targetName)
        {
            if (string.IsNullOrEmpty(targetName))
                return null;

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return t;
            }

            return null;
        }

        private static List<Transform> FindDoorAttachments(Transform root, Transform doorTransform, Bounds doorBounds)
        {
            List<Transform> attachments = new List<Transform>();
            float doorDiag = doorBounds.size.magnitude;

            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Transform t = r.transform;
                if (t == root || t == doorTransform || t.IsChildOf(doorTransform))
                    continue;

                string lowerName = t.name.ToLowerInvariant();
                if (lowerName.Contains("base") || lowerName.Contains("hanger") || lowerName.Contains("cylinder") ||
                    lowerName.Contains("outhouse") || lowerName.Contains("roof") || lowerName.Contains("seat") ||
                    lowerName.Contains("shelf") || lowerName.Contains("hinge"))
                    continue;

                // Small meshes sitting directly on/against the door bounds (e.g., lock, handle, latch, vent plate)
                Bounds b = r.bounds;
                if (b.size.magnitude < doorDiag * 0.45f)
                {
                    float sqrDist = doorBounds.SqrDistance(b.center);
                    if (sqrDist <= 0.08f * 0.08f)
                    {
                        attachments.Add(t);
                    }
                }
            }

            return attachments;
        }

        private static Vector3 ComputeDoorHingeWorldPosition(Transform root, Bounds doorBounds, Vector3 frontDir, List<Transform> doorAttachments)
        {
            bool frontAlongZ = Mathf.Abs(frontDir.z) > 0.5f;

            // Two candidate hinge edges (left edge vs right edge of the door along the door width axis)
            Vector3 edgeMin, edgeMax;
            if (frontAlongZ)
            {
                edgeMin = new Vector3(doorBounds.min.x, doorBounds.center.y, doorBounds.center.z);
                edgeMax = new Vector3(doorBounds.max.x, doorBounds.center.y, doorBounds.center.z);
            }
            else
            {
                edgeMin = new Vector3(doorBounds.center.x, doorBounds.center.y, doorBounds.min.z);
                edgeMax = new Vector3(doorBounds.center.x, doorBounds.center.y, doorBounds.max.z);
            }

            // Priority 1: If a mesh named "*hinge*" exists, pick the edge closest to the hinges
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.IndexOf("hinge", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Vector3 hingeCenter = r.bounds.center;
                    float dMin = (hingeCenter - edgeMin).sqrMagnitude;
                    float dMax = (hingeCenter - edgeMax).sqrMagnitude;
                    return dMin <= dMax ? edgeMin : edgeMax;
                }
            }

            // Priority 2: If handle/lock attachments were found off-center on the door, hinge is on the OPPOSITE edge
            if (doorAttachments != null && doorAttachments.Count > 0)
            {
                Vector3 avgAtt = Vector3.zero;
                int count = 0;
                foreach (Transform att in doorAttachments)
                {
                    MeshRenderer mr = att.GetComponentInChildren<MeshRenderer>(true);
                    if (mr != null)
                    {
                        avgAtt += mr.bounds.center;
                        count++;
                    }
                }

                if (count > 0)
                {
                    avgAtt /= count;
                    float dMin = (avgAtt - edgeMin).sqrMagnitude;
                    float dMax = (avgAtt - edgeMax).sqrMagnitude;
                    // Hinge is farther from the handle
                    return dMin >= dMax ? edgeMin : edgeMax;
                }
            }

            // Default fallback: edgeMin
            return edgeMin;
        }

        private static List<Transform> FindDoorRoots(Transform root)
        {
            List<Transform> candidates = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root)
                    continue;

                if (t.name.IndexOf("door", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (t.GetComponentInChildren<MeshRenderer>(true) == null)
                    continue;

                candidates.Add(t);
            }

            List<Transform> result = new List<Transform>();
            foreach (Transform c in candidates)
            {
                bool hasCandidateAncestor = false;
                Transform parent = c.parent;
                while (parent != null && parent != root)
                {
                    if (candidates.Contains(parent))
                    {
                        hasCandidateAncestor = true;
                        break;
                    }
                    parent = parent.parent;
                }

                if (!hasCandidateAncestor)
                    result.Add(c);
            }

            return result;
        }

        private static bool IsOverhangMesh(string meshName)
        {
            return meshName.IndexOf("roof", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   meshName.IndexOf("hinge", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryComputeBounds(MeshRenderer[] renderers, Func<MeshRenderer, bool> predicate, out Bounds bounds)
        {
            bounds = default;
            bool initialized = false;

            foreach (MeshRenderer r in renderers)
            {
                if (r == null || !predicate(r))
                    continue;

                if (!initialized)
                {
                    bounds = r.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            return initialized;
        }

        private static Vector3 ResolveFrontDirection(Bounds wallBounds, bool hasDoorBounds, Bounds doorBounds, string prefabName)
        {
            if (hasDoorBounds)
            {
                Vector3 delta = doorBounds.center - wallBounds.center;
                if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.z))
                    return delta.x >= 0f ? Vector3.right : Vector3.left;

                return delta.z >= 0f ? Vector3.forward : Vector3.back;
            }

            Debug.LogWarning($"[WardrobePrefabAutoSetupTool] '{prefabName}': Could not infer front direction from doors; defaulting front face to -Z.");
            return Vector3.back;
        }

        private static void RebuildHollowBodyColliders(Transform root, Bounds b, Vector3 frontDir, float wallThickness)
        {
            Transform existing = root.Find(BodyCollidersContainerName);
            if (existing != null)
                UnityEngine.Object.DestroyImmediate(existing.gameObject);

            GameObject container = new GameObject(BodyCollidersContainerName);
            container.transform.SetParent(root, false);

            // Counter-rotate and counter-scale so BodyColliders operates in upright 1:1 world meters
            container.transform.position = Vector3.zero;
            container.transform.rotation = Quaternion.identity;

            Vector3 parentScale = root.lossyScale;
            container.transform.localScale = new Vector3(
                Mathf.Abs(parentScale.x) > 1e-6f ? 1f / parentScale.x : 1f,
                Mathf.Abs(parentScale.y) > 1e-6f ? 1f / parentScale.y : 1f,
                Mathf.Abs(parentScale.z) > 1e-6f ? 1f / parentScale.z : 1f
            );

            float t = Mathf.Clamp(wallThickness, 0.03f, Mathf.Min(b.size.x, b.size.z) * 0.2f);
            float height = Mathf.Max(0.1f, b.size.y);
            float midY = b.center.y;

            bool frontAlongZ = Mathf.Abs(frontDir.z) > 0.5f;
            if (frontAlongZ)
            {
                bool frontIsPositiveZ = frontDir.z > 0f;
                float backZ = frontIsPositiveZ ? (b.min.z + t * 0.5f) : (b.max.z - t * 0.5f);

                AddWallCollider(container.transform, "Collider_Back",
                    new Vector3(b.center.x, midY, backZ),
                    new Vector3(b.size.x, height, t));

                AddWallCollider(container.transform, "Collider_Left",
                    new Vector3(b.min.x + t * 0.5f, midY, b.center.z),
                    new Vector3(t, height, b.size.z));

                AddWallCollider(container.transform, "Collider_Right",
                    new Vector3(b.max.x - t * 0.5f, midY, b.center.z),
                    new Vector3(t, height, b.size.z));
            }
            else
            {
                bool frontIsPositiveX = frontDir.x > 0f;
                float backX = frontIsPositiveX ? (b.min.x + t * 0.5f) : (b.max.x - t * 0.5f);

                AddWallCollider(container.transform, "Collider_Back",
                    new Vector3(backX, midY, b.center.z),
                    new Vector3(t, height, b.size.z));

                AddWallCollider(container.transform, "Collider_Left",
                    new Vector3(b.center.x, midY, b.min.z + t * 0.5f),
                    new Vector3(b.size.x, height, t));

                AddWallCollider(container.transform, "Collider_Right",
                    new Vector3(b.center.x, midY, b.max.z - t * 0.5f),
                    new Vector3(b.size.x, height, t));
            }

            AddWallCollider(container.transform, "Collider_Top",
                new Vector3(b.center.x, b.max.y - t * 0.5f, b.center.z),
                new Vector3(b.size.x, t, b.size.z));
        }

        private static void AddWallCollider(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.isTrigger = false;
        }

        private static bool EnsureDoorInteractivePreserveExisting(Transform door, Vector3 frontDir, string openPrompt, string closePrompt)
        {
            bool changed = false;

            if (door.GetComponent<BoxCollider>() == null)
            {
                BoxCollider box = door.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = false;

                if (door.GetComponent<MeshFilter>() == null)
                {
                    MeshRenderer[] childRenderers = door.GetComponentsInChildren<MeshRenderer>(true);
                    if (TryComputeBounds(childRenderers, _ => true, out Bounds worldDoorBounds))
                    {
                        FitBoxColliderToWorldBounds(box, door, worldDoorBounds);
                    }
                }

                changed = true;
            }

            if (door.GetComponent<ItemInteractableMover>() == null)
            {
                ItemInteractableMover mover = door.gameObject.AddComponent<ItemInteractableMover>();
                MeshRenderer doorRenderer = door.GetComponentInChildren<MeshRenderer>(true);
                Vector3 openOffset = ComputeOutwardSwingEuler(door, doorRenderer, frontDir, 90f);
                ApplyMoverSettings(mover, door, openOffset, openPrompt, closePrompt);
                changed = true;
            }

            return changed;
        }

        private static void ApplyMoverSettings(ItemInteractableMover mover, Transform partTransform, Vector3 openOffset, string openPrompt, string closePrompt)
        {
            SerializedObject so = new SerializedObject(mover);
            SerializedProperty movingPartsProp = so.FindProperty("movingParts");
            if (movingPartsProp != null)
            {
                movingPartsProp.arraySize = 1;
                SerializedProperty partProp = movingPartsProp.GetArrayElementAtIndex(0);
                partProp.FindPropertyRelative("partTransform").objectReferenceValue = partTransform;
                partProp.FindPropertyRelative("motionType").enumValueIndex = (int)MovementMotionType.Rotate;
                partProp.FindPropertyRelative("openOffset").vector3Value = openOffset;
            }

            SerializedProperty durationProp = so.FindProperty("duration");
            if (durationProp != null) durationProp.floatValue = 0.8f;

            SerializedProperty easeProp = so.FindProperty("easeProfile");
            if (easeProp != null) easeProp.enumValueIndex = (int)MovementEaseProfile.EaseOut;

            SerializedProperty toggleProp = so.FindProperty("canToggle");
            if (toggleProp != null) toggleProp.boolValue = true;

            SerializedProperty startOpenProp = so.FindProperty("startOpened");
            if (startOpenProp != null) startOpenProp.boolValue = false;

            SerializedProperty openPromptProp = so.FindProperty("openPrompt");
            if (openPromptProp != null) openPromptProp.stringValue = openPrompt;

            SerializedProperty closePromptProp = so.FindProperty("closePrompt");
            if (closePromptProp != null) closePromptProp.stringValue = closePrompt;

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void FitBoxColliderToWorldBounds(BoxCollider box, Transform targetTransform, Bounds worldBounds)
        {
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;

            Vector3 localMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 localMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            for (int ix = 0; ix <= 1; ix++)
            {
                for (int iy = 0; iy <= 1; iy++)
                {
                    for (int iz = 0; iz <= 1; iz++)
                    {
                        Vector3 worldCorner = new Vector3(
                            ix == 0 ? min.x : max.x,
                            iy == 0 ? min.y : max.y,
                            iz == 0 ? min.z : max.z);

                        Vector3 localCorner = targetTransform.InverseTransformPoint(worldCorner);
                        localMin = Vector3.Min(localMin, localCorner);
                        localMax = Vector3.Max(localMax, localCorner);
                    }
                }
            }

            box.center = (localMin + localMax) * 0.5f;
            box.size = localMax - localMin;
        }

        private static Vector3 ComputeOutwardSwingEuler(Transform pivotTransform, MeshRenderer doorRenderer, Vector3 frontDir, float angleDegrees)
        {
            // Determine which local axis of the pivot aligns with world Up (vertical hinge axis)
            Vector3 localUp = pivotTransform.InverseTransformDirection(Vector3.up);
            float ax = Mathf.Abs(localUp.x);
            float ay = Mathf.Abs(localUp.y);
            float az = Mathf.Abs(localUp.z);

            Vector3 positiveEuler;
            if (ay >= ax && ay >= az)
                positiveEuler = new Vector3(0f, angleDegrees, 0f);
            else if (az >= ax && az >= ay)
                positiveEuler = new Vector3(0f, 0f, angleDegrees);
            else
                positiveEuler = new Vector3(angleDegrees, 0f, 0f);

            if (doorRenderer == null)
                return positiveEuler;

            Quaternion originalRot = pivotTransform.localRotation;
            Vector3 closedCenter = doorRenderer.bounds.center;

            pivotTransform.localRotation = originalRot * Quaternion.Euler(positiveEuler);
            float posDot = Vector3.Dot(doorRenderer.bounds.center - closedCenter, frontDir);

            pivotTransform.localRotation = originalRot * Quaternion.Euler(-positiveEuler);
            float negDot = Vector3.Dot(doorRenderer.bounds.center - closedCenter, frontDir);

            pivotTransform.localRotation = originalRot;

            return posDot >= negDot ? positiveEuler : -positiveEuler;
        }

        private static void ApplyLayerAndTagRecursive(Transform root, int layer, string tag)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                if (!string.IsNullOrEmpty(tag))
                    t.gameObject.tag = tag;
            }
        }

        private static bool IsTagDefined(string tagName)
        {
            foreach (string tag in UnityEditorInternal.InternalEditorUtility.tags)
            {
                if (string.Equals(tag, tagName, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }
    }
}
#endif
