using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.NPC
{
    public class NPCDialogueUI : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text dialogueText;
        [SerializeField] private GameObject optionsRoot;
        [SerializeField] private Button happyButton;
        [SerializeField] private Button sadButton;
        [SerializeField] private Button angryButton;
        [SerializeField] private Button exitButton;
        [SerializeField, Min(1f)] private float charactersPerSecond = 35f;

        public event Action<int> EmotionSelected;
        public event Action ExitRequested;
        public event Action Closed;

        public bool IsOpen { get; private set; }

        private bool ready;
        private Coroutine typing;

        public bool IsConfigured =>
            panel != null && panel != gameObject &&
            nameText != null && dialogueText != null &&
            optionsRoot != null &&
            happyButton != null && sadButton != null &&
            angryButton != null && exitButton != null;

        private void Awake()
        {
            if (!IsConfigured)
            {
                Debug.LogError("NPCDialogueUI: Chưa gán đủ các ô UI.", this);
                return;
            }

            happyButton.onClick.AddListener(ChooseHappy);
            sadButton.onClick.AddListener(ChooseSad);
            angryButton.onClick.AddListener(ChooseAngry);
            exitButton.onClick.AddListener(RequestExit);

            panel.SetActive(false);
        }

        public bool Open(string speaker, string line)
        {
            if (!isActiveAndEnabled || !IsConfigured || IsOpen)
                return false;

            IsOpen = true;
            panel.SetActive(true);
            nameText.text = speaker;
            ShowLine(line);
            return true;
        }

        public void ShowLine(string line)
        {
            if (!IsOpen)
                return;

            if (typing != null)
                StopCoroutine(typing);

            ready = false;
            optionsRoot.SetActive(false);

            dialogueText.text = line ?? string.Empty;
            dialogueText.maxVisibleCharacters = 0;
            dialogueText.ForceMeshUpdate();

            typing = StartCoroutine(RevealLine());
        }

        private IEnumerator RevealLine()
        {
            int count = dialogueText.textInfo.characterCount;
            float visible = 0f;

            while (visible < count)
            {
                visible += charactersPerSecond * Time.unscaledDeltaTime;
                dialogueText.maxVisibleCharacters =
                    Mathf.Min(count, Mathf.FloorToInt(visible));
                yield return null;
            }

            dialogueText.maxVisibleCharacters = count;
            ready = true;
            optionsRoot.SetActive(true);
            typing = null;
        }

        private void ChooseHappy() => ChooseEmotion(0);
        private void ChooseSad() => ChooseEmotion(1);
        private void ChooseAngry() => ChooseEmotion(2);

        private void ChooseEmotion(int index)
        {
            if (!IsOpen || !ready)
                return;

            ready = false;
            optionsRoot.SetActive(false);
            EmotionSelected?.Invoke(index);
        }

        private void RequestExit()
        {
            if (IsOpen && ready)
                ExitRequested?.Invoke();
        }

        public void Close()
        {
            bool wasOpen = IsOpen;
            IsOpen = false;
            ready = false;

            if (typing != null)
            {
                StopCoroutine(typing);
                typing = null;
            }

            if (optionsRoot != null)
                optionsRoot.SetActive(false);

            if (panel != null && panel != gameObject)
                panel.SetActive(false);

            if (wasOpen)
                Closed?.Invoke();
        }

        private void Update()
        {
            // Đóng an toàn nếu panel bị script khác tắt.
            if (IsOpen && !panel.activeInHierarchy)
                Close();
        }

        private void OnDisable()
        {
            Close();
        }

        private void OnDestroy()
        {
            if (happyButton != null)
                happyButton.onClick.RemoveListener(ChooseHappy);
            if (sadButton != null)
                sadButton.onClick.RemoveListener(ChooseSad);
            if (angryButton != null)
                angryButton.onClick.RemoveListener(ChooseAngry);
            if (exitButton != null)
                exitButton.onClick.RemoveListener(RequestExit);
        }
    }
}