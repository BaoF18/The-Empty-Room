using System;
using System.Collections;
using System.Collections.Generic;
using TER.Items;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace TER.TDKHOA.NPC
{
    public class NPCDialogueUI : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text dialogueText;
        [SerializeField] private GameObject optionsRoot;
        [FormerlySerializedAs("happyButton")]
        [SerializeField] private Button optionButtonTemplate;
        [SerializeField, HideInInspector] private Button sadButton;
        [SerializeField, HideInInspector] private Button angryButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private ItemDefinition exitItem;
        [SerializeField, Min(1f)] private float charactersPerSecond = 35f;

        public event Action<NPCDialogueChoice> ChoiceSelected;
        public event Action ExitRequested;
        public event Action Closed;
        public bool IsOpen { get; private set; }

        private readonly List<Button> optionButtons = new List<Button>();
        private readonly List<NPCDialogueChoice> displayedChoices = new List<NPCDialogueChoice>();
        private bool ready;
        private Coroutine typing;
        private AudioSource voiceSource;

        public bool IsConfigured => panel != null && panel != gameObject &&
            nameText != null && dialogueText != null && optionsRoot != null &&
            optionButtonTemplate != null && optionButtonTemplate != exitButton &&
            optionButtonTemplate.GetComponentInChildren<TMP_Text>(true) != null &&
            exitButton != null && exitButton.GetComponentInChildren<TMP_Text>(true) != null &&
            exitItem != null && !string.IsNullOrWhiteSpace(exitItem.DisplayName);

        private void Awake()
        {
            if (panel != null && panel != gameObject)
                panel.SetActive(false);
            if (optionButtonTemplate != null)
                optionButtonTemplate.gameObject.SetActive(false);
            if (sadButton != null)
                sadButton.gameObject.SetActive(false);
            if (angryButton != null)
                angryButton.gameObject.SetActive(false);
            if (exitButton != null)
                exitButton.onClick.AddListener(RequestExit);
        }

        public bool Open(string speaker, NPCDialogueNode node)
        {
            if (!isActiveAndEnabled || !IsConfigured || IsOpen || node == null || !node.IsConfigured)
                return false;

            IsOpen = true;
            panel.SetActive(true);
            nameText.text = speaker;
            if (ShowNode(node))
                return true;
            Close();
            return false;
        }

        public bool ShowNode(NPCDialogueNode node)
        {
            if (!IsOpen || !IsConfigured || node == null || !node.IsConfigured)
                return false;

            StopTypingAndVoice();
            ready = false;
            optionsRoot.SetActive(false);
            displayedChoices.Clear();
            foreach (Button button in optionButtons)
                button.gameObject.SetActive(false);

            var choices = node.Choices;
            if (choices != null)
            {
                foreach (var choice in choices)
                {
                    if (choice == null || !choice.IsAvailable)
                        continue;
                    int index = displayedChoices.Count;
                    displayedChoices.Add(choice);
                    if (index == optionButtons.Count)
                    {
                        Button button = Instantiate(optionButtonTemplate, optionsRoot.transform);
                        button.onClick = new Button.ButtonClickedEvent();
                        int buttonIndex = index;
                        button.onClick.AddListener(() => SelectChoice(buttonIndex));
                        optionButtons.Add(button);
                    }
                    Button option = optionButtons[index];
                    option.GetComponentInChildren<TMP_Text>(true).text = choice.Item.DisplayName;
                    option.interactable = true;
                    option.transform.SetAsLastSibling();
                    option.gameObject.SetActive(true);
                }
            }

            exitButton.GetComponentInChildren<TMP_Text>(true).text = exitItem.DisplayName;
            exitButton.transform.SetAsLastSibling();
            exitButton.gameObject.SetActive(true);
            exitButton.interactable = true;

            var story = node.ResponseItem.Story;
            dialogueText.text = story.Body;
            dialogueText.maxVisibleCharacters = 0;
            dialogueText.ForceMeshUpdate();
            if (story.Voice != null)
            {
                if (voiceSource == null)
                {
                    voiceSource = gameObject.AddComponent<AudioSource>();
                    voiceSource.playOnAwake = false;
                    voiceSource.spatialBlend = 0f;
                }
                voiceSource.clip = story.Voice;
                voiceSource.Play();
            }
            typing = StartCoroutine(RevealLine());
            return true;
        }

        private IEnumerator RevealLine()
        {
            int count = dialogueText.textInfo.characterCount;
            float visible = 0f;
            do
            {
                visible += Mathf.Max(1f, charactersPerSecond) * Time.unscaledDeltaTime;
                dialogueText.maxVisibleCharacters = Mathf.Min(count, Mathf.FloorToInt(visible));
                yield return null;
            } while (visible < count);

            dialogueText.maxVisibleCharacters = count;
            ready = true;
            optionsRoot.SetActive(true);
            typing = null;
        }

        private void SelectChoice(int index)
        {
            if (!IsOpen || !ready || index < 0 || index >= displayedChoices.Count)
                return;
            NPCDialogueChoice choice = displayedChoices[index];
            if (!choice.IsAvailable || ChoiceSelected == null)
                return;
            ready = false;
            optionsRoot.SetActive(false);
            ChoiceSelected.Invoke(choice);
        }

        private void RequestExit()
        {
             // if (IsOpen && ready)
            if (IsOpen)
                ExitRequested?.Invoke();
        }

        private void StopTypingAndVoice()
        {
            if (typing != null)
            {
                StopCoroutine(typing);
                typing = null;
            }
            if (voiceSource != null)
                voiceSource.Stop();
        }

        public void Close()
        {
            bool wasOpen = IsOpen;
            IsOpen = false;
            ready = false;
            StopTypingAndVoice();
            displayedChoices.Clear();
            if (optionsRoot != null)
                optionsRoot.SetActive(false);
            if (panel != null && panel != gameObject)
                panel.SetActive(false);
            if (wasOpen)
                Closed?.Invoke();
        }

        private void Update()
        {
            if (IsOpen && (panel == null || !panel.activeInHierarchy))
                Close();
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            if (exitButton != null)
                exitButton.onClick.RemoveListener(RequestExit);
            foreach (Button button in optionButtons)
                if (button != null)
                    Destroy(button.gameObject);
        }
    }
}

/* Previous fixed-emotion dialogue UI (retained for reference).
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
*/
