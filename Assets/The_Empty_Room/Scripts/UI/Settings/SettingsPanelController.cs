using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using TER.UI.Effects;

namespace TER.UI.Settings
{
    /// <summary>
    /// Manages settings header tabs, their detail windows, multi-page navigation,
    /// hover/selected visual effects (via UITextEffects), and UI audio (via AudioManager).
    /// </summary>
    public class SettingsPanelController : MonoBehaviour
    {
        [Serializable]
        public class HeaderTab
        {
            [Tooltip("Display label for Inspector organization only.")]
            public string tabName;

            [Tooltip("The header object whose scale animates on hover/select.")]
            public RectTransform headerTransform;

            [Tooltip("Optional. If left empty, the first TMP_Text child under headerTransform is cached in Awake.")]
            public TMP_Text headerText;

            [Tooltip("Detail windows belonging to this header. If 2 or more, page navigation buttons appear.")]
            public List<GameObject> detailWindows = new List<GameObject>();

            [NonSerialized] public Vector3 baseScale;
            [NonSerialized] public Color baseColor;
            [NonSerialized] public Coroutine scaleCoroutine;
            [NonSerialized] public Coroutine colorCoroutine;
        }

        [Header("Headers & Detail Windows")]
        [SerializeField] private List<HeaderTab> headers = new List<HeaderTab>();

        [Header("Detail Page Navigation")]
        [SerializeField] private Button nextDetailButton;
        [SerializeField] private Button prevDetailButton;

        [Header("Header Visual Effects")]
        [SerializeField] private float hoverScaleMultiplier = 1.1f;
        [SerializeField] private float selectedScaleMultiplier = 1.3f;
        [SerializeField] private float scaleDuration = 0.15f;
        [SerializeField] private float colorDuration = 0.15f;
        [SerializeField] private Color selectedTextColor = new Color(0.13f, 0.65f, 0.27f, 1f);

        [Header("Audio (AudioType.UI)")]
        [Tooltip("Drag the AudioManager object here. Falls back to AudioManager.Instance if left empty.")]
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private AudioClip headerHoverSound;
        [SerializeField] private AudioClip headerClickSound;
        [Tooltip("Optional sound for detail page next/prev buttons. Uses headerClickSound if empty.")]
        [SerializeField] private AudioClip pageSwitchSound;

        private int selectedHeaderIndex = -1;
        private int currentDetailIndex = 0;

        private void Awake()
        {
            InitializeHeaders();
            BindNavigationButtons();
            HideAllDetailWindows();
        }

        private void Start()
        {
            if (headers.Count > 0)
            {
                SelectHeader(0, playSound: false);
            }
            else
            {
                UpdateNavigationButtons();
            }
        }

        private void OnDestroy()
        {
            if (nextDetailButton != null)
            {
                nextDetailButton.onClick.RemoveListener(NextDetailPage);
            }

            if (prevDetailButton != null)
            {
                prevDetailButton.onClick.RemoveListener(PreviousDetailPage);
            }
        }

        private void InitializeHeaders()
        {
            for (int i = 0; i < headers.Count; i++)
            {
                HeaderTab tab = headers[i];
                if (tab == null || tab.headerTransform == null) continue;

                tab.baseScale = tab.headerTransform.localScale;

                if (tab.headerText == null)
                {
                    tab.headerText = tab.headerTransform.GetComponentInChildren<TMP_Text>(true);
                }

                if (tab.headerText != null)
                {
                    tab.baseColor = tab.headerText.color;
                    UITextEffects.SetTextUnderline(tab.headerText, false);
                }

                SettingsHeaderTrigger trigger = tab.headerTransform.GetComponent<SettingsHeaderTrigger>();
                if (trigger == null)
                {
                    trigger = tab.headerTransform.gameObject.AddComponent<SettingsHeaderTrigger>();
                }

                trigger.Initialize(i, OnHeaderPointerEnter, OnHeaderPointerExit, OnHeaderClick);
            }
        }

        private void BindNavigationButtons()
        {
            if (nextDetailButton != null)
            {
                nextDetailButton.onClick.AddListener(NextDetailPage);
            }

            if (prevDetailButton != null)
            {
                prevDetailButton.onClick.AddListener(PreviousDetailPage);
            }
        }

        private void OnHeaderPointerEnter(int index)
        {
            if (!IsValidHeaderIndex(index)) return;

            PlayUISound(headerHoverSound);

            // Keep selected header at its selected scale rather than shrinking to hover scale.
            if (index == selectedHeaderIndex) return;

            HeaderTab tab = headers[index];
            AnimateScale(tab, tab.baseScale * hoverScaleMultiplier);
        }

        private void OnHeaderPointerExit(int index)
        {
            if (!IsValidHeaderIndex(index)) return;

            // Selected header retains its scale, color, and underline until another header is clicked.
            if (index == selectedHeaderIndex) return;

            HeaderTab tab = headers[index];
            AnimateScale(tab, tab.baseScale);
        }

        private void OnHeaderClick(int index)
        {
            if (!IsValidHeaderIndex(index)) return;
            if (index == selectedHeaderIndex) return;

            SelectHeader(index, playSound: true);
        }

        /// <summary>
        /// Selects a header tab by index, updates header styles, and shows its first detail window.
        /// </summary>
        public void SelectHeader(int index, bool playSound = true)
        {
            if (!IsValidHeaderIndex(index)) return;

            if (IsValidHeaderIndex(selectedHeaderIndex) && selectedHeaderIndex != index)
            {
                DeselectHeader(headers[selectedHeaderIndex]);
            }

            selectedHeaderIndex = index;
            currentDetailIndex = 0;

            HeaderTab selectedTab = headers[selectedHeaderIndex];
            ApplySelectedStyle(selectedTab);
            ShowActiveDetailWindowOnly();
            UpdateNavigationButtons();

            if (playSound)
            {
                PlayUISound(headerClickSound);
            }
        }

        /// <summary>
        /// Switches to the next detail window of the currently selected header.
        /// </summary>
        public void NextDetailPage()
        {
            if (!IsValidHeaderIndex(selectedHeaderIndex)) return;

            List<GameObject> windows = headers[selectedHeaderIndex].detailWindows;
            if (windows == null || currentDetailIndex >= windows.Count - 1) return;

            currentDetailIndex++;
            ShowActiveDetailWindowOnly();
            UpdateNavigationButtons();
            PlayUISound(pageSwitchSound != null ? pageSwitchSound : headerClickSound);
        }

        /// <summary>
        /// Switches to the previous detail window of the currently selected header.
        /// </summary>
        public void PreviousDetailPage()
        {
            if (!IsValidHeaderIndex(selectedHeaderIndex)) return;

            if (currentDetailIndex <= 0) return;

            currentDetailIndex--;
            ShowActiveDetailWindowOnly();
            UpdateNavigationButtons();
            PlayUISound(pageSwitchSound != null ? pageSwitchSound : headerClickSound);
        }

        private void ApplySelectedStyle(HeaderTab tab)
        {
            if (tab == null) return;

            AnimateScale(tab, tab.baseScale * selectedScaleMultiplier);

            if (tab.headerText != null)
            {
                UITextEffects.SetTextUnderline(tab.headerText, true);
                AnimateTextColor(tab, selectedTextColor);
            }
        }

        private void DeselectHeader(HeaderTab tab)
        {
            if (tab == null) return;

            AnimateScale(tab, tab.baseScale);

            if (tab.headerText != null)
            {
                UITextEffects.SetTextUnderline(tab.headerText, false);
                AnimateTextColor(tab, tab.baseColor);
            }
        }

        private void HideAllDetailWindows()
        {
            for (int i = 0; i < headers.Count; i++)
            {
                List<GameObject> windows = headers[i]?.detailWindows;
                if (windows == null) continue;

                for (int j = 0; j < windows.Count; j++)
                {
                    if (windows[j] != null)
                    {
                        windows[j].SetActive(false);
                    }
                }
            }
        }

        private void ShowActiveDetailWindowOnly()
        {
            HideAllDetailWindows();

            if (!IsValidHeaderIndex(selectedHeaderIndex)) return;

            List<GameObject> windows = headers[selectedHeaderIndex].detailWindows;
            if (windows == null || windows.Count == 0) return;

            currentDetailIndex = Mathf.Clamp(currentDetailIndex, 0, windows.Count - 1);
            if (windows[currentDetailIndex] != null)
            {
                windows[currentDetailIndex].SetActive(true);
            }
        }

        private void UpdateNavigationButtons()
        {
            int windowCount = 0;
            if (IsValidHeaderIndex(selectedHeaderIndex) && headers[selectedHeaderIndex].detailWindows != null)
            {
                windowCount = headers[selectedHeaderIndex].detailWindows.Count;
            }

            bool hasMultiplePages = windowCount >= 2;

            if (prevDetailButton != null)
            {
                prevDetailButton.gameObject.SetActive(hasMultiplePages && currentDetailIndex > 0);
            }

            if (nextDetailButton != null)
            {
                nextDetailButton.gameObject.SetActive(hasMultiplePages && currentDetailIndex < windowCount - 1);
            }
        }

        private void AnimateScale(HeaderTab tab, Vector3 targetScale)
        {
            if (tab.headerTransform == null) return;

            if (tab.scaleCoroutine != null)
            {
                StopCoroutine(tab.scaleCoroutine);
            }

            tab.scaleCoroutine = StartCoroutine(
                UITextEffects.ScaleTransform(tab.headerTransform, targetScale, scaleDuration, useUnscaledTime: true)
            );
        }

        private void AnimateTextColor(HeaderTab tab, Color targetColor)
        {
            if (tab.headerText == null) return;

            if (tab.colorCoroutine != null)
            {
                StopCoroutine(tab.colorCoroutine);
            }

            tab.colorCoroutine = StartCoroutine(
                UITextEffects.TransitionTextColor(tab.headerText, targetColor, colorDuration, useUnscaledTime: true)
            );
        }

        private void PlayUISound(AudioClip clip)
        {
            if (clip == null) return;

            AudioManager manager = audioManager != null ? audioManager : AudioManager.Instance;
            if (manager != null)
            {
                manager.PlaySFX_2D(clip, 1f, AudioType.UI);
            }
        }

        private bool IsValidHeaderIndex(int index)
        {
            return index >= 0 && index < headers.Count && headers[index] != null;
        }
    }

    /// <summary>
    /// Lightweight pointer event forwarder attached automatically to each header object.
    /// </summary>
    public class SettingsHeaderTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private int headerIndex;
        private Action<int> onEnter;
        private Action<int> onExit;
        private Action<int> onClick;

        public void Initialize(int index, Action<int> enterCallback, Action<int> exitCallback, Action<int> clickCallback)
        {
            headerIndex = index;
            onEnter = enterCallback;
            onExit = exitCallback;
            onClick = clickCallback;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onEnter?.Invoke(headerIndex);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            onExit?.Invoke(headerIndex);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            onClick?.Invoke(headerIndex);
        }
    }
}

