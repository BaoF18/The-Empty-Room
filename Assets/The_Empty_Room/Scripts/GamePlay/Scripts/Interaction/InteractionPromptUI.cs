using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Interaction
{
    public class InteractionPromptUI : MonoBehaviour
    {
        [Header("Custom UI")]
        [Tooltip("Panel/canvas prompt. Trống thì script bật/tắt object chứa chữ.")]
        [SerializeField] private GameObject promptRoot;
        [Tooltip("TextMeshPro chữ prompt. Ưu tiên dùng cái này.")]
        [SerializeField] private TMP_Text tmpLabel;
        [Tooltip("Unity UI Text cũ. Chỉ dùng nếu không có TMP.")]
        [SerializeField] private Text uiLabel;

        [Header("Fallback")]
        [Tooltip("Nếu chưa gán UI thì Play sẽ tạo canvas chữ mặc định.")]
        [SerializeField] private bool createDefaultIfUnassigned = true;

        private void Awake()
        {
            if (!HasAssignedLabel() && createDefaultIfUnassigned)
                CreateDefault();

            Hide();
        }

        public void Show(string prompt)
        {
            bool visible = !string.IsNullOrEmpty(prompt);
            SetText(visible ? prompt : string.Empty);
            SetVisible(visible);
        }

        public void Hide()
        {
            SetText(string.Empty);
            SetVisible(false);
        }

        private bool HasAssignedLabel()
        {
            return tmpLabel != null || uiLabel != null;
        }

        private void SetText(string prompt)
        {
            if (tmpLabel != null)
                tmpLabel.text = prompt;

            if (uiLabel != null)
                uiLabel.text = prompt;
        }

        private void SetVisible(bool visible)
        {
            if (promptRoot != null)
            {
                promptRoot.SetActive(visible);
                return;
            }

            if (tmpLabel != null)
                tmpLabel.gameObject.SetActive(visible);

            if (uiLabel != null)
                uiLabel.enabled = visible;
        }

        private void CreateDefault()
        {
            Canvas canvas = OverlayCanvas.Create("InteractionPromptCanvas", 50);
            canvas.transform.SetParent(transform, false);
            promptRoot = canvas.gameObject;

            uiLabel = OverlayCanvas.CreateText(
                canvas.transform,
                "Prompt",
                28,
                TextAnchor.LowerCenter);

            RectTransform rect = uiLabel.rectTransform;
            rect.anchorMin = new Vector2(0.2f, 0.16f);
            rect.anchorMax = new Vector2(0.8f, 0.26f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
