#if UNITY_EDITOR
using System;
using TER.Doors;
using TER.Items;
using UnityEditor;
using UnityEngine;

namespace TER.EditorTools
{
    /// <summary>
    /// Seals enemy line-of-sight leaks on StoryRoom prefabs (Station 35 and SafeRooms):
    /// - Adds solid BoxColliders (minimum 0.15m world thickness, Layer: Wall) to closed window panes
    ///   and decorative non-interactable doors (PlasticWindow*, WindowGlass*, Door2, GlassDoor)
    ///   that cut holes into Wall.001 / Wall MeshColliders.
    /// - Ensures door/window frames and architectural trims (FrameDoor*, WindowFrame*, BottomWall*, Architech)
    ///   have non-convex MeshColliders on Layer: Wall so open doorways stay walkable while frame gaps are sealed.
    /// - Ensures interactable room doors (WoodDoor*) are on Layer: Door with solid BoxColliders.
    /// </summary>
    public static class StoryRoomWallColliderSealTool
    {
        private const string WallLayerName = "Wall";
        private const string DoorLayerName = "Door";
        private const float MinPanelWorldThickness = 0.15f;
        private const float MinDoorWorldThickness = 0.08f;

        private static readonly string[] TargetRoomPrefabs =
        {
            "Assets/The_Empty_Room/Prefabs/Room/OfficeRoom/Lv4Room3x4Station35.prefab",
            "Assets/The_Empty_Room/TMP/NHQ/Resources/SafeRoom.prefab",
            "Assets/The_Empty_Room/TMP/NHQ/Resources/SafeRoom 2.prefab"
        };

        [MenuItem("Tools/StoryRoom/Seal Wall & Window Colliders (Station 35 & SafeRooms)")]
        public static void SealTargetStoryRooms()
        {
            int wallLayer = LayerMask.NameToLayer(WallLayerName);
            int doorLayer = LayerMask.NameToLayer(DoorLayerName);

            if (wallLayer < 0 || doorLayer < 0)
            {
                EditorUtility.DisplayDialog(
                    "StoryRoom Seal Tool",
                    $"Missing required layers ('{WallLayerName}'={wallLayer}, '{DoorLayerName}'={doorLayer}). Check Project Settings > Tags and Layers.",
                    "OK");
                return;
            }

            int processedPrefabs = 0;
            int totalBoxes = 0;
            int totalMeshes = 0;
            int totalDoors = 0;

            for (int i = 0; i < TargetRoomPrefabs.Length; i++)
            {
                string path = TargetRoomPrefabs[i];
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    Debug.LogWarning($"[StoryRoomSeal] Prefab not found at '{path}'.");
                    continue;
                }

                SealPrefabAtPath(path, wallLayer, doorLayer, out int boxes, out int meshes, out int doors);
                processedPrefabs++;
                totalBoxes += boxes;
                totalMeshes += meshes;
                totalDoors += doors;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary =
                $"Sealed {processedPrefabs} StoryRoom prefab(s):\n" +
                $"- Solid window/panel BoxColliders (Layer Wall): {totalBoxes}\n" +
                $"- Architectural/frame MeshColliders (Layer Wall): {totalMeshes}\n" +
                $"- Interactable doors verified (Layer Door): {totalDoors}";

            Debug.Log($"<color=green>[StoryRoomSeal] {summary.Replace("\n", " | ")}</color>");
            EditorUtility.DisplayDialog("StoryRoom Seal Complete", summary, "OK");
        }

        [MenuItem("Tools/StoryRoom/Seal Wall & Window Colliders (Selected Prefab)")]
        public static void SealSelectedPrefab()
        {
            GameObject selected = Selection.activeObject as GameObject;
            string path = selected != null ? AssetDatabase.GetAssetPath(selected) : string.Empty;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog(
                    "StoryRoom Seal Tool",
                    "Please select a StoryRoom .prefab asset in the Project window first.",
                    "OK");
                return;
            }

            int wallLayer = LayerMask.NameToLayer(WallLayerName);
            int doorLayer = LayerMask.NameToLayer(DoorLayerName);
            if (wallLayer < 0 || doorLayer < 0)
            {
                EditorUtility.DisplayDialog("StoryRoom Seal Tool", "Missing 'Wall' or 'Door' layer.", "OK");
                return;
            }

            SealPrefabAtPath(path, wallLayer, doorLayer, out int boxes, out int meshes, out int doors);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary =
                $"Sealed '{path}':\n" +
                $"- Solid window/panel BoxColliders (Layer Wall): {boxes}\n" +
                $"- Architectural/frame MeshColliders (Layer Wall): {meshes}\n" +
                $"- Interactable doors verified (Layer Door): {doors}";

            Debug.Log($"<color=green>[StoryRoomSeal] {summary.Replace("\n", " | ")}</color>");
            EditorUtility.DisplayDialog("StoryRoom Seal Complete", summary, "OK");
        }

        private static void SealPrefabAtPath(
            string prefabPath,
            int wallLayer,
            int doorLayer,
            out int boxCount,
            out int meshCount,
            out int doorCount)
        {
            boxCount = 0;
            meshCount = 0;
            doorCount = 0;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
                return;

            try
            {
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform t = transforms[i];
                    if (t == null)
                        continue;

                    string goName = t.name;

                    if (IsInteractableDoorObject(t, goName))
                    {
                        EnsureDoorColliderAndLayer(t, doorLayer);
                        doorCount++;
                        continue;
                    }

                    MeshFilter mf = t.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null)
                        continue;

                    if (IsSolidWindowOrClosedDoorPanel(goName))
                    {
                        EnsureSolidBoxCollider(t, mf.sharedMesh, wallLayer, MinPanelWorldThickness);
                        boxCount++;
                    }
                    else if (IsArchitecturalWallOrFrame(goName))
                    {
                        EnsureNonConvexMeshCollider(t, mf.sharedMesh, wallLayer);
                        meshCount++;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"<color=cyan>[StoryRoomSeal] Saved '{prefabPath}' (boxes={boxCount}, meshes={meshCount}, doors={doorCount}).</color>");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool IsInteractableDoorObject(Transform t, string goName)
        {
            if (t.gameObject.layer == LayerMask.NameToLayer("Wardrobes"))
                return false;

            if (goName.StartsWith("WoodDoor", StringComparison.OrdinalIgnoreCase))
                return true;

            return t.GetComponent<DoorInteractable>() != null && t.GetComponent<MeshFilter>() != null;
        }

        private static bool IsSolidWindowOrClosedDoorPanel(string goName)
        {
            return goName.StartsWith("PlasticWindow", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("WindowGlass", StringComparison.OrdinalIgnoreCase)
                || goName.Equals("Door2", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("Door2.", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("GlassDoor", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsArchitecturalWallOrFrame(string goName)
        {
            return goName.Equals("Wall", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("Wall.", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("FrameDoor", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("WindowFrame", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("BottomWall", StringComparison.OrdinalIgnoreCase)
                || goName.StartsWith("Architech", StringComparison.OrdinalIgnoreCase);
        }

        private static void EnsureSolidBoxCollider(Transform t, Mesh mesh, int layer, float minWorldThickness)
        {
            t.gameObject.layer = layer;

            BoxCollider box = t.GetComponent<BoxCollider>();
            if (box == null)
                box = t.gameObject.AddComponent<BoxCollider>();

            box.enabled = true;
            box.isTrigger = false;

            Bounds b = mesh.bounds;
            Vector3 size = b.size;
            Vector3 lossy = t.lossyScale;

            size.x = EnsureMinAxisThickness(size.x, lossy.x, minWorldThickness);
            size.y = EnsureMinAxisThickness(size.y, lossy.y, minWorldThickness);
            size.z = EnsureMinAxisThickness(size.z, lossy.z, minWorldThickness);

            box.center = b.center;
            box.size = size;
        }

        private static void EnsureNonConvexMeshCollider(Transform t, Mesh mesh, int layer)
        {
            t.gameObject.layer = layer;

            MeshCollider mc = t.GetComponent<MeshCollider>();
            if (mc == null)
                mc = t.gameObject.AddComponent<MeshCollider>();

            mc.sharedMesh = mesh;
            mc.convex = false;
            mc.isTrigger = false;
            mc.enabled = true;
        }

        private static void EnsureDoorColliderAndLayer(Transform t, int doorLayer)
        {
            t.gameObject.layer = doorLayer;

            BoxCollider box = t.GetComponent<BoxCollider>();
            MeshFilter mf = t.GetComponent<MeshFilter>();
            if (box == null)
            {
                box = t.gameObject.AddComponent<BoxCollider>();
                if (mf != null && mf.sharedMesh != null)
                {
                    box.center = mf.sharedMesh.bounds.center;
                    box.size = mf.sharedMesh.bounds.size;
                }
            }

            box.enabled = true;
            box.isTrigger = false;

            Vector3 size = box.size;
            Vector3 lossy = t.lossyScale;
            size.x = EnsureMinAxisThickness(size.x, lossy.x, MinDoorWorldThickness);
            size.y = EnsureMinAxisThickness(size.y, lossy.y, MinDoorWorldThickness);
            size.z = EnsureMinAxisThickness(size.z, lossy.z, MinDoorWorldThickness);
            box.size = size;
        }

        private static float EnsureMinAxisThickness(float localSize, float lossyScaleAxis, float minWorldThickness)
        {
            float absScale = Mathf.Abs(lossyScaleAxis);
            if (absScale < 0.0001f)
                return Mathf.Max(localSize, minWorldThickness);

            float worldSize = Mathf.Abs(localSize) * absScale;
            if (worldSize < minWorldThickness)
                return minWorldThickness / absScale;

            return Mathf.Abs(localSize);
        }
    }
}
#endif
