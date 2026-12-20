using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using TER.Player.Input;
using TER.UI.Effects;

namespace TER.UI.Guide
{
    /// <summary>
    /// Controls the Level Intro and Guide HUD.
    /// Designed to sit in the same group with an empty Trigger Collider in the scene:
    /// - Operates purely on Physics events (OnTriggerEnter) and Action callbacks with 0 Update() overhead.
    /// - When triggered by Player: activates the Canvas and runs sequential animations & SFX.
    /// - Listens for Tab press from the colliding Player to close and deactivate the Canvas.
    /// </summary>
    public class GuideHUD : MonoBehaviour
    {
        [Header("Canvas & Root Container")]
        [Tooltip("The Canvas component of the Guide UI (turned on when triggered, turned off when closed)")]
        [SerializeField] private Canvas guideCanvas;
        [Tooltip("Root GameObject of the UI (optional, fallback if guideCanvas is not set)")]
        [SerializeField] private GameObject rootContainer;
        [Tooltip("CanvasGroup of the root panel for fade in/out transitions")]
        [SerializeField] private CanvasGroup mainCanvasGroup;

        [Header("Level Information")]
        [Tooltip("Prefix for the level, e.g. 'Level ' or 'Tầng '")]
        [SerializeField] private string levelPrefix = "Level ";
        [Tooltip("Target floor/level number, e.g. 29 for 'Level 029'")]
        [SerializeField] private int levelNumber = 29;
        [Tooltip("Number of digits formatted with leading zeroes, e.g. 3 for '029'")]
        [SerializeField] private int digitCount = 3;

        [Header("Level Display Elements")]
        [Tooltip("Text displaying the level, e.g., 'Level 029'")]
        [SerializeField] private TMP_Text levelText;
        [Tooltip("Optional CanvasGroup for just the level text")]
        [SerializeField] private CanvasGroup levelCanvasGroup;

        [Header("Guide Information Settings")]
        [Tooltip("Title of the guide/rules popup")]
        [SerializeField] private string guideTitle = "HƯỚNG DẪN";
        [Tooltip("Detailed rules or instructions displayed in the panel")]
        [TextArea(3, 8)]
        [SerializeField] private string guideContent = "Nội dung luật chơi và hướng dẫn nhiệm vụ của tầng...";

        [Header("Guide Information Elements")]
        [Tooltip("Panel containing the gameplay guide and rules")]
        [SerializeField] private GameObject guideInfoPanel;
        [Tooltip("CanvasGroup for fading in the guide info panel")]
        [SerializeField] private CanvasGroup guideInfoCanvasGroup;
        [Tooltip("Text for guide title (optional)")]
        [SerializeField] private TMP_Text guideTitleText;
        [Tooltip("Text for guide content/rules (optional)")]
        [SerializeField] private TMP_Text guideContentText;
        [Tooltip("Hint text showing '[TAB] Đóng' (optional)")]
        [SerializeField] private GameObject tabHintObject;

        [Header("Trigger Behavior")]
        [Tooltip("If true, automatically handles OnTriggerEnter on this GameObject")]
        [SerializeField] private bool enableBuiltInTrigger = true;
        [Tooltip("If true, activates only once and then disables the trigger collider")]
        [SerializeField] private bool triggerOnce = true;
        [Tooltip("Tag used to identify the Player")]
        [SerializeField] private string playerTag = "Player";

        [Header("Audio Feedback")]
        [SerializeField] private AudioSource audioSource;
        [Tooltip("SFX played when the Level indicator starts appearing")]
        [SerializeField] private AudioClip levelRevealAudio;
        [Tooltip("SFX played on each number roll/tick")]
        [SerializeField] private AudioClip numberTickAudio;
        [Tooltip("SFX played when the Guide rules panel pops up")]
        [SerializeField] private AudioClip guidePanelShowAudio;
        [Tooltip("SFX played when the user closes the HUD with TAB")]
        [SerializeField] private AudioClip closeAudio;

        [Header("Animation Timings")]
        [SerializeField] private float levelFadeInDuration = 0.6f;
        [SerializeField] private float numberRollDuration = 1.2f;
        [SerializeField] private float delayBeforeGuidePanel = 0.4f;
        [SerializeField] private float guidePanelFadeDuration = 0.5f;
        [SerializeField] private float closeFadeDuration = 0.3f;

        // Runtime state
        private PlayerInputReader boundInputReader;
        private Coroutine activeSequenceCoroutine;
        private bool isGuideOpen = false;
        private bool isClosing = false;
        private bool hasTriggered = false;

        // Tracks the scene handle of a minigame-return reload so dynamically spawned triggers are also suppressed.
        private static int suppressedSceneHandle = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            suppressedSceneHandle = -1;
        }

        internal static bool ShouldSuppressForMinigameReturn(GameObject target)
        {
            int sceneHandle = target != null ? target.scene.handle : SceneManager.GetActiveScene().handle;
            if (suppressedSceneHandle == sceneHandle)
                return true;

            bool returning = PlayerPrefs.GetInt("IsReturningFromMinigame", 0) == 1
                || TER.SaveSystem.SaveAccountScope.GetInt("LiveOrDieWin", 0) == 1
                || PlayerPrefs.GetInt("Sinkhole_Cleared", 0) == 1;

            if (returning)
            {
                suppressedSceneHandle = sceneHandle;
                return true;
            }

            return false;
        }

        private void Awake()
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
            }

            // Auto-locate guideCanvas if not assigned
            if (guideCanvas == null)
            {
                guideCanvas = GetComponentInChildren<Canvas>(true);
            }

            // Ensure Canvas / Root starts inactive
            SetCanvasActive(false);

            // Suppress one-time level guide triggers when returning to a scene from the LiveOrDie minigame.
            if (triggerOnce && ShouldSuppressForMinigameReturn(gameObject))
            {
                hasTriggered = true;
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
            }
        }

        private void OnDisable()
        {
            UnbindInput();
        }

        /// <summary>
        /// Built-in physics trigger detection: activates the Guide HUD when Player steps into collider.
        /// </summary>
        private void OnTriggerEnter(Collider other)
        {
            if (!enableBuiltInTrigger) return;
            if (hasTriggered && triggerOnce) return;
            if (triggerOnce && ShouldSuppressForMinigameReturn(gameObject))
            {
                hasTriggered = true;
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
                return;
            }
            if (!other.CompareTag(playerTag)) return;

            hasTriggered = true;

            // Locate PlayerInputReader from the colliding Player
            PlayerInputReader inputReader = other.GetComponent<PlayerInputReader>();
            if (inputReader == null)
            {
                inputReader = other.GetComponentInParent<PlayerInputReader>();
            }

            // Launch the Guide sequence
            ShowGuide(levelPrefix, levelNumber, digitCount, guideTitle, guideContent, inputReader);
        }

        /// <summary>
        /// Displays the Level indicator and Guide panel with sequential animations and SFX.
        /// </summary>
        public void ShowGuide(
            string prefix,
            int number,
            int digits,
            string title,
            string content,
            PlayerInputReader inputReader)
        {
            if (isGuideOpen || isClosing) return;

            if (activeSequenceCoroutine != null)
            {
                StopCoroutine(activeSequenceCoroutine);
            }

            activeSequenceCoroutine = StartCoroutine(GuideSequenceRoutine(prefix, number, digits, title, content, inputReader));
        }

        private IEnumerator GuideSequenceRoutine(
            string prefix,
            int number,
            int digits,
            string title,
            string content,
            PlayerInputReader inputReader)
        {
            isGuideOpen = true;
            isClosing = false;

            // Bind player input for closing via Tab
            BindInput(inputReader);

            // 1. Activate Canvas & reset alphas
            SetCanvasActive(true);

            if (mainCanvasGroup != null)
            {
                mainCanvasGroup.alpha = 1f;
                mainCanvasGroup.blocksRaycasts = true;
            }

            if (guideInfoPanel != null) guideInfoPanel.SetActive(false);
            if (guideInfoCanvasGroup != null) guideInfoCanvasGroup.alpha = 0f;
            if (tabHintObject != null) tabHintObject.SetActive(false);

            if (guideTitleText != null && !string.IsNullOrEmpty(title))
            {
                guideTitleText.text = title;
            }
            if (guideContentText != null && !string.IsNullOrEmpty(content))
            {
                guideContentText.text = content;
            }

            // 2. Phase 1: Level reveal
            PlayAudio(levelRevealAudio);
            if (levelText != null)
            {
                levelText.text = prefix + new string('0', digits);
            }

            if (levelCanvasGroup != null)
            {
                yield return UITextEffects.FadeCanvasGroup(levelCanvasGroup, 0f, 1f, levelFadeInDuration);
            }
            else if (levelText != null)
            {
                yield return UITextEffects.FadeText(levelText, 0f, 1f, levelFadeInDuration);
            }

            // 3. Phase 2: Number roll/scramble effect with tick audio
            if (levelText != null)
            {
                yield return UITextEffects.RollNumber(
                    levelText,
                    prefix,
                    number,
                    digits,
                    numberRollDuration,
                    tickInterval: 0.05f,
                    onTick: () => PlayAudio(numberTickAudio));
            }

            // 4. Brief delay before showing the guide panel
            if (delayBeforeGuidePanel > 0f)
            {
                yield return new WaitForSeconds(delayBeforeGuidePanel);
            }

            // 5. Phase 3: Guide Panel reveal
            if (guideInfoPanel != null)
            {
                guideInfoPanel.SetActive(true);
            }
            PlayAudio(guidePanelShowAudio);

            if (tabHintObject != null)
            {
                tabHintObject.SetActive(true);
            }

            if (guideInfoCanvasGroup != null)
            {
                yield return UITextEffects.FadeCanvasGroup(guideInfoCanvasGroup, 0f, 1f, guidePanelFadeDuration);
            }

            activeSequenceCoroutine = null;
        }

        /// <summary>
        /// Closes the Guide UI smoothly when Tab is pressed.
        /// </summary>
        public void CloseGuide()
        {
            if (!isGuideOpen || isClosing) return;

            if (activeSequenceCoroutine != null)
            {
                StopCoroutine(activeSequenceCoroutine);
                activeSequenceCoroutine = null;
            }

            StartCoroutine(CloseRoutine());
        }

        private IEnumerator CloseRoutine()
        {
            isClosing = true;
            UnbindInput();

            PlayAudio(closeAudio);

            // Fade out
            if (mainCanvasGroup != null)
            {
                yield return UITextEffects.FadeCanvasGroup(mainCanvasGroup, mainCanvasGroup.alpha, 0f, closeFadeDuration);
                mainCanvasGroup.blocksRaycasts = false;
            }

            // Deactivate Canvas / Root container
            SetCanvasActive(false);

            // If single-use trigger, disable the collider
            if (triggerOnce)
            {
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
            }

            isGuideOpen = false;
            isClosing = false;
        }

        private void SetCanvasActive(bool active)
        {
            if (guideCanvas != null)
            {
                guideCanvas.gameObject.SetActive(active);
            }
            else if (rootContainer != null)
            {
                rootContainer.SetActive(active);
            }
        }

        private void BindInput(PlayerInputReader inputReader)
        {
            UnbindInput();

            boundInputReader = inputReader;
            if (boundInputReader != null)
            {
                boundInputReader.OnTabPressed += HandleTabPressed;
            }
        }

        private void UnbindInput()
        {
            if (boundInputReader != null)
            {
                boundInputReader.OnTabPressed -= HandleTabPressed;
                boundInputReader = null;
            }
        }

        private void HandleTabPressed()
        {
            CloseGuide();
        }

        private void PlayAudio(AudioClip clip)
        {
            if (clip != null && audioSource != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }
    }
}
