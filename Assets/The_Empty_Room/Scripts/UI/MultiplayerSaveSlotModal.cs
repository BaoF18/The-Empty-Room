using System;
using System.Collections.Generic;
using System.Globalization;
using TER.Networking;
using TER.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Lightweight runtime modal shown only to the Multiplayer Host when clicking Save Game in Pause/Settings.
    /// Enforces the 4-slot local limit (slot_1..slot_4.ter) and prompts confirmation before overwriting an occupied slot.
    /// </summary>
    public sealed class MultiplayerSaveSlotModal : MonoBehaviour
    {
        private static MultiplayerSaveSlotModal _instance;

        private GameObject _rootPanel;
        private TMP_Text _statusText;
        private readonly Button[] _slotButtons = new Button[MultiplayerLocalSaveSystem.MaxMultiSaveSlots];
        private readonly TMP_Text[] _slotLabels = new TMP_Text[MultiplayerLocalSaveSystem.MaxMultiSaveSlots];
        private GameObject _overwriteOverlay;
        private TMP_Text _overwritePromptText;

        private Action<int, string> _onSavedCallback;
        private int _pendingOverwriteSlot = -1;

        public static bool IsOpen => _instance != null && _instance._rootPanel != null && _instance._rootPanel.activeSelf;

        public static bool TryClose()
        {
            if (!IsOpen)
            {
                return false;
            }

            _instance.Hide();
            return true;
        }

        public static void Show(Transform parentCanvasTransform, TMP_FontAsset preferredFont, Action<int, string> onSaved)
        {
            if (!MultiplayerMatchSaveCoordinator.CanHostSaveCurrentMatch())
            {
                return;
            }

            if (_instance == null)
            {
                CreateInstance(parentCanvasTransform, preferredFont);
            }

            _instance._onSavedCallback = onSaved;
            _instance.OpenAndRefresh();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private static void CreateInstance(Transform parentCanvasTransform, TMP_FontAsset preferredFont)
        {
            Transform hostParent = parentCanvasTransform;
            if (hostParent == null)
            {
                Canvas canvas = TER.Interaction.OverlayCanvas.Create("MultiplayerSaveSlotCanvas", 120);
                hostParent = canvas.transform;
            }

            TMP_FontAsset font = preferredFont != null
                ? preferredFont
                : (TMP_Settings.defaultFontAsset != null
                    ? TMP_Settings.defaultFontAsset
                    : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF"));

            var go = new GameObject("MultiplayerSaveSlotModal", typeof(RectTransform));
            go.transform.SetParent(hostParent, false);
            RectTransform rootRect = go.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            Image dimmer = go.AddComponent<Image>();
            dimmer.color = new Color(0f, 0f, 0f, 0.72f);

            var modal = go.AddComponent<MultiplayerSaveSlotModal>();
            modal._rootPanel = go;
            modal.BuildLayout(go.transform, font);
            go.SetActive(false);

            _instance = modal;
        }

        private void BuildLayout(Transform parent, TMP_FontAsset font)
        {
            GameObject card = CreatePanel(parent, "Card", new Vector2(0.24f, 0.16f), new Vector2(0.76f, 0.84f), new Color(0.08f, 0.08f, 0.09f, 0.98f));

            TMP_Text title = CreateText(card.transform, "Title", "LƯU PHÒNG MULTIPLAYER (TỐI ĐA 4 FILE)", 24, TextAlignmentOptions.Center, font);
            SetAnchors(title.rectTransform, new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.96f));
            title.fontStyle = FontStyles.Bold;

            _statusText = CreateText(card.transform, "Status", "Chọn ô để lưu phòng (toàn bộ vật phẩm của tất cả thành viên).", 16, TextAlignmentOptions.Center, font);
            SetAnchors(_statusText.rectTransform, new Vector2(0.05f, 0.77f), new Vector2(0.95f, 0.85f));
            _statusText.color = new Color(0.82f, 0.82f, 0.82f, 1f);

            float topY = 0.74f;
            float step = 0.145f;
            float height = 0.125f;

            for (int i = 0; i < MultiplayerLocalSaveSystem.MaxMultiSaveSlots; i++)
            {
                int slotIndex = i + 1;
                float yMax = topY - i * step;
                float yMin = yMax - height;

                Button btn = CreateButton(card.transform, $"SlotButton_{slotIndex}", new Vector2(0.06f, yMin), new Vector2(0.94f, yMax), new Color(0.15f, 0.15f, 0.17f, 1f), out TMP_Text label, font, 17);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(18f, 4f, 18f, 4f);
                btn.onClick.AddListener(() => OnSlotClicked(slotIndex));

                _slotButtons[i] = btn;
                _slotLabels[i] = label;
            }

            Button closeBtn = CreateButton(card.transform, "CloseButton", new Vector2(0.35f, 0.04f), new Vector2(0.65f, 0.13f), new Color(0.28f, 0.28f, 0.3f, 1f), out TMP_Text closeLabel, font, 18);
            closeLabel.text = "Đóng";
            closeBtn.onClick.AddListener(Hide);

            // Overwrite confirmation sub-overlay
            _overwriteOverlay = CreatePanel(card.transform, "OverwriteConfirm", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.86f));
            GameObject confirmCard = CreatePanel(_overwriteOverlay.transform, "ConfirmCard", new Vector2(0.12f, 0.28f), new Vector2(0.88f, 0.72f), new Color(0.11f, 0.11f, 0.13f, 1f));

            _overwritePromptText = CreateText(confirmCard.transform, "Prompt", "Ghi đè lên phòng cũ?", 20, TextAlignmentOptions.Center, font);
            SetAnchors(_overwritePromptText.rectTransform, new Vector2(0.06f, 0.42f), new Vector2(0.94f, 0.9f));

            Button cancelBtn = CreateButton(confirmCard.transform, "CancelOverwrite", new Vector2(0.1f, 0.1f), new Vector2(0.45f, 0.34f), new Color(0.65f, 0.18f, 0.18f, 1f), out TMP_Text cancelLbl, font, 18);
            cancelLbl.text = "Hủy";
            cancelBtn.onClick.AddListener(() =>
            {
                _pendingOverwriteSlot = -1;
                _overwriteOverlay.SetActive(false);
            });

            Button confirmBtn = CreateButton(confirmCard.transform, "ConfirmOverwrite", new Vector2(0.55f, 0.1f), new Vector2(0.9f, 0.34f), new Color(0.16f, 0.56f, 0.24f, 1f), out TMP_Text confirmLbl, font, 18);
            confirmLbl.text = "Ghi đè";
            confirmBtn.onClick.AddListener(ConfirmOverwrite);

            _overwriteOverlay.SetActive(false);
        }

        private void OpenAndRefresh()
        {
            _pendingOverwriteSlot = -1;
            if (_overwriteOverlay != null)
            {
                _overwriteOverlay.SetActive(false);
            }

            List<MultiplayerSaveSlotSummary> slots = MultiplayerLocalSaveSystem.GetAllSlotSummaries();
            int occupiedCount = 0;

            for (int i = 0; i < MultiplayerLocalSaveSystem.MaxMultiSaveSlots; i++)
            {
                MultiplayerSaveSlotSummary summary = slots[i];
                if (summary.Exists && summary.Data != null)
                {
                    occupiedCount++;
                    string sceneLabel = MultiplayerLocalSaveSystem.FormatSceneDisplayLabel(summary.Data.SceneName);
                    string timeLabel = FormatLocalTimestamp(summary.Data.SavedAtUtc);
                    _slotLabels[i].text =
                        $"<b>Slot {summary.SlotIndex}: {summary.Data.RoomName}</b>  —  {sceneLabel} ({summary.Data.PlayerCount} người, {summary.Data.TotalItemCount} đồ){timeLabel}";
                }
                else
                {
                    _slotLabels[i].text = $"<b>Slot {summary.SlotIndex}:</b>  <color=#8BE28B>[Trống — Bấm để lưu mới]</color>";
                }
            }

            _statusText.text = occupiedCount >= MultiplayerLocalSaveSystem.MaxMultiSaveSlots
                ? "Đã đầy 4/4 file lưu. Chọn 1 slot để ghi đè lên phòng cũ."
                : $"Đã dùng {occupiedCount}/4 slot. Chọn slot trống để lưu mới hoặc chọn slot cũ để ghi đè.";

            _rootPanel.SetActive(true);
            _rootPanel.transform.SetAsLastSibling();
        }

        private void OnSlotClicked(int slotIndex)
        {
            if (MultiplayerLocalSaveSystem.TryLoadSlot(slotIndex, out MultiplayerSaveData existing) && existing != null)
            {
                _pendingOverwriteSlot = slotIndex;
                string sceneLabel = MultiplayerLocalSaveSystem.FormatSceneDisplayLabel(existing.SceneName);
                _overwritePromptText.text = $"Bạn có chắc muốn ghi đè lên\n<b>Slot {slotIndex}: {existing.RoomName}</b> ({sceneLabel})?";
                _overwriteOverlay.SetActive(true);
                _overwriteOverlay.transform.SetAsLastSibling();
                return;
            }

            ExecuteSave(slotIndex);
        }

        private void ConfirmOverwrite()
        {
            int targetSlot = _pendingOverwriteSlot;
            _pendingOverwriteSlot = -1;
            if (_overwriteOverlay != null)
            {
                _overwriteOverlay.SetActive(false);
            }

            if (targetSlot >= 1 && targetSlot <= MultiplayerLocalSaveSystem.MaxMultiSaveSlots)
            {
                ExecuteSave(targetSlot);
            }
        }

        private void ExecuteSave(int slotIndex)
        {
            if (MultiplayerMatchSaveCoordinator.SaveCurrentMatchToSlot(slotIndex, out string msg))
            {
                _onSavedCallback?.Invoke(slotIndex, msg);
                Hide();
            }
            else if (_statusText != null)
            {
                _statusText.text = $"<color=#FF7777>{msg}</color>";
            }
        }

        public void Hide()
        {
            _pendingOverwriteSlot = -1;
            if (_overwriteOverlay != null)
            {
                _overwriteOverlay.SetActive(false);
            }

            if (_rootPanel != null)
            {
                _rootPanel.SetActive(false);
            }
        }

        private static string FormatLocalTimestamp(string utcIso)
        {
            if (string.IsNullOrWhiteSpace(utcIso))
            {
                return string.Empty;
            }

            if (DateTime.TryParse(utcIso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt))
            {
                return $" • {dt.ToLocalTime():dd/MM HH:mm}";
            }

            return string.Empty;
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            SetAnchors(go.GetComponent<RectTransform>(), anchorMin, anchorMax);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static TMP_Text CreateText(Transform parent, string name, string content, float fontSize, TextAlignmentOptions align, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.text = content;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateButton(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Color bgColor,
            out TMP_Text label,
            TMP_FontAsset font,
            float fontSize)
        {
            GameObject go = CreatePanel(parent, name, anchorMin, anchorMax, bgColor);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();

            label = CreateText(go.transform, "Label", string.Empty, fontSize, TextAlignmentOptions.Center, font);
            SetAnchors(label.rectTransform, Vector2.zero, Vector2.one);
            return btn;
        }

        private static void SetAnchors(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}

