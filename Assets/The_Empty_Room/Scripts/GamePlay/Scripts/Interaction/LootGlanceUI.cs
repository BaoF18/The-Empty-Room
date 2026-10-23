using TER.Items;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Interaction
{
    public class LootGlanceUI : MonoBehaviour
    {
        [Header("UI tự gán")]
        [Tooltip("Panel card, không kéo cả Canvas.")]
        [SerializeField] private GameObject root;
        [SerializeField] private Text nameLabel;
        [SerializeField] private Image icon;
        [SerializeField] private Text keyLabel;
        [SerializeField] private Vector2 screenOffset = new Vector2(72f, 16f);
        [SerializeField] private bool createDefaultIfUnassigned = true;

        RectTransform panel;
        Canvas canvas;

        void Awake()
        {
            if (root == null && createDefaultIfUnassigned)
                CreateDefault();

            if (root != null)
            {
                panel = root.GetComponent<RectTransform>();
                canvas = root.GetComponentInParent<Canvas>();
            }

            Hide();
        }

        public void Show(ItemDefinition item, Vector3 worldPoint, Camera camera)
        {
            if (item == null || camera == null || panel == null)
            {
                Hide();
                return;
            }

            if (nameLabel != null)
                nameLabel.text = string.IsNullOrEmpty(item.DisplayName) ? "Nhặt" : item.DisplayName;

            if (keyLabel != null)
                keyLabel.text = "E";

            if (icon != null)
            {
                icon.sprite = item.Icon;
                icon.enabled = item.Icon != null;
            }

            if (!Place(worldPoint, camera))
            {
                Hide();
                return;
            }

            if (root != null && !root.activeSelf)
                root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null && root.activeSelf)
                root.SetActive(false);
        }

        bool Place(Vector3 worldPoint, Camera camera)
        {
            Vector3 screen = camera.WorldToScreenPoint(worldPoint);
            if (screen.z <= 0.01f)
                return false;

            screen.x += screenOffset.x;
            screen.y += screenOffset.y;

            if (canvas == null)
                canvas = panel.GetComponentInParent<Canvas>();
            if (canvas == null)
                return false;

            RectTransform canvasRect = canvas.transform as RectTransform;
            Camera eventCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect,
                    screen,
                    eventCamera,
                    out Vector2 local))
            {
                return false;
            }

            panel.anchoredPosition = local;
            return true;
        }

        void CreateDefault()
        {
            Canvas created = OverlayCanvas.Create("LootGlanceCanvas", 60);
            created.transform.SetParent(transform, false);
            canvas = created;

            GameObject panelObject = new GameObject("Card");
            panelObject.transform.SetParent(created.transform, false);
            panel = panelObject.AddComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.sizeDelta = new Vector2(280f, 64f);

            Image background = panelObject.AddComponent<Image>();
            background.color = new Color(0.08f, 0.08f, 0.08f, 0.86f);
            background.raycastTarget = false;

            GameObject iconObject = new GameObject("Icon");
            iconObject.transform.SetParent(panel, false);
            RectTransform iconRect = iconObject.AddComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(8f, 0f);
            iconRect.sizeDelta = new Vector2(48f, 48f);
            icon = iconObject.AddComponent<Image>();
            icon.raycastTarget = false;
            icon.preserveAspect = true;

            nameLabel = OverlayCanvas.CreateText(panel, "Name", 22, TextAnchor.MiddleLeft);
            RectTransform nameRect = nameLabel.rectTransform;
            nameRect.anchorMin = new Vector2(0f, 0f);
            nameRect.anchorMax = new Vector2(1f, 1f);
            nameRect.offsetMin = new Vector2(64f, 0f);
            nameRect.offsetMax = new Vector2(-40f, 0f);

            keyLabel = OverlayCanvas.CreateText(panel, "Key", 22, TextAnchor.MiddleCenter);
            RectTransform keyRect = keyLabel.rectTransform;
            keyRect.anchorMin = new Vector2(1f, 0.5f);
            keyRect.anchorMax = new Vector2(1f, 0.5f);
            keyRect.pivot = new Vector2(1f, 0.5f);
            keyRect.anchoredPosition = new Vector2(-8f, 0f);
            keyRect.sizeDelta = new Vector2(28f, 48f);

            root = panelObject;
        }
    }
}
