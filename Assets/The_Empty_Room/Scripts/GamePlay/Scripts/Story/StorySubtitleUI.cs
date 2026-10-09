using System.Collections;
using TER.Interaction;
using TER.Player.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Story
{
    public class StorySubtitleUI : MonoBehaviour
    {
        [Header("Custom UI")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text tmpLabel;
        [SerializeField] private Text uiLabel;

        [Header("Fallback")]
        [SerializeField] private bool createDefaultIfUnassigned = true;

        [Header("Notice")]
        [SerializeField] private float noticeDuration = 2.2f;

        private PlayerInputReader inputReader;
        private AudioSource voiceSource;
        private AudioSource playbackSource;
        private Coroutine playRoutine;
        private bool sequencePlaying;
        private bool advanceRequested;

        public bool IsSequencePlaying => sequencePlaying;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            voiceSource = gameObject.GetComponent<AudioSource>();
            if (voiceSource == null)
                voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;

            if (!HasAssignedLabel() && createDefaultIfUnassigned)
                CreateDefault();

            SetVisible(false);
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnCancelPressed += HandleCancel;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnCancelPressed -= HandleCancel;
        }

        public bool TryAdvance()
        {
            if (!sequencePlaying)
                return false;

            advanceRequested = true;
            return true;
        }

        public void ShowNotice(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            StopPlayback();
            playRoutine = StartCoroutine(NoticeRoutine(text.Trim()));
        }

        public void Play(SubtitleSequenceDefinition sequence, AudioSource speaker = null)
        {
            if (sequence == null || sequence.lines == null || sequence.lines.Length == 0)
                return;

            StopPlayback();
            playbackSource = speaker != null ? speaker : voiceSource;
            playRoutine = StartCoroutine(PlayRoutine(sequence));
        }

        public void Stop()
        {
            StopPlayback();
            SetVisible(false);
        }

        private void HandleCancel()
        {
            if (sequencePlaying)
                TryAdvance();
        }

        private IEnumerator PlayRoutine(SubtitleSequenceDefinition sequence)
        {
            sequencePlaying = true;

            for (int i = 0; i < sequence.lines.Length; i++)
            {
                SubtitleLine line = sequence.lines[i];
                bool hasText = line != null && !string.IsNullOrWhiteSpace(line.text);
                bool hasVoice = line != null && line.voice != null;
                if (!hasText && !hasVoice)
                    continue;

                if (hasText)
                {
                    float cps = line.charsPerSecond > 0.01f
                        ? line.charsPerSecond
                        : sequence.defaultCharsPerSecond;

                    yield return TypeLine(line.text.Trim(), line.voice, cps);

                    if (!advanceRequested)
                    {
                        float hold = line.holdAfter > 0f ? line.holdAfter : 0.35f;
                        float elapsed = 0f;
                        while (elapsed < hold && !advanceRequested)
                        {
                            elapsed += Time.deltaTime;
                            yield return null;
                        }
                    }
                }
                else
                {
                    advanceRequested = false;
                    SetVisible(false);
                    PlayVoice(line.voice);
                }

                if (sequence.waitForVoice && hasVoice && !advanceRequested)
                {
                    while (playbackSource != null && playbackSource.isPlaying && !advanceRequested)
                        yield return null;
                }
            }

            sequencePlaying = false;
            playRoutine = null;
            StopVoice();
            SetVisible(false);
        }

        private IEnumerator NoticeRoutine(string text)
        {
            sequencePlaying = false;
            SetText(text);
            SetVisible(true);

            float elapsed = 0f;
            while (elapsed < noticeDuration)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            playRoutine = null;
            SetVisible(false);
        }

        private IEnumerator TypeLine(string text, AudioClip voice, float charsPerSecond)
        {
            advanceRequested = false;
            SetVisible(true);

            PlayVoice(voice);

            float delay = 1f / Mathf.Max(8f, charsPerSecond);
            int length = text.Length;

            for (int i = 1; i <= length; i++)
            {
                if (advanceRequested)
                {
                    SetText(text);
                    yield break;
                }

                SetText(text.Substring(0, i));
                yield return new WaitForSeconds(delay);
            }

            SetText(text);
        }

        private void PlayVoice(AudioClip voice)
        {
            if (playbackSource == null)
                playbackSource = voiceSource;

            if (playbackSource == null)
                return;

            playbackSource.Stop();
            if (voice == null)
                return;

            playbackSource.clip = voice;
            playbackSource.loop = false;
            playbackSource.Play();
        }

        private void StopVoice()
        {
            if (playbackSource != null)
                playbackSource.Stop();

            if (voiceSource != null && voiceSource != playbackSource)
                voiceSource.Stop();
        }

        private void StopPlayback()
        {
            if (playRoutine != null)
            {
                StopCoroutine(playRoutine);
                playRoutine = null;
            }

            sequencePlaying = false;
            advanceRequested = false;
            StopVoice();
        }

        private bool HasAssignedLabel()
        {
            return tmpLabel != null || uiLabel != null;
        }

        private void SetText(string text)
        {
            if (tmpLabel != null)
                tmpLabel.text = text;

            if (uiLabel != null)
                uiLabel.text = text;
        }

        private void SetVisible(bool visible)
        {
            if (panelRoot != null)
                panelRoot.SetActive(visible);
        }

        private void CreateDefault()
        {
            Canvas canvas = OverlayCanvas.Create("StorySubtitleCanvas", 60);
            canvas.transform.SetParent(transform, false);
            panelRoot = canvas.gameObject;

            Image bar = CreatePanel(canvas.transform, new Color(0f, 0f, 0f, 0.45f));
            RectTransform barRect = bar.rectTransform;
            barRect.anchorMin = new Vector2(0.08f, 0.03f);
            barRect.anchorMax = new Vector2(0.92f, 0.14f);
            barRect.offsetMin = Vector2.zero;
            barRect.offsetMax = Vector2.zero;

            uiLabel = OverlayCanvas.CreateText(bar.transform, "Subtitle", 22, TextAnchor.MiddleCenter);
            uiLabel.color = new Color(0.95f, 0.95f, 0.9f);
            RectTransform labelRect = uiLabel.rectTransform;
            labelRect.anchorMin = new Vector2(0.04f, 0.1f);
            labelRect.anchorMax = new Vector2(0.96f, 0.9f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
        }

        private static Image CreatePanel(Transform parent, Color color)
        {
            GameObject go = new GameObject("Bar");
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }
    }
}
