#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TER.MiniGame.SafeKeypad.UI;

namespace TER.MiniGame.SafeKeypad.Editor
{
    [InitializeOnLoad]
    public static class SafePrefabBuilder
    {
        private const string PrefabFolder = "Assets/The_Empty_Room/Prefabs/MiniGame/SafeKeypad";
        private const string PrefabSavePath = "Assets/The_Empty_Room/Prefabs/MiniGame/SafeKeypad/CanvasSafeKeypad.prefab";
        private const string ArtPath = "Assets/The_Empty_Room/Art/UI/SafeKeypad/";

        static SafePrefabBuilder()
        {
            CheckAndBuild();
        }

        [UnityEditor.Callbacks.DidReloadScripts]
        private static void OnScriptsReloaded()
        {
            CheckAndBuild();
        }

        private static void CheckAndBuild()
        {
            if (!File.Exists(PrefabSavePath))
            {
                BuildPrefab();
            }
        }

        [MenuItem("Tools/SafeKeypad/Build Safe Keypad Canvas Prefab", false, 1)]
        public static void BuildPrefab()
        {
            if (!Directory.Exists(PrefabFolder))
            {
                Directory.CreateDirectory(PrefabFolder);
                AssetDatabase.Refresh();
            }

            // 1. Tải các Sprites
            Sprite metalPanelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "keypad_metal_panel.png");
            Sprite screenSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "keypad_screen.png");
            Sprite btnNumSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "keypad_btn_num.png");
            Sprite btnClearSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "keypad_btn_clear.png");
            Sprite btnEnterSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "keypad_btn_enter.png");
            Sprite ledGreenSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "led_green.png");
            Sprite ledRedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "led_red.png");

            TMP_FontAsset digitalFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/The_Empty_Room/Art/Fonts/led_dot_matrix/LED Dot-Matrix SDF.asset");
            TMP_FontAsset defaultFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (digitalFont == null) digitalFont = defaultFont;

            // 2. Tạo Root Canvas
            GameObject rootObj = new GameObject("CanvasSafeKeypad");
            Canvas canvas = rootObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 160;

            CanvasScaler scaler = rootObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            rootObj.AddComponent<GraphicRaycaster>();
            SafeKeypadUI keypadUI = rootObj.AddComponent<SafeKeypadUI>();

            // 3. Nền tối làm mờ xung quanh (Dim Background)
            GameObject dimObj = CreateUIElement("BackgroundDim", rootObj.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.one);
            Image dimImg = dimObj.AddComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.75f);

            // 4. Khung Keypad trung tâm (540 x 740)
            GameObject panelObj = CreateUIElement("Keypad_Container", rootObj.transform, Vector2.zero, new Vector2(540, 740));
            Image panelImg = panelObj.AddComponent<Image>();
            if (metalPanelSprite != null) panelImg.sprite = metalPanelSprite;
            panelImg.color = Color.white;

            // Header chữ
            GameObject headerObj = CreateUIElement("Header_Title", panelObj.transform, new Vector2(0, 315), new Vector2(480, 40));
            TextMeshProUGUI headerTxt = headerObj.AddComponent<TextMeshProUGUI>();
            headerTxt.text = "DIGITAL SECURITY SYSTEM";
            headerTxt.font = defaultFont;
            headerTxt.fontSize = 20;
            headerTxt.fontStyle = FontStyles.Bold;
            headerTxt.color = new Color(0.75f, 0.8f, 0.9f, 0.85f);
            headerTxt.alignment = TextAlignmentOptions.Center;

            // 5. Màn hình LCD
            GameObject screenObj = CreateUIElement("LCD_Screen", panelObj.transform, new Vector2(0, 220), new Vector2(460, 120));
            Image screenImg = screenObj.AddComponent<Image>();
            if (screenSprite != null) screenImg.sprite = screenSprite;
            screenImg.color = Color.white;

            // Đèn LED Xanh (Granted)
            GameObject ledGObj = CreateUIElement("LED_Green", screenObj.transform, new Vector2(-195, 32), new Vector2(26, 26));
            Image ledGImg = ledGObj.AddComponent<Image>();
            if (ledGreenSprite != null) ledGImg.sprite = ledGreenSprite;
            ledGImg.color = new Color(0.2f, 0.4f, 0.2f, 0.5f);

            // Đèn LED Đỏ (Denied)
            GameObject ledRObj = CreateUIElement("LED_Red", screenObj.transform, new Vector2(195, 32), new Vector2(26, 26));
            Image ledRImg = ledRObj.AddComponent<Image>();
            if (ledRedSprite != null) ledRImg.sprite = ledRedSprite;
            ledRImg.color = new Color(0.4f, 0.2f, 0.2f, 0.5f);

            // Dòng chữ Status Prompt
            GameObject statusObj = CreateUIElement("Status_Prompt", screenObj.transform, new Vector2(0, 32), new Vector2(340, 28));
            TextMeshProUGUI statusTxt = statusObj.AddComponent<TextMeshProUGUI>();
            statusTxt.text = "NHẬP MÃ 4 SỐ";
            statusTxt.font = defaultFont;
            statusTxt.fontSize = 17;
            statusTxt.fontStyle = FontStyles.Bold;
            statusTxt.color = new Color(0.4f, 0.9f, 0.7f);
            statusTxt.alignment = TextAlignmentOptions.Center;

            // Chữ số mật mã hiển thị (Display Code)
            GameObject codeObj = CreateUIElement("Display_Code", screenObj.transform, new Vector2(0, -16), new Vector2(400, 56));
            TextMeshProUGUI codeTxt = codeObj.AddComponent<TextMeshProUGUI>();
            codeTxt.text = "_  _  _  _";
            codeTxt.font = digitalFont;
            codeTxt.fontSize = 50;
            codeTxt.fontStyle = FontStyles.Bold;
            codeTxt.color = new Color(0.25f, 1f, 0.5f);
            codeTxt.alignment = TextAlignmentOptions.Center;

            // 6. Cụm phím số (Grid 3 x 4)
            // Vị trí tâm cụm nút: Y khoảng -80
            Button[] numButtons = new Button[10];
            Button clearBtn = null;
            Button enterBtn = null;

            float startX = -150f;
            float stepX = 150f;
            float startY = 110f;
            float stepY = -92f;
            Vector2 btnSize = new Vector2(130, 78);

            // Các nút từ 1 đến 9
            int num = 1;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int currentNum = num;
                    Vector2 pos = new Vector2(startX + c * stepX, startY + r * stepY);
                    GameObject btnObj = CreateButton($"Btn_{currentNum}", panelObj.transform, pos, btnSize, btnNumSprite, currentNum.ToString(), defaultFont, Color.white, 38);
                    numButtons[currentNum] = btnObj.GetComponent<Button>();
                    num++;
                }
            }

            // Hàng thứ 4: [ C ] [ 0 ] [ OK ]
            float row4Y = startY + 3 * stepY;

            // Nút C (Clear)
            GameObject clearObj = CreateButton("Btn_Clear", panelObj.transform, new Vector2(startX, row4Y), btnSize, btnClearSprite, "C", defaultFont, new Color(1f, 0.75f, 0.75f), 36);
            clearBtn = clearObj.GetComponent<Button>();

            // Nút 0
            GameObject zeroObj = CreateButton("Btn_0", panelObj.transform, new Vector2(startX + stepX, row4Y), btnSize, btnNumSprite, "0", defaultFont, Color.white, 38);
            numButtons[0] = zeroObj.GetComponent<Button>();

            // Nút ENTER / OK
            GameObject enterObj = CreateButton("Btn_Enter", panelObj.transform, new Vector2(startX + 2 * stepX, row4Y), btnSize, btnEnterSprite, "OK", defaultFont, new Color(0.7f, 1f, 0.8f), 32);
            enterBtn = enterObj.GetComponent<Button>();

            // 7. Huy hiệu nút [TAB] ĐÓNG ở góc trên bên phải
            GameObject tabObj = CreateUIElement("Tab_Exit_Badge", rootObj.transform, new Vector2(820, 480), new Vector2(160, 46));
            Image tabBg = tabObj.AddComponent<Image>();
            tabBg.color = new Color(0.12f, 0.14f, 0.18f, 0.95f);
            Button tabBtn = tabObj.AddComponent<Button>();

            GameObject tabTxtObj = CreateUIElement("Text", tabObj.transform, Vector2.zero, new Vector2(150, 40));
            TextMeshProUGUI tabTxt = tabTxtObj.AddComponent<TextMeshProUGUI>();
            tabTxt.text = "[TAB] ĐÓNG";
            tabTxt.font = defaultFont;
            tabTxt.fontSize = 20;
            tabTxt.fontStyle = FontStyles.Bold;
            tabTxt.color = new Color(1f, 0.85f, 0.3f);
            tabTxt.alignment = TextAlignmentOptions.Center;

            // 8. Hướng dẫn nhỏ phía dưới (Hint Footer)
            GameObject hintObj = CreateUIElement("Hint_Footer", panelObj.transform, new Vector2(0, -320), new Vector2(500, 35));
            TextMeshProUGUI hintTxt = hintObj.AddComponent<TextMeshProUGUI>();
            hintTxt.text = "Phím tắt: [0 - 9], [Enter], [Backspace], [Tab] thoát";
            hintTxt.font = defaultFont;
            hintTxt.fontSize = 15;
            hintTxt.color = new Color(0.6f, 0.65f, 0.75f, 0.8f);
            hintTxt.alignment = TextAlignmentOptions.Center;

            // 9. Gán Serialized Fields vào SafeKeypadUI bằng SerializedObject
            SerializedObject so = new SerializedObject(keypadUI);
            so.FindProperty("displayCodeText").objectReferenceValue = codeTxt;
            so.FindProperty("statusPromptText").objectReferenceValue = statusTxt;
            so.FindProperty("ledGreen").objectReferenceValue = ledGImg;
            so.FindProperty("ledRed").objectReferenceValue = ledRImg;

            SerializedProperty btnProp = so.FindProperty("numberButtons");
            btnProp.arraySize = 10;
            for (int i = 0; i < 10; i++)
            {
                btnProp.GetArrayElementAtIndex(i).objectReferenceValue = numButtons[i];
            }

            so.FindProperty("clearButton").objectReferenceValue = clearBtn;
            so.FindProperty("enterButton").objectReferenceValue = enterBtn;
            so.FindProperty("tabExitButton").objectReferenceValue = tabBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Mặc định ẩn Canvas khi chưa nhấn E
            rootObj.SetActive(false);

            // Lưu Prefab
            PrefabUtility.SaveAsPrefabAsset(rootObj, PrefabSavePath);
            Object.DestroyImmediate(rootObj);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"<color=green><b>[SafeKeypad]</b> Đã tạo thành công Prefab tại: {PrefabSavePath}</color>");
        }

        private static GameObject CreateUIElement(string name, Transform parent, Vector2 anchoredPos, Vector2 sizeDelta, Vector2? anchorMin = null, Vector2? anchorMax = null)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            if (anchorMin.HasValue && anchorMax.HasValue)
            {
                rt.anchorMin = anchorMin.Value;
                rt.anchorMax = anchorMax.Value;
            }
            else
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
            }
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return obj;
        }

        private static GameObject CreateButton(string name, Transform parent, Vector2 pos, Vector2 size, Sprite sprite, string label, TMP_FontAsset font, Color textColor, float fontSize)
        {
            GameObject btnObj = CreateUIElement(name, parent, pos, size);
            Image btnImg = btnObj.AddComponent<Image>();
            if (sprite != null) btnImg.sprite = sprite;
            btnImg.color = Color.white;

            Button btn = btnObj.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            cb.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            btn.colors = cb;

            GameObject labelObj = CreateUIElement("Label", btnObj.transform, Vector2.zero, size);
            TextMeshProUGUI labelTxt = labelObj.AddComponent<TextMeshProUGUI>();
            labelTxt.text = label;
            labelTxt.font = font;
            labelTxt.fontSize = fontSize;
            labelTxt.fontStyle = FontStyles.Bold;
            labelTxt.color = textColor;
            labelTxt.alignment = TextAlignmentOptions.Center;

            return btnObj;
        }
    }
}
#endif
