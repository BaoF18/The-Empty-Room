using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Player.Character
{
    /// <summary>
    /// Single vertical selector card inside CanvasChar/PanelRight/ScrollChar/CharSelect.
    /// Built directly on top of the existing Char box template (100x137.85) to preserve layout.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharSelectSlotItem : MonoBehaviour
    {
        private static readonly Color IdleFrameColor = new Color(0.06f, 0.06f, 0.06f, 1f);
        private static readonly Color SelectedFrameColor = Color.white;
        private static readonly Color OwnedPortraitTint = Color.white;
        private static readonly Color LockedPortraitTint = new Color(0.45f, 0.45f, 0.45f, 1f);
        private static readonly Color EquippedBadgeBg = Color.white;
        private static readonly Color EquippedBadgeText = Color.black;
        private static readonly Color LockedBadgeBg = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Color LockedBadgeText = new Color(0.82f, 0.82f, 0.82f, 1f);

        private string _characterId;
        private Action<string> _onClicked;

        private Button _button;
        private Image _frameImage;
        private RawImage _portraitImage;
        private Image _selectionIndicator;
        private Image _badgeBackground;
        private TMP_Text _badgeLabel;
        private TMP_Text _nameLabel;
        private bool _visualsInitialized;

        public string CharacterId => _characterId;

        /// <summary>
        /// Initializes card chrome on top of the cloned Char template and binds click callback.
        /// </summary>
        public void Setup(
            string characterId,
            string displayName,
            Texture portraitTexture,
            bool isOwned,
            bool isEquipped,
            bool isSelected,
            TMP_FontAsset fontAsset,
            Action<string> onClicked)
        {
            _characterId = characterId;
            _onClicked = onClicked;

            EnsureVisualHierarchy(fontAsset);
            BindButton();

            if (_nameLabel != null)
            {
                _nameLabel.text = FormatCardName(displayName);
            }

            SetPortrait(portraitTexture);
            SetState(isOwned, isEquipped, isSelected);
        }

        public void SetPortrait(Texture portraitTexture)
        {
            if (_portraitImage == null)
            {
                return;
            }

            _portraitImage.texture = portraitTexture;
            _portraitImage.enabled = portraitTexture != null;
        }

        public void SetState(bool isOwned, bool isEquipped, bool isSelected)
        {
            if (_frameImage != null)
            {
                _frameImage.color = isSelected ? SelectedFrameColor : IdleFrameColor;
            }

            if (_selectionIndicator != null)
            {
                _selectionIndicator.enabled = isSelected;
            }

            if (_portraitImage != null)
            {
                _portraitImage.color = isOwned ? OwnedPortraitTint : LockedPortraitTint;
            }

            if (_badgeBackground != null && _badgeLabel != null)
            {
                if (isEquipped)
                {
                    _badgeBackground.gameObject.SetActive(true);
                    _badgeBackground.color = EquippedBadgeBg;
                    _badgeLabel.color = EquippedBadgeText;
                    _badgeLabel.text = "DÙNG";
                }
                else if (!isOwned)
                {
                    _badgeBackground.gameObject.SetActive(true);
                    _badgeBackground.color = LockedBadgeBg;
                    _badgeLabel.color = LockedBadgeText;
                    _badgeLabel.text = "KHÓA";
                }
                else
                {
                    _badgeBackground.gameObject.SetActive(false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleClick);
            }
        }

        private void BindButton()
        {
            if (_button == null)
            {
                _button = GetComponent<Button>();
                if (_button == null)
                {
                    _button = gameObject.AddComponent<Button>();
                }
            }

            _button.transition = Selectable.Transition.None;
            _button.onClick.RemoveListener(HandleClick);
            _button.onClick.AddListener(HandleClick);
        }

        private void HandleClick()
        {
            _onClicked?.Invoke(_characterId);
        }

        private void EnsureVisualHierarchy(TMP_FontAsset fontAsset)
        {
            if (_visualsInitialized)
            {
                return;
            }

            _visualsInitialized = true;

            _frameImage = GetComponent<Image>();
            if (_frameImage == null)
            {
                _frameImage = gameObject.AddComponent<Image>();
            }
            _frameImage.color = IdleFrameColor;
            _frameImage.raycastTarget = true;

            // Inner dark background + portrait frame (4px inset reveals crisp white selection border).
            GameObject innerBgObj = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerBgObj.transform.SetParent(transform, false);
            RectTransform innerRect = innerBgObj.GetComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(4f, 4f);
            innerRect.offsetMax = new Vector2(-4f, -4f);
            Image innerImg = innerBgObj.GetComponent<Image>();
            innerImg.color = new Color(0.08f, 0.08f, 0.08f, 1f);
            innerImg.raycastTarget = false;

            // Portrait RawImage inside inner frame.
            GameObject portraitObj = new GameObject("Portrait", typeof(RectTransform), typeof(RawImage));
            portraitObj.transform.SetParent(innerBgObj.transform, false);
            RectTransform portraitRect = portraitObj.GetComponent<RectTransform>();
            portraitRect.anchorMin = Vector2.zero;
            portraitRect.anchorMax = Vector2.one;
            portraitRect.offsetMin = Vector2.zero;
            portraitRect.offsetMax = Vector2.zero;
            _portraitImage = portraitObj.GetComponent<RawImage>();
            _portraitImage.raycastTarget = false;
            _portraitImage.enabled = false;

            // Bottom dark strip for character short name.
            GameObject nameBgObj = new GameObject("NameBar", typeof(RectTransform), typeof(Image));
            nameBgObj.transform.SetParent(innerBgObj.transform, false);
            RectTransform nameBgRect = nameBgObj.GetComponent<RectTransform>();
            nameBgRect.anchorMin = new Vector2(0f, 0f);
            nameBgRect.anchorMax = new Vector2(1f, 0.24f);
            nameBgRect.offsetMin = Vector2.zero;
            nameBgRect.offsetMax = Vector2.zero;
            Image nameBgImg = nameBgObj.GetComponent<Image>();
            nameBgImg.color = new Color(0f, 0f, 0f, 0.82f);
            nameBgImg.raycastTarget = false;

            GameObject nameTxtObj = new GameObject("NameText", typeof(RectTransform), typeof(TextMeshProUGUI));
            nameTxtObj.transform.SetParent(nameBgObj.transform, false);
            RectTransform nameTxtRect = nameTxtObj.GetComponent<RectTransform>();
            nameTxtRect.anchorMin = Vector2.zero;
            nameTxtRect.anchorMax = Vector2.one;
            nameTxtRect.offsetMin = new Vector2(3f, 1f);
            nameTxtRect.offsetMax = new Vector2(-3f, -1f);
            _nameLabel = nameTxtObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) _nameLabel.font = fontAsset;
            _nameLabel.fontSize = 14f;
            _nameLabel.enableAutoSizing = true;
            _nameLabel.fontSizeMin = 9f;
            _nameLabel.fontSizeMax = 15f;
            _nameLabel.alignment = TextAlignmentOptions.Center;
            _nameLabel.color = Color.white;
            _nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _nameLabel.overflowMode = TextOverflowModes.Ellipsis;
            _nameLabel.raycastTarget = false;

            // Top-right monochrome badge for Equipped / Locked state.
            GameObject badgeObj = new GameObject("StatusBadge", typeof(RectTransform), typeof(Image));
            badgeObj.transform.SetParent(innerBgObj.transform, false);
            RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.28f, 0.80f);
            badgeRect.anchorMax = new Vector2(1f, 1f);
            badgeRect.offsetMin = new Vector2(0f, 2f);
            badgeRect.offsetMax = new Vector2(-2f, -2f);
            _badgeBackground = badgeObj.GetComponent<Image>();
            _badgeBackground.raycastTarget = false;

            GameObject badgeTxtObj = new GameObject("BadgeText", typeof(RectTransform), typeof(TextMeshProUGUI));
            badgeTxtObj.transform.SetParent(badgeObj.transform, false);
            RectTransform badgeTxtRect = badgeTxtObj.GetComponent<RectTransform>();
            badgeTxtRect.anchorMin = Vector2.zero;
            badgeTxtRect.anchorMax = Vector2.one;
            badgeTxtRect.offsetMin = new Vector2(2f, 0f);
            badgeTxtRect.offsetMax = new Vector2(-2f, 0f);
            _badgeLabel = badgeTxtObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) _badgeLabel.font = fontAsset;
            _badgeLabel.fontSize = 11f;
            _badgeLabel.enableAutoSizing = true;
            _badgeLabel.fontSizeMin = 8f;
            _badgeLabel.fontSizeMax = 12f;
            _badgeLabel.alignment = TextAlignmentOptions.Center;
            _badgeLabel.fontStyle = FontStyles.Bold;
            _badgeLabel.raycastTarget = false;

            // Crisp left accent bar indicating the currently viewed character.
            GameObject indicatorObj = new GameObject("SelectedIndicator", typeof(RectTransform), typeof(Image));
            indicatorObj.transform.SetParent(transform, false);
            RectTransform indRect = indicatorObj.GetComponent<RectTransform>();
            indRect.anchorMin = new Vector2(0f, 0f);
            indRect.anchorMax = new Vector2(0f, 1f);
            indRect.pivot = new Vector2(0f, 0.5f);
            indRect.sizeDelta = new Vector2(5f, 0f);
            indRect.anchoredPosition = Vector2.zero;
            _selectionIndicator = indicatorObj.GetComponent<Image>();
            _selectionIndicator.color = Color.white;
            _selectionIndicator.raycastTarget = false;
            _selectionIndicator.enabled = false;
        }

        private static string FormatCardName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "UNKNOWN";
            }

            return displayName.Trim().ToUpperInvariant();
        }
    }
}

