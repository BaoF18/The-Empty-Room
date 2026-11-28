using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Pinned top-of-screen HUD health bar for Boss targets (Genshin Impact / Souls style).
    /// Includes a runtime default factory so Boss targets display a distinct HUD bar automatically
    /// even without assigning a custom prefab in HealthBarManager.
    /// </summary>
    public class BossHealthBarView : HealthBarViewBase
    {
        protected override void ApplyDisplayName(string displayName, HealthBarStyle style)
        {
            if (nameText == null)
                return;

            string resolvedName = !string.IsNullOrEmpty(displayName)
                ? displayName
                : (boundTarget != null && boundTarget.TargetTransform != null ? boundTarget.TargetTransform.name : "BOSS");

            nameText.gameObject.SetActive(true);
            nameText.text = resolvedName;
        }

        /// <summary>
        /// Creates a pinned top-center Boss HUD bar at runtime when no custom Boss prefab is assigned.
        /// </summary>
        public static BossHealthBarView CreateDefaultView(Transform parent)
        {
            Sprite whiteSprite = OverheadHealthBarView.GetSharedWhiteSprite();

            GameObject root = new GameObject("BossHealthBar_HUD", typeof(RectTransform), typeof(CanvasGroup), typeof(BossHealthBarView));
            root.transform.SetParent(parent, false);

            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 1f);
            rootRect.anchorMax = new Vector2(0.5f, 1f);
            rootRect.pivot = new Vector2(0.5f, 1f);
            rootRect.anchoredPosition = new Vector2(0f, -38f);
            rootRect.sizeDelta = new Vector2(640f, 56f);

            // Boss title above the bar
            GameObject titleObj = new GameObject("BossNameText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleObj.transform.SetParent(root.transform, false);
            RectTransform titleRect = titleObj.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = Vector2.zero;
            titleRect.sizeDelta = new Vector2(0f, 30f);

            TextMeshProUGUI titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
            titleTmp.text = "BOSS";
            titleTmp.fontSize = 22f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.color = new Color(0.95f, 0.91f, 0.84f, 0.98f);
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
            titleTmp.overflowMode = TextOverflowModes.Overflow;
            titleTmp.raycastTarget = false;

            // Outer antique-gold/bronze frame
            GameObject frameObj = new GameObject("BarFrame", typeof(RectTransform), typeof(Image));
            frameObj.transform.SetParent(root.transform, false);
            RectTransform frameRect = frameObj.GetComponent<RectTransform>();
            frameRect.anchorMin = new Vector2(0.5f, 0f);
            frameRect.anchorMax = new Vector2(0.5f, 0f);
            frameRect.pivot = new Vector2(0.5f, 0f);
            frameRect.anchoredPosition = Vector2.zero;
            frameRect.sizeDelta = new Vector2(620f, 18f);

            Image frameImg = frameObj.GetComponent<Image>();
            frameImg.sprite = whiteSprite;
            frameImg.color = new Color(0.42f, 0.31f, 0.16f, 0.92f);
            frameImg.raycastTarget = false;

            // Dark inner trough
            GameObject bgObj = new GameObject("BarBackground", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(frameObj.transform, false);
            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = new Vector2(2f, 2f);
            bgRect.offsetMax = new Vector2(-2f, -2f);

            Image bgImg = bgObj.GetComponent<Image>();
            bgImg.sprite = whiteSprite;
            bgImg.color = new Color(0.05f, 0.04f, 0.06f, 0.92f);
            bgImg.raycastTarget = false;

            // Delayed white/gold damage trail
            Image delayedImg = CreateFilledBarLayer("DelayedFill", bgObj.transform, whiteSprite, new Color(0.96f, 0.85f, 0.58f, 0.94f));

            // Deep crimson Boss HP fill
            Image hpImg = CreateFilledBarLayer("HealthFill", bgObj.transform, whiteSprite, new Color(0.76f, 0.10f, 0.14f, 0.98f));

            BossHealthBarView view = root.GetComponent<BossHealthBarView>();
            view.fillImage = hpImg;
            view.delayedFillImage = delayedImg;
            view.nameText = titleTmp;
            view.canvasGroup = root.GetComponent<CanvasGroup>();
            view.CacheCoreComponents();
            view.SetAlphaImmediate(0f);

            return view;
        }

        private static Image CreateFilledBarLayer(string name, Transform parent, Sprite sprite, Color color)
        {
            GameObject layerObj = new GameObject(name, typeof(RectTransform), typeof(Image));
            layerObj.transform.SetParent(parent, false);

            RectTransform rect = layerObj.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(1f, 1f);
            rect.offsetMax = new Vector2(-1f, -1f);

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
