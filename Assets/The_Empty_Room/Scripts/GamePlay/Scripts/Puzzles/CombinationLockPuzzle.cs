using System;
using TER.Interaction;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Puzzles
{
    public class CombinationLockPuzzle : MonoBehaviour
    {
        public event Action Solved;

        private Canvas canvas;
        private Text title;
        private Text display;
        private Text hint;
        private PuzzleDefinition definition;
        private string input = string.Empty;

        private void Awake()
        {
            canvas = OverlayCanvas.Create("CombinationLockCanvas", 90);
            canvas.transform.SetParent(transform, false);

            Image dim = CreatePanel(canvas.transform, new Color(0f, 0f, 0f, 0.7f));
            Stretch(dim.rectTransform);

            Image sheet = CreatePanel(canvas.transform, new Color(0.1f, 0.1f, 0.1f, 0.96f));
            RectTransform sheetRect = sheet.rectTransform;
            sheetRect.anchorMin = new Vector2(0.32f, 0.12f);
            sheetRect.anchorMax = new Vector2(0.68f, 0.88f);
            sheetRect.offsetMin = Vector2.zero;
            sheetRect.offsetMax = Vector2.zero;

            title = OverlayCanvas.CreateText(sheet.transform, "Title", 28, TextAnchor.MiddleCenter);
            title.text = "Khóa số";
            SetAnchors(title.rectTransform, 0.08f, 0.86f, 0.92f, 0.98f);

            display = OverlayCanvas.CreateText(sheet.transform, "Display", 40, TextAnchor.MiddleCenter);
            SetAnchors(display.rectTransform, 0.1f, 0.72f, 0.9f, 0.86f);

            hint = OverlayCanvas.CreateText(sheet.transform, "Hint", 18, TextAnchor.MiddleCenter);
            hint.color = new Color(0.8f, 0.8f, 0.8f);
            SetAnchors(hint.rectTransform, 0.08f, 0.02f, 0.92f, 0.1f);
            hint.text = "Esc — Đóng";

            BuildKeypad(sheet.transform);
            Hide();
        }

        public void Show(PuzzleDefinition puzzle)
        {
            definition = puzzle;
            input = string.Empty;
            if (title != null)
            {
                title.text = puzzle != null && !string.IsNullOrEmpty(puzzle.DisplayName)
                    ? puzzle.DisplayName
                    : "Khóa số";
            }

            RefreshDisplay();
            canvas.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (canvas != null)
                canvas.gameObject.SetActive(false);
        }

        private void BuildKeypad(Transform parent)
        {
            string[] keys =
            {
                "1", "2", "3",
                "4", "5", "6",
                "7", "8", "9",
                "C", "0", "OK"
            };

            float startY = 0.66f;
            float height = 0.12f;
            float gap = 0.02f;

            for (int i = 0; i < keys.Length; i++)
            {
                int row = i / 3;
                int col = i % 3;
                string key = keys[i];

                Button button = OverlayCanvas.CreateButton(parent, key, new Vector2(0f, 0f));
                RectTransform rect = button.GetComponent<RectTransform>();
                float x0 = 0.08f + col * 0.3f;
                float y1 = startY - row * (height + gap);
                float y0 = y1 - height;
                SetAnchors(rect, x0, y0, x0 + 0.28f, y1);

                string captured = key;
                button.onClick.AddListener(() => Press(captured));
            }
        }

        private void Press(string key)
        {
            if (definition == null)
                return;

            if (key == "C")
            {
                input = string.Empty;
                hint.text = "Esc — Đóng";
                RefreshDisplay();
                return;
            }

            if (key == "OK")
            {
                Submit();
                return;
            }

            int maxLength = definition.Combination != null ? definition.Combination.Length : 3;
            if (input.Length >= maxLength)
                return;

            input += key;
            RefreshDisplay();
        }

        private void Submit()
        {
            if (definition == null)
                return;

            if (input == definition.Combination)
            {
                hint.text = "Đúng.";
                Solved?.Invoke();
                return;
            }

            input = string.Empty;
            hint.text = !string.IsNullOrEmpty(definition.LockedMessage)
                ? definition.LockedMessage
                : "Sai mật mã.";
            RefreshDisplay();
        }

        private void RefreshDisplay()
        {
            if (display == null)
                return;

            int length = definition != null && definition.Combination != null
                ? definition.Combination.Length
                : 3;

            display.text = input.PadRight(length, '_');
        }

        private static Image CreatePanel(Transform parent, Color color)
        {
            GameObject go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetAnchors(RectTransform rect, float xMin, float yMin, float xMax, float yMax)
        {
            rect.anchorMin = new Vector2(xMin, yMin);
            rect.anchorMax = new Vector2(xMax, yMax);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
