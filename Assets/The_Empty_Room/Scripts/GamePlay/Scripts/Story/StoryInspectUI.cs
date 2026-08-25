using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Story
{
    public class StoryInspectUI : MonoBehaviour
    {
        private PlayerInputReader inputReader;
        private Canvas canvas;
        private Text titleText;
        private Text bodyText;
        private AudioSource voiceSource;
        private int openedFrame = -1;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;

            canvas = OverlayCanvas.Create("StoryInspectCanvas", 80);
            canvas.transform.SetParent(transform, false);
            canvas.gameObject.SetActive(false);

            Image dim = CreatePanel(canvas.transform, new Color(0f, 0f, 0f, 0.72f));
            RectTransform dimRect = dim.rectTransform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;

            Image sheet = CreatePanel(canvas.transform, new Color(0.08f, 0.08f, 0.08f, 0.96f));
            RectTransform sheetRect = sheet.rectTransform;
            sheetRect.anchorMin = new Vector2(0.18f, 0.18f);
            sheetRect.anchorMax = new Vector2(0.82f, 0.82f);
            sheetRect.offsetMin = Vector2.zero;
            sheetRect.offsetMax = Vector2.zero;

            titleText = OverlayCanvas.CreateText(sheet.transform, "Title", 32, TextAnchor.UpperCenter);
            RectTransform titleRect = titleText.rectTransform;
            titleRect.anchorMin = new Vector2(0.08f, 0.78f);
            titleRect.anchorMax = new Vector2(0.92f, 0.96f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            bodyText = OverlayCanvas.CreateText(sheet.transform, "Body", 24, TextAnchor.UpperLeft);
            RectTransform bodyRect = bodyText.rectTransform;
            bodyRect.anchorMin = new Vector2(0.08f, 0.12f);
            bodyRect.anchorMax = new Vector2(0.92f, 0.74f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;

            Text hint = OverlayCanvas.CreateText(sheet.transform, "Hint", 18, TextAnchor.LowerCenter);
            hint.text = "E / Esc — Đóng";
            hint.color = new Color(0.75f, 0.75f, 0.75f);
            RectTransform hintRect = hint.rectTransform;
            hintRect.anchorMin = new Vector2(0.08f, 0.02f);
            hintRect.anchorMax = new Vector2(0.92f, 0.1f);
            hintRect.offsetMin = Vector2.zero;
            hintRect.offsetMax = Vector2.zero;
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed += HandleClose;
                inputReader.OnCancelPressed += HandleClose;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed -= HandleClose;
                inputReader.OnCancelPressed -= HandleClose;
            }
        }

        public void Open(StoryEntryDefinition entry)
        {
            if (entry == null)
                return;

            titleText.text = entry.Title;
            bodyText.text = entry.Body;
            canvas.gameObject.SetActive(true);
            openedFrame = Time.frameCount;
            PlayerInteractionLock.SetBusy(true);
            SetCursor(true);

            voiceSource.Stop();
            if (entry.Voice != null)
                voiceSource.PlayOneShot(entry.Voice);
        }

        public void Close()
        {
            if (canvas == null || !canvas.gameObject.activeSelf)
                return;

            voiceSource.Stop();
            canvas.gameObject.SetActive(false);
            PlayerInteractionLock.SetBusy(false);
            SetCursor(false);
        }

        private void HandleClose()
        {
            if (canvas == null || !canvas.gameObject.activeSelf)
                return;

            if (Time.frameCount <= openedFrame)
                return;

            Close();
        }

        private static Image CreatePanel(Transform parent, Color color)
        {
            GameObject go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static void SetCursor(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }
    }
}
