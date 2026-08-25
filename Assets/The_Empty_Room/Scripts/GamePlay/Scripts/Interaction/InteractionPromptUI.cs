using UnityEngine;
using UnityEngine.UI;

namespace TER.Interaction
{
    public class InteractionPromptUI : MonoBehaviour
    {
        private Text label;

        private void Awake()
        {
            Canvas canvas = OverlayCanvas.Create("InteractionPromptCanvas", 50);
            canvas.transform.SetParent(transform, false);

            label = OverlayCanvas.CreateText(
                canvas.transform,
                "Prompt",
                28,
                TextAnchor.LowerCenter);

            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.2f, 0.08f);
            rect.anchorMax = new Vector2(0.8f, 0.18f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Hide();
        }

        public void Show(string prompt)
        {
            if (label == null)
                return;

            label.text = string.IsNullOrEmpty(prompt) ? string.Empty : prompt;
            label.enabled = !string.IsNullOrEmpty(prompt);
        }

        public void Hide()
        {
            if (label == null)
                return;

            label.text = string.Empty;
            label.enabled = false;
        }
    }
}
