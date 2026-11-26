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
        private bool sequenceActive;
        private bool advanceRequested;

        public bool IsSequencePlaying => sequenceActive && playRoutine != null;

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

            Stop();
        }

        public bool TryAdvance()
        {
            if (!sequenceActive || playRoutine == null)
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
            TryAdvance();
        }

        private IEnumerator PlayRoutine(SubtitleSequenceDefinition sequence)
        {
            sequenceActive = true;
            yield return null;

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

                    SetVisible(false);
                }
                else
                {
                    advanceRequested = false;
                    SetVisible(false);
                    PlayVoice(line.voice);
                }

                if (sequence.waitForVoice && hasVoice && !advanceRequested)
                    yield return WaitForVoice(line.voice);
            }

            EndSequence();
        }

        private IEnumerator NoticeRoutine(string text)
        {
            sequenceActive = false;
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
            float elapsed = 0f;
            int shown = 0;

            while (shown < length)
            {
                if (advanceRequested)
                {
                    SetText(text);
                    yield break;
                }

                int next = Mathf.Clamp(Mathf.FloorToInt(elapsed / delay) + 1, 0, length);
                if (next > shown)
                {
                    shown = next;
                    SetText(text.Substring(0, shown));
                }

                if (shown >= length)
                    break;

                yield return null;
                elapsed += Time.deltaTime;
            }

            SetText(text);
        }

        private IEnumerator WaitForVoice(AudioClip voice)
        {
            if (voice == null)
                yield break;

            float limit = Mathf.Max(0f, voice.length);
            float elapsed = 0f;
            while (elapsed < limit && !advanceRequested)
            {
                if (playbackSource == null || !playbackSource.isPlaying)
                    yield break;

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private void EndSequence()
        {
            sequenceActive = false;
            advanceRequested = false;
            StopVoice();
            SetVisible(false);
            playRoutine = null;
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
            bool active = playRoutine != null;
            if (playRoutine != null)
            {
                StopCoroutine(playRoutine);
                playRoutine = null;
            }

            sequenceActive = false;
            advanceRequested = false;
            if (active)
                StopVoice();

            SetVisible(false);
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
