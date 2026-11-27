using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Compact 2D Screen-Space overhead health bar widget managed via HealthBarManager's object pool.
    /// Visually differentiates Standard and Elite targets and includes a runtime default factory.
    /// </summary>
    public class OverheadHealthBarView : HealthBarViewBase
    {
        [Header("Overhead Sizing (Pixels at 1x Scale)")]
        [SerializeField] private Vector2 standardSize = new Vector2(128f, 10f);
        [SerializeField] private Vector2 eliteSize = new Vector2(168f, 12f);

        [Header("Style Tinting (Optional)")]
        [SerializeField] private Image frameImage;
        [SerializeField] private Color standardFrameColor = new Color(0.05f, 0.05f, 0.07f, 0.78f);
        [SerializeField] private Color eliteFrameColor = new Color(0.72f, 0.54f, 0.20f, 0.94f);
        [SerializeField] private Color standardFillColor = new Color(0.84f, 0.16f, 0.16f, 0.96f);
        [SerializeField] private Color eliteFillColor = new Color(0.92f, 0.28f, 0.10f, 0.98f);

        private static Sprite cachedWhiteSprite;

        public override void Bind(IHealthBarTarget target)
        {
            base.Bind(target);

            if (target == null)
                return;

            bool isElevated = target.Style == HealthBarStyle.Elite || target.Style == HealthBarStyle.Boss;

            if (cachedRectTransform != null)
            {
                cachedRectTransform.sizeDelta = isElevated ? eliteSize : standardSize;
            }

            if (frameImage != null)
            {
                frameImage.color = isElevated ? eliteFrameColor : standardFrameColor;
            }

            if (fillImage != null)
            {
                fillImage.color = isElevated ? eliteFillColor : standardFillColor;
            }
        }

        /// <summary>
        /// Places the 2D bar at the projected screen position (in raw screen pixels on a ScreenSpaceOverlay canvas).
        /// </summary>
        public void SetScreenTransform(Vector2 screenPosition, float uniformScale)
        {
            if (cachedRectTransform == null)
                return;

            cachedRectTransform.position = new Vector3(screenPosition.x, screenPosition.y, 0f);
            cachedRectTransform.localScale = new Vector3(uniformScale, uniformScale, 1f);
        }

        /// <summary>
        /// Creates a clean, Genshin-style minimal 2D health bar at runtime when no custom prefab is assigned.
        /// Includes a frame tint and optional Elite name label above the bar.
        /// </summary>
        public static OverheadHealthBarView CreateDefaultView(Transform parent)
        {
            Sprite whiteSprite = GetSharedWhiteSprite();

            GameObject root = new GameObject("OverheadHealthBar", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(OverheadHealthBarView));
            root.transform.SetParent(parent, false);

            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(128f, 10f);

            // Outer frame (dark for Standard, antique gold for Elite)
            Image frameImg = root.GetComponent<Image>();
            frameImg.sprite = whiteSprite;
            frameImg.color = new Color(0.05f, 0.05f, 0.07f, 0.78f);
            frameImg.raycastTarget = false;

            // Inner dark trough
            GameObject troughObj = new GameObject("InnerBackground", typeof(RectTransform), typeof(Image));
            troughObj.transform.SetParent(root.transform, false);
            RectTransform troughRect = troughObj.GetComponent<RectTransform>();
            troughRect.anchorMin = Vector2.zero;
            troughRect.anchorMax = Vector2.one;
            troughRect.offsetMin = new Vector2(1.5f, 1.5f);
            troughRect.offsetMax = new Vector2(-1.5f, -1.5f);

            Image troughImg = troughObj.GetComponent<Image>();
            troughImg.sprite = whiteSprite;
            troughImg.color = new Color(0.06f, 0.06f, 0.08f, 0.86f);
            troughImg.raycastTarget = false;

            // Trailing delayed damage bar (warm off-white)
            Image delayedImage = CreateFillLayer("DelayedFill", troughObj.transform, whiteSprite, new Color(0.95f, 0.88f, 0.72f, 0.92f));

            // Primary HP bar
            Image hpImage = CreateFillLayer("HealthFill", troughObj.transform, whiteSprite, new Color(0.84f, 0.16f, 0.16f, 0.96f));

            // Name label positioned just above the bar (shown automatically for Elite targets with a DisplayName)
            GameObject nameObj = new GameObject("NameText", typeof(RectTransform), typeof(TextMeshProUGUI));
            nameObj.transform.SetParent(root.transform, false);
            RectTransform nameRect = nameObj.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0.5f, 1f);
            nameRect.anchorMax = new Vector2(0.5f, 1f);
            nameRect.pivot = new Vector2(0.5f, 0f);
            nameRect.anchoredPosition = new Vector2(0f, 3f);
            nameRect.sizeDelta = new Vector2(220f, 20f);

            TextMeshProUGUI tmp = nameObj.GetComponent<TextMeshProUGUI>();
            tmp.text = string.Empty;
            tmp.fontSize = 14f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.96f, 0.86f, 0.56f, 0.98f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            nameObj.SetActive(false);

            OverheadHealthBarView view = root.GetComponent<OverheadHealthBarView>();
            view.frameImage = frameImg;
            view.fillImage = hpImage;
            view.delayedFillImage = delayedImage;
            view.nameText = tmp;
            view.canvasGroup = root.GetComponent<CanvasGroup>();
            view.CacheCoreComponents();
            view.SetAlphaImmediate(0f);

            return view;
        }

        internal static Sprite GetSharedWhiteSprite()
        {
            if (cachedWhiteSprite != null)
                return cachedWhiteSprite;

            Texture2D tex = Texture2D.whiteTexture;
            cachedWhiteSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f);
            cachedWhiteSprite.name = "HealthBar_RuntimeWhiteSprite";
            return cachedWhiteSprite;
        }

        private static Image CreateFillLayer(string name, Transform parent, Sprite sprite, Color color)
        {
            GameObject layerObj = new GameObject(name, typeof(RectTransform), typeof(Image));
            layerObj.transform.SetParent(parent, false);

            RectTransform rect = layerObj.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image img = layerObj.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
            img.raycastTarget = false;

            return img;
        }
    }
}
