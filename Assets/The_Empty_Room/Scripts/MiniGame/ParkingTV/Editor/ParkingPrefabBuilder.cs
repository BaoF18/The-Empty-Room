#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TER.MiniGame.ParkingTV.Core;
using TER.MiniGame.ParkingTV.UI;

namespace TER.MiniGame.ParkingTV.Editor
{
    [InitializeOnLoad]
    public static class ParkingPrefabBuilder
    {
        private const string PrefabSavePath = "Assets/The_Empty_Room/Prefabs/MiniGame/ParkingTV/CanvasParkingTV.prefab";
        private const string ArtPath = "Assets/The_Empty_Room/Art/UI/ParkingTV/";

        static ParkingPrefabBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (!System.IO.File.Exists(PrefabSavePath))
                {
                    BuildPrefab();
                }
            };
        }

        [MenuItem("Tools/ParkingTV/Build Canvas Prefab", false, 1)]
        public static void BuildPrefab()
        {
            // 1. Tải tất cả các Sprites đã gen
            Sprite carSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "car_topdown.png");
            Sprite coneSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "traffic_cone.png");
            Sprite barrierSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "barrier_fence.png");
            Sprite treeSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "tree_topdown.png");
            Sprite slotSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "parking_slot.png");
            Sprite ticketSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "parking_ticket.png");
            Sprite tvCrtSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "tv_crt_overlay.png");
            Sprite groundSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "parking_ground.png");

            TMP_FontAsset digitalFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/The_Empty_Room/Art/Fonts/led_dot_matrix/LED Dot-Matrix SDF.asset");
            if (digitalFont == null)
            {
                digitalFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            }
            TMP_FontAsset defaultFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");

            // 2. Tạo Root Canvas
            GameObject rootObj = new GameObject("CanvasParkingTV");
            Canvas canvas = rootObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 160;

            CanvasScaler scaler = rootObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            rootObj.AddComponent<GraphicRaycaster>();
            ParkingMiniGame miniGame = rootObj.AddComponent<ParkingMiniGame>();

            // 3. Dark Dim Overlay (Làm mờ nền cảnh 3D xung quanh)
            GameObject dimObj = CreateUIElement("BackgroundDim", rootObj.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 0f), new Vector2(1f, 1f));
            Image dimImg = dimObj.AddComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.78f);

            // 4. Màn hình TV Container (Size 1080 x 920)
            GameObject tvContainer = CreateUIElement("TV_Screen_Container", rootObj.transform, Vector2.zero, new Vector2(1080, 920));

            // Gameplay Panel
            GameObject gameplayPanel = CreateUIElement("GameplayPanel", tvContainer.transform, Vector2.zero, new Vector2(1000, 840));

            // Bãi đỗ xe Ground
            GameObject groundObj = CreateUIElement("ParkingGround", gameplayPanel.transform, Vector2.zero, new Vector2(960, 800));
            Image groundImg = groundObj.AddComponent<Image>();
            if (groundSprite != null) groundImg.sprite = groundSprite;
            groundImg.color = Color.white;

            // Rung chấn Container (Screen Shake Container)
            GameObject shakeContainer = CreateUIElement("Shake_Container", groundObj.transform, Vector2.zero, new Vector2(960, 800));
            RectTransform playAreaRect = shakeContainer.GetComponent<RectTransform>();

            // Cây trang trí
            CreateProp("Tree_TopLeft", shakeContainer.transform, treeSprite, new Vector2(-410, 330), new Vector2(110, 110));
            CreateProp("Tree_TopRight", shakeContainer.transform, treeSprite, new Vector2(410, 330), new Vector2(110, 110));
            CreateProp("Tree_BotLeft", shakeContainer.transform, treeSprite, new Vector2(-410, -330), new Vector2(100, 100));

            // Chướng ngại vật (Obstacles list)
            List<RectTransform> obstacles = new List<RectTransform>();

            // Cọc tiêu 1, 2, 3
            GameObject cone1 = CreateProp("Cone_Obstacle_1", shakeContainer.transform, coneSprite, new Vector2(-110, 60), new Vector2(55, 55));
            GameObject cone2 = CreateProp("Cone_Obstacle_2", shakeContainer.transform, coneSprite, new Vector2(70, -70), new Vector2(55, 55));
            GameObject cone3 = CreateProp("Cone_Obstacle_3", shakeContainer.transform, coneSprite, new Vector2(130, 70), new Vector2(55, 55));
            cone1.AddComponent<ParkingObstacle>().SetShape(ObstacleShape.Circle);
            cone2.AddComponent<ParkingObstacle>().SetShape(ObstacleShape.Circle);
            cone3.AddComponent<ParkingObstacle>().SetShape(ObstacleShape.Circle);
            obstacles.Add(cone1.GetComponent<RectTransform>());
            obstacles.Add(cone2.GetComponent<RectTransform>());
            obstacles.Add(cone3.GetComponent<RectTransform>());

            // Rào chắn Barrier
            GameObject barrier = CreateProp("Barrier_Obstacle", shakeContainer.transform, barrierSprite, new Vector2(-40, -180), new Vector2(180, 45));
            barrier.AddComponent<ParkingObstacle>().SetShape(ObstacleShape.Box);
            obstacles.Add(barrier.GetComponent<RectTransform>());

            // Ô Đỗ Xe (Parking Slot)
            GameObject slotObj = CreateUIElement("ParkingSlot", shakeContainer.transform, new Vector2(250, 160), new Vector2(130, 210));
            Image slotBorderImg = slotObj.AddComponent<Image>();
            if (slotSprite != null) slotBorderImg.sprite = slotSprite;
            slotBorderImg.color = new Color(1f, 0.92f, 0.23f, 1f); // Màu vàng

            ParkingSlotTrigger slotTrigger = slotObj.AddComponent<ParkingSlotTrigger>();

            // Thanh tiến độ giữ yên (Progress Fill)
            GameObject progressObj = CreateUIElement("HoldProgressFill", slotObj.transform, new Vector2(0, -90), new Vector2(110, 14));
            Image progressImg = progressObj.AddComponent<Image>();
            progressImg.type = Image.Type.Filled;
            progressImg.fillMethod = Image.FillMethod.Horizontal;
            progressImg.fillAmount = 0f;
            progressImg.color = new Color(0.25f, 0.95f, 0.35f, 1f);
            progressObj.SetActive(false);

            // Xe hơi người chơi (Player Car)
            GameObject carObj = CreateUIElement("PlayerCar", shakeContainer.transform, new Vector2(-280, -170), new Vector2(60, 110));
            Image carImg = carObj.AddComponent<Image>();
            if (carSprite != null) carImg.sprite = carSprite;
            carImg.color = Color.white;

            TopDownCarController carCtrl = carObj.AddComponent<TopDownCarController>();

            // TV CRT Overlay Frame (Đè lên màn hình tạo hiệu ứng viền TV retro)
            GameObject crtObj = CreateUIElement("TV_CRT_Overlay", tvContainer.transform, Vector2.zero, new Vector2(1080, 920));
            Image crtImg = crtObj.AddComponent<Image>();
            if (tvCrtSprite != null) crtImg.sprite = tvCrtSprite;
            crtImg.raycastTarget = false;

            // 5. Task Banner (Nhiệm vụ góc trên)
            GameObject taskBannerObj = CreateUIElement("TaskBanner", rootObj.transform, new Vector2(0, 485), new Vector2(850, 60));
            Image taskBg = taskBannerObj.AddComponent<Image>();
            taskBg.color = new Color(0.08f, 0.08f, 0.12f, 0.92f);

            GameObject taskTextObj = CreateUIElement("TaskText", taskBannerObj.transform, Vector2.zero, new Vector2(820, 50));
            TextMeshProUGUI taskTMP = taskTextObj.AddComponent<TextMeshProUGUI>();
            taskTMP.text = "<color=#FFEB3B>NHIỆM VỤ:</color> LÁI XE VÀO Ô ĐỖ VÀNG VÀ GIỮ YÊN 1 GIÂY";
            taskTMP.fontSize = 24;
            taskTMP.alignment = TextAlignmentOptions.Center;
            if (defaultFont != null) taskTMP.font = defaultFont;
            taskTMP.color = Color.white;

            // 6. Tab Exit Badge (Góc trên bên phải)
            GameObject tabBadgeObj = CreateUIElement("TabExitBadge", rootObj.transform, new Vector2(820, 485), new Vector2(210, 55));
            Image tabBg = tabBadgeObj.AddComponent<Image>();
            tabBg.color = new Color(0.12f, 0.12f, 0.16f, 0.95f);
            Button tabBtn = tabBadgeObj.AddComponent<Button>();

            GameObject tabTextObj = CreateUIElement("TabText", tabBadgeObj.transform, Vector2.zero, new Vector2(200, 50));
            TextMeshProUGUI tabTMP = tabTextObj.AddComponent<TextMeshProUGUI>();
            tabTMP.text = "<color=#FF5252>[TAB]</color> THOÁT";
            tabTMP.fontSize = 22;
            tabTMP.alignment = TextAlignmentOptions.Center;
            if (defaultFont != null) tabTMP.font = defaultFont;
            tabTMP.color = Color.white;

            // 7. Vé Gửi Xe Cận Cảnh (Parking Ticket UI)
            GameObject ticketPanel = CreateUIElement("ParkingTicketPanel", rootObj.transform, Vector2.zero, new Vector2(580, 780));
            Image ticketBg = ticketPanel.AddComponent<Image>();
            if (ticketSprite != null) ticketBg.sprite = ticketSprite;
            ticketBg.color = Color.white;

            ParkingTicketUI ticketUIComp = ticketPanel.AddComponent<ParkingTicketUI>();

            // Header trên vé
            GameObject ticketHdrObj = CreateUIElement("TicketHeader", ticketPanel.transform, new Vector2(0, 310), new Vector2(500, 50));
            TextMeshProUGUI ticketHdrTMP = ticketHdrObj.AddComponent<TextMeshProUGUI>();
            ticketHdrTMP.text = "PARKING TICKET — SLOT: 3482";
            ticketHdrTMP.fontSize = 24;
            ticketHdrTMP.alignment = TextAlignmentOptions.Center;
            if (defaultFont != null) ticketHdrTMP.font = defaultFont;
            ticketHdrTMP.color = new Color(0.15f, 0.15f, 0.2f, 1f);

            // Mật khẩu LCD to rõ
            GameObject codeTextObj = CreateUIElement("PasswordCodeText", ticketPanel.transform, new Vector2(0, -90), new Vector2(480, 100));
            TextMeshProUGUI codeTMP = codeTextObj.AddComponent<TextMeshProUGUI>();
            codeTMP.text = "3 4 8 2";
            codeTMP.fontSize = 72;
            codeTMP.alignment = TextAlignmentOptions.Center;
            if (digitalFont != null) codeTMP.font = digitalFont;
            codeTMP.color = new Color(0.3f, 1f, 0.45f, 1f); // Neon green LCD

            // Nút đóng vé
            GameObject closeTicketBtnObj = CreateUIElement("CloseTicketButton", ticketPanel.transform, new Vector2(0, -320), new Vector2(220, 50));
            Image closeTicketBg = closeTicketBtnObj.AddComponent<Image>();
            closeTicketBg.color = new Color(0.2f, 0.2f, 0.25f, 0.95f);
            Button closeTicketBtn = closeTicketBtnObj.AddComponent<Button>();

            GameObject closeTicketTextObj = CreateUIElement("CloseTicketText", closeTicketBtnObj.transform, Vector2.zero, new Vector2(200, 45));
            TextMeshProUGUI closeTicketTMP = closeTicketTextObj.AddComponent<TextMeshProUGUI>();
            closeTicketTMP.text = "XÁC NHẬN [TAB]";
            closeTicketTMP.fontSize = 20;
            closeTicketTMP.alignment = TextAlignmentOptions.Center;
            if (defaultFont != null) closeTicketTMP.font = defaultFont;
            closeTicketTMP.color = Color.white;

            ticketPanel.SetActive(false); // Ẩn lúc ban đầu

            // 8. Liên kết các thuộc tính (Wire up Serialized Properties)
            SerializedObject carSO = new SerializedObject(carCtrl);
            carSO.FindProperty("playAreaRect").objectReferenceValue = playAreaRect;
            carSO.FindProperty("screenShakeContainer").objectReferenceValue = shakeContainer.transform;
            SerializedProperty obsProp = carSO.FindProperty("obstacleList");
            obsProp.ClearArray();
            for (int i = 0; i < obstacles.Count; i++)
            {
                obsProp.InsertArrayElementAtIndex(i);
                obsProp.GetArrayElementAtIndex(i).objectReferenceValue = obstacles[i];
            }
            carSO.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject slotSO = new SerializedObject(slotTrigger);
            slotSO.FindProperty("carController").objectReferenceValue = carCtrl;
            slotSO.FindProperty("slotBorderImage").objectReferenceValue = slotBorderImg;
            slotSO.FindProperty("progressFillImage").objectReferenceValue = progressImg;
            slotSO.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject ticketSO = new SerializedObject(ticketUIComp);
            ticketSO.FindProperty("ticketContainer").objectReferenceValue = ticketPanel;
            ticketSO.FindProperty("ticketRect").objectReferenceValue = ticketPanel.GetComponent<RectTransform>();
            ticketSO.FindProperty("passwordTextTMP").objectReferenceValue = codeTMP;
            ticketSO.FindProperty("ticketHeaderTMP").objectReferenceValue = ticketHdrTMP;
            ticketSO.FindProperty("closeTicketButton").objectReferenceValue = closeTicketBtn;
            ticketSO.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject gameSO = new SerializedObject(miniGame);
            gameSO.FindProperty("carController").objectReferenceValue = carCtrl;
            gameSO.FindProperty("parkingSlot").objectReferenceValue = slotTrigger;
            gameSO.FindProperty("ticketUI").objectReferenceValue = ticketUIComp;
            gameSO.FindProperty("gameplayPanel").objectReferenceValue = gameplayPanel;
            gameSO.FindProperty("taskBanner").objectReferenceValue = taskBannerObj;
            gameSO.FindProperty("tabExitBadge").objectReferenceValue = tabBadgeObj;
            gameSO.FindProperty("tabExitButton").objectReferenceValue = tabBtn;
            gameSO.FindProperty("parkingPassword").stringValue = "3482";
            gameSO.ApplyModifiedPropertiesWithoutUndo();

            // 9. Lưu Prefab
            PrefabUtility.SaveAsPrefabAsset(rootObj, PrefabSavePath);
            Object.DestroyImmediate(rootObj);

            Debug.Log($"<color=green>[ParkingPrefabBuilder] ĐÃ TẠO THÀNH CÔNG PREFAB: {PrefabSavePath}</color>");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static GameObject CreateUIElement(string name, Transform parent, Vector2 anchoredPos, Vector2 sizeDelta, Vector2? anchorMin = null, Vector2? anchorMax = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin ?? new Vector2(0.5f, 0.5f);
            rect.anchorMax = anchorMax ?? new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = sizeDelta;
            return go;
        }

        private static GameObject CreateProp(string name, Transform parent, Sprite sprite, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            GameObject go = CreateUIElement(name, parent, anchoredPos, sizeDelta);
            Image img = go.AddComponent<Image>();
            if (sprite != null) img.sprite = sprite;
            img.color = Color.white;
            return go;
        }
    }
}
#endif
