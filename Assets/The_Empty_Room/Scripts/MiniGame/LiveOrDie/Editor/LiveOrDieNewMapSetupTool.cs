#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using TER.Doors;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TER.LiveOrDie.EditorTools
{
    /// <summary>
    /// One-click, idempotent Editor utility that migrates all LiveOrDie gameplay components,
    /// colliders, 3D door distance displays, lights, RuleTrigger, GameManager links, spawn alignment,
    /// and NavMesh bake onto the new per-room-pivot map (LiveOrdie.fbx) inside LiveOrDie 1.
    /// </summary>
    public static class LiveOrDieNewMapSetupTool
    {
        private const string NewMapRootName = "LiveOrdie";
        private const string OldMapRootName = "Map";
        private const string RuleTriggerName = "LiveOrDie_RuleTrigger";
        private const string MinigameHudName = "LiveOrDieMinigameScreen";
        private const string CountdownTextName = "Countdown";
        private const string DoorTextObjectName = "DoorDistanceText";
        private const string RoomLightObjectName = "RoomCeilingLight";
        private const string LiberationSansFontGuid = "8f586378b4e144a9851e7b34d9b748ee";
        private const string ElevatorDisplayConfigPath = "Assets/The_Empty_Room/Prefabs/Elevator/ElevatorDisplayConfig.asset";
        private const string ElevatorLedFontGuid = "a1e395621578d5848996b94d9f016aa9";
        private const string LingeringOstAssetPath = "Assets/The_Empty_Room/Audio/Minigame/LiveOrDie/LiveOrDie_Ost.ogg";
        private const string LingeringOstGuid = "6dd4aacaa822e8e42943bceedee860c8";
        private const string DoorOpenAudioAssetPath = "Assets/The_Empty_Room/Audio/Minigame/LiveOrDie/LiveOrDieDoorOpen.mp3";
        private const string DoorSlamAudioAssetPath = "Assets/The_Empty_Room/Audio/Minigame/LiveOrDie/LiveOrDieDoorSlamming.mp3";
        private static readonly Color FallbackElevatorLedColor = new Color(1f, 0.96f, 0.88f, 1f);

        private const float HexNeighborMaxDistance = 8.5f;
        private const float RecommendedMaxConnectionDistance = 6.3f;
        private const float DefaultDoorOpenAngle = 90f;
        private const float DefaultDoorDuration = 0.8f;

        private static readonly Vector3 FallbackOldRoom1WorldCenter = new Vector3(-3.066f, 0.01f, 5.202f);
        private static readonly Regex RoomNameRegex = new Regex(@"^Room(\d+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        [MenuItem("Tools/LiveOrDie/Setup New Map In Active Scene")]
        public static void SetupNewMapInActiveScene()
        {
            GameObject newMapRoot = ResolveNewMapRoot();
            if (newMapRoot == null)
            {
                EditorUtility.DisplayDialog(
                    "LiveOrDie New Map Setup",
                    $"Could not find '{NewMapRootName}' in the active scene. Open 'LiveOrDie 1.unity' (or select the new map root) and try again.",
                    "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Setup LiveOrDie New Map");
            int undoGroup = Undo.GetCurrentGroup();

            // 1. Keep legacy Map disabled so its old RoomNodes cannot interfere with InitializeMazeGrid().
            GameObject oldMapRoot = FindRootGameObjectByName(OldMapRootName);
            Vector3 oldRoom1Center = ResolveOldRoom1WorldCenter(oldMapRoot);
            if (oldMapRoot != null && oldMapRoot.activeSelf)
            {
                Undo.RecordObject(oldMapRoot, "Disable Legacy Map");
                oldMapRoot.SetActive(false);
            }

            // 2. Discover all Room1..Room19 meshes inside the new map hierarchy.
            List<(Transform folder, GameObject roomGo, int roomId)> roomEntries = CollectRoomEntries(newMapRoot.transform);
            if (roomEntries.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "LiveOrDie New Map Setup",
                    $"No 'Room1..Room19' meshes were found under '{newMapRoot.name}'.",
                    "OK");
                return;
            }

            roomEntries.Sort((a, b) => a.roomId.CompareTo(b.roomId));

            int doorLayer = LayerMask.NameToLayer("Door");
            LoadElevatorLedStyle(out TMP_FontAsset doorFont, out Color doorTextColor);
            Light templateLight = FindTemplateRoomLight(newMapRoot.transform);

            // 3. Configure MeshColliders and RoomNodes on all rooms.
            List<RoomNode> createdRoomNodes = new List<RoomNode>(roomEntries.Count);
            RoomNode startRoomNode = null;

            foreach (var entry in roomEntries)
            {
                GameObject roomGo = entry.roomGo;

                MeshFilter mf = roomGo.GetComponent<MeshFilter>();
                MeshCollider mc = roomGo.GetComponent<MeshCollider>();
                if (mc == null)
                    mc = Undo.AddComponent<MeshCollider>(roomGo);
                else
                    Undo.RecordObject(mc, "Configure Room MeshCollider");

                mc.convex = false;
                if (mf != null && mf.sharedMesh != null)
                    mc.sharedMesh = mf.sharedMesh;

                RoomNode node = roomGo.GetComponent<RoomNode>();
                if (node == null)
                    node = Undo.AddComponent<RoomNode>(roomGo);
                else
                    Undo.RecordObject(node, "Configure RoomNode");

                node.roomId = entry.roomId;
                createdRoomNodes.Add(node);

                if (entry.roomId == 1)
                    startRoomNode = node;
            }

            if (startRoomNode == null)
                startRoomNode = createdRoomNodes[0];

            // Compute inner vs outer (Ring 2 exit) rooms purely from hex-pivot neighbor counts.
            int innerRoomCount = 0;
            int outerRoomCount = 0;
            for (int i = 0; i < createdRoomNodes.Count; i++)
            {
                RoomNode room = createdRoomNodes[i];
                int neighborCount = 0;
                for (int j = 0; j < createdRoomNodes.Count; j++)
                {
                    if (i == j) continue;
                    float d = Vector3.Distance(room.transform.position, createdRoomNodes[j].transform.position);
                    if (d <= HexNeighborMaxDistance)
                        neighborCount++;
                }

                Undo.RecordObject(room, "Set Room Exit Flag");
                room.isExitRoom = neighborCount < 6;
                if (room.isExitRoom) outerRoomCount++;
                else innerRoomCount++;
            }

            // 4. Configure all 114 doors, colliders, DoorController + DoorInteractable, 3D TMP screens, and room lights.
            int totalDoors = 0;
            int totalScreens = 0;
            int addedLights = 0;

            for (int i = 0; i < roomEntries.Count; i++)
            {
                Transform folder = roomEntries[i].folder;
                RoomNode roomNode = createdRoomNodes[i];

                // Ensure each room has a ceiling light without duplicating any user-placed light.
                if (EnsureRoomLight(folder, roomNode.transform.position, templateLight))
                    addedLights++;

                for (int c = 0; c < folder.childCount; c++)
                {
                    Transform child = folder.GetChild(c);
                    if (child == null || child.gameObject == roomNode.gameObject)
                        continue;

                    if (!child.name.StartsWith("Door", StringComparison.OrdinalIgnoreCase))
                        continue;

                    SetupDoorObject(child.gameObject, roomNode, doorLayer, doorFont, doorTextColor, ref totalScreens);
                    totalDoors++;
                }

                Undo.RecordObject(roomNode, "Auto Setup Room Doors");
                roomNode.AutoSetupDoors();
                EditorUtility.SetDirty(roomNode);
            }

            // 5. Wire GameManager, RuleTrigger, PlayerSpawn, rule props, ExitTrigger, and NavMesh.
            Vector3 startRoomCenter = startRoomNode.transform.position;
            GameLiveOrDieManager gameManager = UnityEngine.Object.FindFirstObjectByType<GameLiveOrDieManager>();

            GameObject ruleTriggerGo = SetupRuleTrigger(newMapRoot.transform, startRoomCenter, gameManager);
            TextMeshProUGUI countdownTmp = EnsureMinigameCountdownHud();
            AlignSceneGameplayObjects(startRoomCenter, oldRoom1Center);

            if (gameManager != null)
            {
                Undo.RecordObject(gameManager, "Wire GameLiveOrDieManager to New Map");
                gameManager.currentRoom = startRoomNode;
                gameManager.triggerRuleObject = ruleTriggerGo;
                gameManager.maxConnectionDistance = RecommendedMaxConnectionDistance;
                gameManager.allExitDoors.Clear();

                AudioClip lingeringOst = LoadLingeringOstClip();
                if (lingeringOst != null)
                    gameManager.lingeringAmbienceOst = lingeringOst;

                if (countdownTmp != null)
                {
                    SerializedObject gmSo = new SerializedObject(gameManager);
                    SerializedProperty countdownProp = gmSo.FindProperty("countdownTextUI");
                    if (countdownProp != null)
                    {
                        countdownProp.objectReferenceValue = countdownTmp;
                        gmSo.ApplyModifiedProperties();
                    }
                }

                EditorUtility.SetDirty(gameManager);
            }

            bool navMeshBaked = ConfigureAndBakeNavMesh(startRoomCenter, doorLayer);

            // 6. Dry-run verify interior vs outer EXIT separation using the exact pivot logic.
            VerifyDoorLinkSeparation(createdRoomNodes, RecommendedMaxConnectionDistance,
                out int interiorDoors, out int exitDoors, out float maxInteriorDist, out float minExitDist);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            string summary =
                $"[LiveOrDie Setup Complete]\n" +
                $"- Rooms: {createdRoomNodes.Count} (Inner: {innerRoomCount}, Outer Exit: {outerRoomCount})\n" +
                $"- Doors configured: {totalDoors} | 3D TMP screens: {totalScreens}\n" +
                $"- Door classification @ maxConnectionDistance={RecommendedMaxConnectionDistance:F2}m: " +
                $"{interiorDoors} interior (max {maxInteriorDist:F2}m), {exitDoors} EXIT (min {minExitDist:F2}m)\n" +
                $"- Room lights added: {addedLights}\n" +
                $"- RuleTrigger: {(ruleTriggerGo != null ? ruleTriggerGo.name : "Missing")}\n" +
                $"- GameManager wired: {(gameManager != null ? "YES" : "NOT FOUND")}\n" +
                $"- NavMesh rebaked: {(navMeshBaked ? "YES" : "NO (NavMeshSurface not found)")}";

            Debug.Log($"<color=green>{summary}</color>");
            EditorUtility.DisplayDialog("LiveOrDie New Map Setup Complete", summary, "OK");
        }

        [MenuItem("Tools/LiveOrDie/Flip All New Map Door Swing Angles (±90°)")]
        public static void FlipAllDoorSwingAngles()
        {
            GameObject newMapRoot = ResolveNewMapRoot();
            if (newMapRoot == null)
            {
                EditorUtility.DisplayDialog("LiveOrDie", $"Could not find '{NewMapRootName}' in the active scene.", "OK");
                return;
            }

            DoorInteractable[] doors = newMapRoot.GetComponentsInChildren<DoorInteractable>(true);
            if (doors.Length == 0)
            {
                EditorUtility.DisplayDialog("LiveOrDie", "No DoorInteractable components found under the new map. Run 'Setup New Map In Active Scene' first.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Flip LiveOrDie Door Swing Angles");
            int undoGroup = Undo.GetCurrentGroup();

            float firstNewAngle = 0f;
            for (int i = 0; i < doors.Length; i++)
            {
                SerializedObject so = new SerializedObject(doors[i]);
                SerializedProperty angleProp = so.FindProperty("openAngle");
                if (angleProp != null)
                {
                    float flipped = -angleProp.floatValue;
                    if (Mathf.Approximately(flipped, 0f))
                        flipped = DefaultDoorOpenAngle;
                    angleProp.floatValue = flipped;
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(doors[i]);
                    if (i == 0) firstNewAngle = flipped;
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<color=cyan>[LiveOrDie] Flipped openAngle to {firstNewAngle:F0}° on {doors.Length} doors.</color>");
        }

        [MenuItem("Tools/LiveOrDie/Apply Elevator LED Font Style To All Door Screens")]
        public static void ApplyElevatorLedStyleToDoorScreens()
        {
            GameObject newMapRoot = ResolveNewMapRoot();
            if (newMapRoot == null)
            {
                EditorUtility.DisplayDialog("LiveOrDie", $"Could not find '{NewMapRootName}' in the active scene.", "OK");
                return;
            }

            LoadElevatorLedStyle(out TMP_FontAsset ledFont, out Color ledColor);

            TextMeshPro[] allTexts = newMapRoot.GetComponentsInChildren<TextMeshPro>(true);
            if (allTexts.Length == 0)
            {
                EditorUtility.DisplayDialog("LiveOrDie", "No door TextMeshPro displays found under the new map. Run 'Setup New Map In Active Scene' first.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Apply Elevator LED Font Style To Door Screens");
            int undoGroup = Undo.GetCurrentGroup();

            int updated = 0;
            for (int i = 0; i < allTexts.Length; i++)
            {
                TextMeshPro tmp = allTexts[i];
                if (tmp == null) continue;

                Undo.RecordObject(tmp, "Apply Elevator LED Style");
                ApplyElevatorLedTextStyle(tmp, ledFont, ledColor);
                EditorUtility.SetDirty(tmp);
                updated++;
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<color=green>[LiveOrDie] Applied Elevator LED font ({(ledFont != null ? ledFont.name : "default")}) & style to {updated} door screens.</color>");
        }

        [MenuItem("Tools/LiveOrDie/Assign Lingering Ambience OST To GameManager")]
        public static void AssignLingeringOstToGameManager()
        {
            GameLiveOrDieManager gameManager = UnityEngine.Object.FindFirstObjectByType<GameLiveOrDieManager>();
            if (gameManager == null)
            {
                EditorUtility.DisplayDialog("LiveOrDie", "Could not find GameLiveOrDieManager in the active scene.", "OK");
                return;
            }

            AudioClip ostClip = LoadLingeringOstClip();
            if (ostClip == null)
            {
                EditorUtility.DisplayDialog("LiveOrDie", $"Could not find '{LingeringOstAssetPath}'.", "OK");
                return;
            }

            Undo.RecordObject(gameManager, "Assign Lingering Ambience OST");
            gameManager.lingeringAmbienceOst = ostClip;
            gameManager.lingeringAudioType = AudioType.Ambient;
            gameManager.restartOstOnRoomTransition = true;
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            Debug.Log($"<color=green>[LiveOrDie] Assigned '{ostClip.name}' to GameLiveOrDieManager.lingeringAmbienceOst.</color>");
        }

        [MenuItem("Tools/LiveOrDie/Assign Door Open & Slam Audio To GameManager")]
        public static void AssignDoorAudioToGameManager()
        {
            GameLiveOrDieManager gameManager = UnityEngine.Object.FindFirstObjectByType<GameLiveOrDieManager>();
            if (gameManager == null)
            {
                EditorUtility.DisplayDialog("LiveOrDie", "Could not find GameLiveOrDieManager in the active scene.", "OK");
                return;
            }

            AudioClip openClip = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorOpenAudioAssetPath);
            AudioClip slamClip = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorSlamAudioAssetPath);

            if (openClip == null && slamClip == null)
            {
                EditorUtility.DisplayDialog(
                    "LiveOrDie",
                    $"Could not find door audio clips:\n- {DoorOpenAudioAssetPath}\n- {DoorSlamAudioAssetPath}",
                    "OK");
                return;
            }

            Undo.RecordObject(gameManager, "Assign LiveOrDie Door Audio");
            if (openClip != null) gameManager.doorOpenSound = openClip;
            if (slamClip != null) gameManager.doorSlamSound = slamClip;
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            Debug.Log($"<color=green>[LiveOrDie] Assigned door audio on GameManager: Open='{(openClip != null ? openClip.name : "missing")}', Slam='{(slamClip != null ? slamClip.name : "missing")}'.</color>");
        }

        [MenuItem("Tools/LiveOrDie/Restore LiveOrDieMinigameScreen HUD")]
        public static void RestoreMinigameCountdownHudMenu()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Restore LiveOrDieMinigameScreen HUD");
            int undoGroup = Undo.GetCurrentGroup();

            TextMeshProUGUI countdownTmp = EnsureMinigameCountdownHud();
            GameLiveOrDieManager gameManager = UnityEngine.Object.FindFirstObjectByType<GameLiveOrDieManager>();
            if (gameManager != null && countdownTmp != null)
            {
                SerializedObject gmSo = new SerializedObject(gameManager);
                SerializedProperty countdownProp = gmSo.FindProperty("countdownTextUI");
                if (countdownProp != null)
                {
                    countdownProp.objectReferenceValue = countdownTmp;
                    gmSo.ApplyModifiedProperties();
                    EditorUtility.SetDirty(gameManager);
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            if (countdownTmp != null)
                Selection.activeGameObject = countdownTmp.transform.parent.gameObject;

            Debug.Log("<color=green>[LiveOrDie] Restored standalone 'LiveOrDieMinigameScreen / Countdown' HUD and wired it to GameManager.</color>");
        }

        private static TextMeshProUGUI EnsureMinigameCountdownHud()
        {
            GameObject canvasGo = GameObject.Find(MinigameHudName);
            if (canvasGo == null)
            {
                canvasGo = new GameObject(MinigameHudName);
                Undo.RegisterCreatedObjectUndo(canvasGo, "Create LiveOrDieMinigameScreen");

                int playerLayer = LayerMask.NameToLayer("Player");
                if (playerLayer >= 0)
                    canvasGo.layer = playerLayer;

                Canvas canvas = Undo.AddComponent<Canvas>(canvasGo);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;

                UnityEngine.UI.CanvasScaler scaler = Undo.AddComponent<UnityEngine.UI.CanvasScaler>(canvasGo);
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
                scaler.referencePixelsPerUnit = 100f;

                Undo.AddComponent<UnityEngine.UI.GraphicRaycaster>(canvasGo);
            }

            Transform existingCountdown = canvasGo.transform.Find(CountdownTextName);
            GameObject textGo;
            if (existingCountdown != null)
            {
                textGo = existingCountdown.gameObject;
                Undo.RecordObject(textGo.transform, "Update Countdown HUD");
            }
            else
            {
                textGo = new GameObject(CountdownTextName);
                Undo.RegisterCreatedObjectUndo(textGo, "Create Countdown HUD");
                textGo.transform.SetParent(canvasGo.transform, false);
                textGo.layer = canvasGo.layer;
            }

            TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
            if (tmp == null)
                tmp = Undo.AddComponent<TextMeshProUGUI>(textGo);
            else
                Undo.RecordObject(tmp, "Configure Countdown TextMeshProUGUI");

            RectTransform rect = tmp.rectTransform;
            Undo.RecordObject(rect, "Configure Countdown RectTransform");
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(506.13034f, -58.677612f);
            rect.sizeDelta = new Vector2(1012.2607f, 117.355225f);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;

            string liberationPath = AssetDatabase.GUIDToAssetPath(LiberationSansFontGuid);
            TMP_FontAsset hudFont = !string.IsNullOrEmpty(liberationPath)
                ? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(liberationPath)
                : TMP_Settings.defaultFontAsset;

            if (hudFont != null)
                tmp.font = hudFont;

            tmp.text = "Tik tak";
            tmp.fontSize = 60f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;

            EditorUtility.SetDirty(tmp);
            return tmp;
        }

        private static GameObject ResolveNewMapRoot()
        {
            if (Selection.activeGameObject != null && CollectRoomEntries(Selection.activeGameObject.transform).Count >= 7)
                return Selection.activeGameObject;

            return FindRootGameObjectByName(NewMapRootName);
        }

        private static GameObject FindRootGameObjectByName(string objectName)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
                return null;

            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && string.Equals(roots[i].name, objectName, StringComparison.Ordinal))
                    return roots[i];
            }

            return null;
        }

        private static Vector3 ResolveOldRoom1WorldCenter(GameObject oldMapRoot)
        {
            if (oldMapRoot != null)
            {
                Transform[] transforms = oldMapRoot.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    if (string.Equals(transforms[i].name, "Room1", StringComparison.OrdinalIgnoreCase))
                    {
                        Renderer rend = transforms[i].GetComponent<Renderer>();
                        if (rend != null)
                            return rend.bounds.center;
                    }
                }
            }

            return FallbackOldRoom1WorldCenter;
        }

        private static List<(Transform folder, GameObject roomGo, int roomId)> CollectRoomEntries(Transform mapRoot)
        {
            var results = new List<(Transform folder, GameObject roomGo, int roomId)>();
            if (mapRoot == null)
                return results;

            for (int i = 0; i < mapRoot.childCount; i++)
            {
                Transform folder = mapRoot.GetChild(i);
                if (folder == null) continue;

                for (int c = 0; c < folder.childCount; c++)
                {
                    Transform child = folder.GetChild(c);
                    if (child == null) continue;

                    Match match = RoomNameRegex.Match(child.name);
                    if (match.Success && int.TryParse(match.Groups[1].Value, out int roomId))
                    {
                        results.Add((folder, child.gameObject, roomId));
                        break;
                    }
                }
            }

            return results;
        }

        private static void SetupDoorObject(
            GameObject doorGo,
            RoomNode ownerRoom,
            int doorLayer,
            TMP_FontAsset fontAsset,
            Color textColor,
            ref int screenCount)
        {
            if (doorLayer >= 0 && doorGo.layer != doorLayer)
            {
                Undo.RecordObject(doorGo, "Set Door Layer");
                doorGo.layer = doorLayer;
            }

            // 1. Fit BoxCollider tightly to the door mesh bounds.
            BoxCollider box = doorGo.GetComponent<BoxCollider>();
            if (box == null)
                box = Undo.AddComponent<BoxCollider>(doorGo);
            else
                Undo.RecordObject(box, "Configure Door BoxCollider");

            box.isTrigger = false;
            MeshFilter mf = doorGo.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds localBounds = mf.sharedMesh.bounds;
                box.center = localBounds.center;
                box.size = localBounds.size;
            }

            // 2. Add DoorController BEFORE DoorInteractable so PlayerInteractor hits DoorController first.
            DoorController doorCtrl = doorGo.GetComponent<DoorController>();
            if (doorCtrl == null)
                doorCtrl = Undo.AddComponent<DoorController>(doorGo);
            else
                Undo.RecordObject(doorCtrl, "Configure DoorController");

            doorCtrl.currentRoom = ownerRoom;
            doorCtrl.isLocked = false;
            doorCtrl.isDoorExit = false;
            doorCtrl.closeDuration = DefaultDoorDuration;

            DoorInteractable interactable = doorGo.GetComponent<DoorInteractable>();
            if (interactable == null)
                interactable = Undo.AddComponent<DoorInteractable>(doorGo);

            EnsureDoorControllerPrecedesInteractable(doorGo, doorCtrl, interactable);

            SerializedObject interactableSo = new SerializedObject(interactable);
            SerializedProperty lockedProp = interactableSo.FindProperty("locked");
            if (lockedProp != null) lockedProp.boolValue = false;

            SerializedProperty colliderProp = interactableSo.FindProperty("blockingCollider");
            if (colliderProp != null) colliderProp.objectReferenceValue = box;

            SerializedProperty angleProp = interactableSo.FindProperty("openAngle");
            if (angleProp != null && Mathf.Approximately(angleProp.floatValue, 0f))
                angleProp.floatValue = DefaultDoorOpenAngle;

            SerializedProperty durationProp = interactableSo.FindProperty("openDuration");
            if (durationProp != null) durationProp.floatValue = DefaultDoorDuration;

            interactableSo.ApplyModifiedProperties();

            // 3. Create or refresh the 3D world-space TextMeshPro display on the door's interior screen plate.
            if (SetupDoorScreenText(doorGo, ownerRoom.transform.position, doorLayer, fontAsset, textColor))
                screenCount++;

            EditorUtility.SetDirty(doorCtrl);
            EditorUtility.SetDirty(interactable);
        }

        private static void EnsureDoorControllerPrecedesInteractable(
            GameObject doorGo,
            DoorController doorCtrl,
            DoorInteractable interactable)
        {
            Component[] components = doorGo.GetComponents<Component>();
            int ctrlIndex = Array.IndexOf(components, doorCtrl);
            int interactIndex = Array.IndexOf(components, interactable);

            while (ctrlIndex > interactIndex && ctrlIndex > 0)
            {
                if (!ComponentUtility.MoveComponentUp(doorCtrl))
                    break;

                components = doorGo.GetComponents<Component>();
                ctrlIndex = Array.IndexOf(components, doorCtrl);
                interactIndex = Array.IndexOf(components, interactable);
            }
        }

        private static bool SetupDoorScreenText(
            GameObject doorGo,
            Vector3 roomCenter,
            int doorLayer,
            TMP_FontAsset fontAsset,
            Color textColor)
        {
            Renderer screenRenderer = null;
            for (int i = 0; i < doorGo.transform.childCount; i++)
            {
                Transform child = doorGo.transform.GetChild(i);
                if (child == null || child.name == DoorTextObjectName)
                    continue;

                Renderer childRend = child.GetComponent<Renderer>();
                if (childRend != null)
                {
                    screenRenderer = childRend;
                    if (doorLayer >= 0 && child.gameObject.layer != doorLayer)
                    {
                        Undo.RecordObject(child.gameObject, "Set Door Screen Layer");
                        child.gameObject.layer = doorLayer;
                    }
                    break;
                }
            }

            Renderer doorRenderer = doorGo.GetComponent<Renderer>();
            Vector3 anchorCenter = screenRenderer != null
                ? screenRenderer.bounds.center
                : (doorRenderer != null ? doorRenderer.bounds.center + Vector3.up * 0.62f : doorGo.transform.position + Vector3.up * 0.62f);

            Vector3 inwardToRoom = roomCenter - anchorCenter;
            inwardToRoom.y = 0f;
            if (inwardToRoom.sqrMagnitude < 0.0001f)
                inwardToRoom = Vector3.forward;
            inwardToRoom.Normalize();

            Transform existingText = doorGo.transform.Find(DoorTextObjectName);
            GameObject textGo;
            if (existingText != null)
            {
                textGo = existingText.gameObject;
                Undo.RecordObject(textGo.transform, "Update Door Distance Text");
            }
            else
            {
                textGo = new GameObject(DoorTextObjectName);
                Undo.RegisterCreatedObjectUndo(textGo, "Create Door Distance Text");
                textGo.transform.SetParent(doorGo.transform, false);
            }

            if (doorLayer >= 0)
                textGo.layer = doorLayer;

            // Place slightly in front of the interior screen plate and orient TMP's visible front (-forward) into the room.
            // Compensate for any FBX unit scale on parent folders so the text always renders at true 1:1 world meters.
            textGo.transform.position = anchorCenter + inwardToRoom * 0.018f;
            textGo.transform.rotation = Quaternion.LookRotation(-inwardToRoom, Vector3.up);
            Vector3 parentScale = doorGo.transform.lossyScale;
            textGo.transform.localScale = new Vector3(
                1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));

            TextMeshPro tmp = textGo.GetComponent<TextMeshPro>();
            if (tmp == null)
                tmp = Undo.AddComponent<TextMeshPro>(textGo);
            else
                Undo.RecordObject(tmp, "Configure Door Distance Text");

            tmp.text = "0";
            ApplyElevatorLedTextStyle(tmp, fontAsset, textColor);

            RectTransform rect = textGo.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.sizeDelta = new Vector2(0.46f, 0.22f);
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            EditorUtility.SetDirty(tmp);
            return true;
        }

        private static void ApplyElevatorLedTextStyle(TextMeshPro tmp, TMP_FontAsset fontAsset, Color textColor)
        {
            if (fontAsset != null)
            {
                tmp.font = fontAsset;
                if (fontAsset.material != null)
                    tmp.fontSharedMaterial = fontAsset.material;
            }

            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.4f;
            tmp.fontSizeMax = 2.0f;
            tmp.margin = Vector4.zero;

            MeshRenderer textRenderer = tmp.GetComponent<MeshRenderer>();
            if (textRenderer != null)
            {
                textRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                textRenderer.receiveShadows = false;
            }
        }

        private static Light FindTemplateRoomLight(Transform mapRoot)
        {
            if (mapRoot == null) return null;
            return mapRoot.GetComponentInChildren<Light>(true);
        }

        private static bool EnsureRoomLight(Transform folder, Vector3 roomCenter, Light templateLight)
        {
            if (folder == null || folder.GetComponentInChildren<Light>(true) != null)
                return false;

            GameObject lightGo;
            if (templateLight != null)
            {
                // Clone the existing scene light so HDRP HDAdditionalLightData and tuned intensity/range stay intact.
                lightGo = UnityEngine.Object.Instantiate(templateLight.gameObject, folder);
                lightGo.name = RoomLightObjectName;
                Undo.RegisterCreatedObjectUndo(lightGo, "Create Room Ceiling Light");
                lightGo.transform.position = roomCenter + Vector3.up * 2.85f;
                lightGo.transform.rotation = Quaternion.identity;

                Light clonedLight = lightGo.GetComponent<Light>();
                if (clonedLight != null)
                    clonedLight.shadows = LightShadows.None;
            }
            else
            {
                lightGo = new GameObject(RoomLightObjectName);
                Undo.RegisterCreatedObjectUndo(lightGo, "Create Room Ceiling Light");
                lightGo.transform.SetParent(folder, false);
                lightGo.transform.position = roomCenter + Vector3.up * 2.85f;
                lightGo.transform.rotation = Quaternion.identity;

                Light pointLight = Undo.AddComponent<Light>(lightGo);
                pointLight.type = LightType.Point;
                pointLight.shadows = LightShadows.None;
                pointLight.color = new Color(1f, 0.96f, 0.88f);
                pointLight.intensity = 23f;
                pointLight.range = 10f;
            }

            return true;
        }

        private static GameObject SetupRuleTrigger(
            Transform mapRoot,
            Vector3 startRoomCenter,
            GameLiveOrDieManager gameManager)
        {
            Transform existing = mapRoot.Find(RuleTriggerName);
            GameObject triggerGo;
            if (existing != null)
            {
                triggerGo = existing.gameObject;
                Undo.RecordObject(triggerGo.transform, "Update RuleTrigger");
            }
            else
            {
                triggerGo = new GameObject(RuleTriggerName);
                Undo.RegisterCreatedObjectUndo(triggerGo, "Create RuleTrigger");
                triggerGo.transform.SetParent(mapRoot, false);
            }

            triggerGo.transform.position = startRoomCenter + Vector3.up * 1.5f;
            triggerGo.transform.rotation = Quaternion.identity;
            triggerGo.transform.localScale = Vector3.one;

            BoxCollider box = triggerGo.GetComponent<BoxCollider>();
            if (box == null)
                box = Undo.AddComponent<BoxCollider>(triggerGo);
            else
                Undo.RecordObject(box, "Configure RuleTrigger BoxCollider");

            box.isTrigger = true;
            box.center = Vector3.zero;
            box.size = new Vector3(4.2f, 3.0f, 4.2f);

            AudioSource audioSrc = triggerGo.GetComponent<AudioSource>();
            if (audioSrc == null)
                audioSrc = Undo.AddComponent<AudioSource>(triggerGo);
            else
                Undo.RecordObject(audioSrc, "Configure RuleTrigger AudioSource");

            audioSrc.playOnAwake = false;
            audioSrc.loop = false;
            audioSrc.spatialBlend = 0f;

            RuleTrigger trigger = triggerGo.GetComponent<RuleTrigger>();
            if (trigger == null)
                trigger = Undo.AddComponent<RuleTrigger>(triggerGo);
            else
                Undo.RecordObject(trigger, "Configure RuleTrigger");

            trigger.audioSource = audioSrc;
            if (gameManager != null && gameManager.audioRuleIntro != null)
                trigger.ruleAudio = gameManager.audioRuleIntro;

            EditorUtility.SetDirty(trigger);
            return triggerGo;
        }

        private static void AlignSceneGameplayObjects(Vector3 newRoom1Center, Vector3 oldRoom1Center)
        {
            // Shift Player (PlayerSpawn / PlayerSingle) and Room1 rule-pedestal props only if still sitting at the legacy map offset.
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player")
                ?? FindRootGameObjectByName("PlayerSpawn")
                ?? FindRootGameObjectByName("PlayerSingle");
            if (playerObj != null)
            {
                Vector2 flatDist = new Vector2(
                    playerObj.transform.position.x - newRoom1Center.x,
                    playerObj.transform.position.z - newRoom1Center.z);

                if (flatDist.magnitude > 3.5f)
                {
                    Vector3 shift = new Vector3(
                        newRoom1Center.x - oldRoom1Center.x,
                        0f,
                        newRoom1Center.z - oldRoom1Center.z);

                    Undo.RecordObject(playerObj.transform, $"Align {playerObj.name} to New Room1");
                    playerObj.transform.position += shift;
                    EditorUtility.SetDirty(playerObj.transform);

                    string[] startRoomProps = { "pCylinder6", "Cube", "Text (TMP)" };
                    for (int i = 0; i < startRoomProps.Length; i++)
                    {
                        GameObject go = FindRootGameObjectByName(startRoomProps[i]);
                        if (go == null) continue;

                        Undo.RecordObject(go.transform, $"Align {go.name} to New Room1");
                        go.transform.position += shift;
                        EditorUtility.SetDirty(go.transform);
                    }
                }
            }

            // Re-center ExitTrigger below the new map with generous margin past all 30 outer EXIT doors.
            GameObject exitTrigger = FindRootGameObjectByName("ExitTrigger");
            if (exitTrigger != null)
            {
                Undo.RecordObject(exitTrigger.transform, "Align ExitTrigger to New Map");
                exitTrigger.transform.position = new Vector3(newRoom1Center.x, -13.27f, newRoom1Center.z);
                exitTrigger.transform.localScale = new Vector3(52f, 1.6f, 52f);
                EditorUtility.SetDirty(exitTrigger.transform);
            }
        }

        private static bool ConfigureAndBakeNavMesh(Vector3 mapCenter, int doorLayer)
        {
            NavMeshSurface surface = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            if (surface == null)
                return false;

            Undo.RecordObject(surface.transform, "Align NavMeshSurface to New Map");
            Undo.RecordObject(surface, "Configure NavMeshSurface for New Map");

            surface.transform.position = new Vector3(mapCenter.x, 0f, mapCenter.z);
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(0f, 1.8f, 0f);
            surface.size = new Vector3(42f, 4.0f, 38f);
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            if (doorLayer >= 0)
                surface.layerMask = ~(1 << doorLayer);

            surface.BuildNavMesh();
            EditorUtility.SetDirty(surface);
            return true;
        }

        private static void VerifyDoorLinkSeparation(
            List<RoomNode> rooms,
            float maxConnectionDistance,
            out int interiorCount,
            out int exitCount,
            out float maxInteriorDist,
            out float minExitDist)
        {
            interiorCount = 0;
            exitCount = 0;
            maxInteriorDist = 0f;
            minExitDist = float.MaxValue;

            foreach (RoomNode room in rooms)
            {
                foreach (RoomConnection conn in room.connections)
                {
                    if (conn.localDoor == null || conn.localDoor.doorObject == null)
                        continue;

                    Renderer doorRender = conn.localDoor.doorObject.GetComponent<Renderer>();
                    Vector3 doorCenter = doorRender != null
                        ? doorRender.bounds.center
                        : conn.localDoor.doorObject.transform.position;

                    float minDist = float.MaxValue;
                    foreach (RoomNode otherRoom in rooms)
                    {
                        if (otherRoom == room) continue;
                        float dist = Vector3.Distance(doorCenter, otherRoom.transform.position);
                        if (dist < minDist) minDist = dist;
                    }

                    if (minDist <= maxConnectionDistance)
                    {
                        interiorCount++;
                        if (minDist > maxInteriorDist) maxInteriorDist = minDist;
                    }
                    else
                    {
                        exitCount++;
                        if (minDist < minExitDist) minExitDist = minDist;
                    }
                }
            }

            if (minExitDist == float.MaxValue) minExitDist = 0f;
        }

        private static void LoadElevatorLedStyle(out TMP_FontAsset fontAsset, out Color textColor)
        {
            fontAsset = null;
            textColor = FallbackElevatorLedColor;

            ElevatorDisplayConfig displayConfig = AssetDatabase.LoadAssetAtPath<ElevatorDisplayConfig>(ElevatorDisplayConfigPath);
            if (displayConfig != null)
            {
                fontAsset = displayConfig.ledFont;
                textColor = displayConfig.textColor;
            }

            if (fontAsset == null)
            {
                string fontPath = AssetDatabase.GUIDToAssetPath(ElevatorLedFontGuid);
                if (!string.IsNullOrEmpty(fontPath))
                    fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
            }

            if (fontAsset == null)
                fontAsset = TMP_Settings.defaultFontAsset;
        }

        private static AudioClip LoadLingeringOstClip()
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(LingeringOstAssetPath);
            if (clip != null)
                return clip;

            string guidPath = AssetDatabase.GUIDToAssetPath(LingeringOstGuid);
            return !string.IsNullOrEmpty(guidPath)
                ? AssetDatabase.LoadAssetAtPath<AudioClip>(guidPath)
                : null;
        }
    }
}
#endif
