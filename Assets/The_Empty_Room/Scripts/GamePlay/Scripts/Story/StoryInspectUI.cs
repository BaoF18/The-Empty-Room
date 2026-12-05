using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Story
{
    public class StoryInspectUI : MonoBehaviour
    {
        [Header("Custom UI")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text tmpTitle;
        [SerializeField] private TMP_Text tmpBody;
        [SerializeField] private Text uiTitle;
        [SerializeField] private Text uiBody;

        [Header("Fallback")]
        [SerializeField] private bool createDefaultIfUnassigned = true;

        private PlayerInputReader inputReader;
        private AudioSource voiceSource;
        private int openedFrame = -1;
        private bool isOpen;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            voiceSource = gameObject.GetComponent<AudioSource>();
            if (voiceSource == null)
                voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            AudioManager.RegisterManagedSource(voiceSource, AudioType.Voice);

            if (!HasAssignedBody() && createDefaultIfUnassigned)
                CreateDefault();

            SetVisible(false);
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed += HandleClose;
                inputReader.OnCancelPressed += HandleClose;
            }
            PlayerInteractionLock.OnForceInterrupt += Close;
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed -= HandleClose;
                inputReader.OnCancelPressed -= HandleClose;
            }
            PlayerInteractionLock.OnForceInterrupt -= Close;
        }

        public void Open(StoryEntryDefinition entry)
        {
            if (entry == null)
                return;

            Open(entry.Title, entry.Body, entry.Voice);
        }

        public void Open(string title, string body, AudioClip voice = null)
        {
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
                return;

            SetTitle(title ?? string.Empty);
            SetBody(body ?? string.Empty);
            SetVisible(true);
            isOpen = true;
            openedFrame = Time.frameCount;
            PlayerInteractionLock.SetBusy(true);
            SetCursor(true);

            voiceSource.Stop();
            if (voice != null)
                voiceSource.PlayOneShot(voice);
        }

        public void Close()
        {
            if (!isOpen)
                return;

            voiceSource.Stop();
            SetVisible(false);
            isOpen = false;
            PlayerInteractionLock.SetBusy(false);
            SetCursor(false);
        }

        private void HandleClose()
        {
            if (!isOpen)
                return;

            if (Time.frameCount <= openedFrame)
                return;

            PlayerInteractionLock.ConsumeEscape();
            Close();
        }

        private bool HasAssignedBody()
        {
            return tmpBody != null || uiBody != null;
        }

        private void SetTitle(string text)
        {
            if (tmpTitle != null)
                tmpTitle.text = text;

            if (uiTitle != null)
                uiTitle.text = text;
        }

        private void SetBody(string text)
        {
            if (tmpBody != null)
                tmpBody.text = text;

            if (uiBody != null)
                uiBody.text = text;
        }

        private void SetVisible(bool visible)
        {
            if (panelRoot != null)
                panelRoot.SetActive(visible);
        }

        private void CreateDefault()
        {
            Canvas canvas = OverlayCanvas.Create("StoryInspectCanvas", 80);
            canvas.transform.SetParent(transform, false);
            panelRoot = canvas.gameObject;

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

            uiTitle = OverlayCanvas.CreateText(sheet.transform, "Title", 32, TextAnchor.UpperCenter);
            RectTransform titleRect = uiTitle.rectTransform;
            titleRect.anchorMin = new Vector2(0.08f, 0.78f);
            titleRect.anchorMax = new Vector2(0.92f, 0.96f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            uiBody = OverlayCanvas.CreateText(sheet.transform, "Body", 24, TextAnchor.UpperLeft);
            RectTransform bodyRect = uiBody.rectTransform;
            bodyRect.anchorMin = new Vector2(0.08f, 0.12f);
            bodyRect.anchorMax = new Vector2(0.92f, 0.74f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;

            Text hint = OverlayCanvas.CreateText(sheet.transform, "Hint", 18, TextAnchor.LowerCenter);
            hint.text = "E — Đóng";
            hint.color = new Color(0.75f, 0.75f, 0.75f);
            RectTransform hintRect = hint.rectTransform;
            hintRect.anchorMin = new Vector2(0.08f, 0.02f);
            hintRect.anchorMax = new Vector2(0.92f, 0.1f);
            hintRect.offsetMin = Vector2.zero;
            hintRect.offsetMax = Vector2.zero;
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
