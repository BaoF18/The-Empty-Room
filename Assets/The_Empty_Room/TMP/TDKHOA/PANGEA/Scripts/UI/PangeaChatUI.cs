using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;

namespace TER.TDKHOA.Pangea
{
    /// <summary>
    /// Điều khiển toàn bộ giao diện Chatbox của Pangea:
    /// - Quản lý hiển thị danh sách tin nhắn cũ và mới
    /// - Nhận input bàn phím từ người chơi, gửi qua PangeaAIManager
    /// - Hỗ trợ nút "Rời cuộc trò chuyện" và phím Escape (kèm ConsumeEscape để không bị trùng bật Settings menu)
    /// - Âm thanh để trống theo cấu hình
    /// </summary>
    public class PangeaChatUI : MonoBehaviour
    {
        [Header("Main Containers")]
        [SerializeField] private GameObject chatRootPanel;
        [SerializeField] private Transform messageContainer;
        [SerializeField] private ScrollRect scrollRect;

        [Header("Templates & Prefabs")]
        [SerializeField] private PangeaMessageItem messageItemTemplate;

        [Header("Input Controls")]
        [SerializeField] private TMP_InputField inputField;
        [SerializeField] private Button sendButton;
        [SerializeField] private Button exitButton;

        [Header("Status Feedback")]
        [SerializeField] private GameObject thinkingIndicator;
        [SerializeField] private TMP_Text speakerTitleText;

        [Header("Settings")]
        [SerializeField] private float typewriterSpeed = 45f;
        [SerializeField] private bool allowEscapeKeyToExit = true;

        public event Action OnExitRequested;
        public bool IsOpen => chatRootPanel != null && chatRootPanel.activeSelf;

        private bool isWaitingForAI = false;

        private void Awake()
        {
            if (chatRootPanel != null)
                chatRootPanel.SetActive(false);

            if (messageItemTemplate != null)
                messageItemTemplate.gameObject.SetActive(false);

            if (thinkingIndicator != null)
                thinkingIndicator.SetActive(false);

            if (sendButton != null)
                sendButton.onClick.AddListener(OnSendClicked);

            if (exitButton != null)
                exitButton.onClick.AddListener(RequestExit);

            if (inputField != null)
            {
                // Bắt sự kiện ấn phím Enter trực tiếp từ TMP_InputField
                inputField.onSubmit.AddListener(OnInputFieldSubmit);
            }
        }

        private void OnInputFieldSubmit(string text)
        {
            if (!isWaitingForAI && IsOpen)
            {
                OnSendClicked();
            }
        }

        private void Update()
        {
            if (!IsOpen) return;

            // 1. Bấm Enter để gửi tin nhắn nhanh (hỗ trợ cả New Input System, Legacy Input và Numpad Enter)
            bool enterPressed = false;
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                enterPressed = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            }

            if (!enterPressed)
            {
                try
                {
                    enterPressed = UnityEngine.Input.GetKeyDown(KeyCode.Return) || UnityEngine.Input.GetKeyDown(KeyCode.KeypadEnter);
                }
                catch { }
            }

            if (enterPressed && !isWaitingForAI && inputField != null)
            {
                OnSendClicked();
            }

            // 2. Xử lý phím Escape để thoát nhanh mà không kích hoạt Setting Menu
            bool escapePressed = false;
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                escapePressed = UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame;
            }

            if (!escapePressed)
            {
                try
                {
                    escapePressed = UnityEngine.Input.GetKeyDown(KeyCode.Escape);
                }
                catch { }
            }

            if (allowEscapeKeyToExit && escapePressed)
            {
                // Tiêu thụ phím Escape trong PlayerInteractionLock để SettingMenuController không bắt đè
                PlayerInteractionLock.ConsumeEscape();
                RequestExit();
            }
        }

        public void Open(IReadOnlyList<ChatMessage> history, string defaultGreeting)
        {
            if (chatRootPanel != null)
                chatRootPanel.SetActive(true);

            if (speakerTitleText != null)
                speakerTitleText.text = "PANGEA";

            ClearDisplayedMessages();

            // Load lại lịch sử chat trước đó nếu có
            if (history != null && history.Count > 0)
            {
                foreach (var msg in history)
                {
                    InstantiateMessageItem(msg, false);
                }
            }
            else if (!string.IsNullOrEmpty(defaultGreeting))
            {
                // Nếu là lần đầu mở chưa có tin nhắn nào, gửi lời chào mặc định của Pangea
                var greetingMsg = new ChatMessage(ChatRole.Model, defaultGreeting);
                if (PangeaChatHistory.Instance != null)
                {
                    PangeaChatHistory.Instance.AddMessage(ChatRole.Model, defaultGreeting);
                }
                InstantiateMessageItem(greetingMsg, true);
            }

            StartCoroutine(ScrollToBottomRoutine());
            FocusInputField();
        }

        public void Close()
        {
            if (chatRootPanel != null)
                chatRootPanel.SetActive(false);

            if (thinkingIndicator != null)
                thinkingIndicator.SetActive(false);

            isWaitingForAI = false;
        }

        private void OnSendClicked()
        {
            if (isWaitingForAI || inputField == null) return;

            string text = inputField.text.Trim();
            if (string.IsNullOrEmpty(text)) return;

            inputField.text = "";
            FocusInputField();

            // Thêm tin nhắn của User vào lịch sử
            if (PangeaChatHistory.Instance != null)
            {
                PangeaChatHistory.Instance.AddMessage(ChatRole.User, text);
            }

            var userMsg = new ChatMessage(ChatRole.User, text);
            InstantiateMessageItem(userMsg, false);

            // Bật trạng thái AI đang suy nghĩ
            SetThinking(true);

            // Gửi qua AI Manager
            if (PangeaAIManager.Instance != null)
            {
                var history = PangeaChatHistory.Instance != null ? PangeaChatHistory.Instance.Messages : null;
                PangeaAIManager.Instance.SendMessageToAI(text, history, OnAIResponseReceived);
            }
            else
            {
                OnAIResponseReceived("...(Không thể kết nối với tiềm thức của Pangea)...");
            }
        }

        private void OnAIResponseReceived(string reply)
        {
            SetThinking(false);

            // Thêm phản hồi của Pangea vào lịch sử
            if (PangeaChatHistory.Instance != null)
            {
                PangeaChatHistory.Instance.AddMessage(ChatRole.Model, reply);
            }

            var aiMsg = new ChatMessage(ChatRole.Model, reply);
            InstantiateMessageItem(aiMsg, true);

            FocusInputField();
        }

        private void InstantiateMessageItem(ChatMessage msg, bool typewriter)
        {
            if (messageItemTemplate == null || messageContainer == null) return;

            var itemObj = Instantiate(messageItemTemplate.gameObject, messageContainer);
            itemObj.SetActive(true);

            var itemComp = itemObj.GetComponent<PangeaMessageItem>();
            if (itemComp != null)
            {
                itemComp.Setup(msg, typewriter, typewriterSpeed);
            }

            StartCoroutine(ScrollToBottomRoutine());
        }

        private void SetThinking(bool thinking)
        {
            isWaitingForAI = thinking;
            if (thinkingIndicator != null)
            {
                thinkingIndicator.SetActive(thinking);
                if (thinking && messageContainer != null && thinkingIndicator.transform.parent == messageContainer)
                {
                    thinkingIndicator.transform.SetAsLastSibling();
                    StartCoroutine(ScrollToBottomRoutine());
                }
            }

            if (sendButton != null)
                sendButton.interactable = !thinking;
        }

        private void ClearDisplayedMessages()
        {
            if (messageContainer == null) return;

            foreach (Transform child in messageContainer)
            {
                if (messageItemTemplate != null && child == messageItemTemplate.transform)
                    continue;

                if (thinkingIndicator != null && child == thinkingIndicator.transform)
                    continue;

                Destroy(child.gameObject);
            }
        }

        private IEnumerator ScrollToBottomRoutine()
        {
            yield return new WaitForEndOfFrame();
            if (scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void FocusInputField()
        {
            if (inputField != null && inputField.gameObject.activeInHierarchy)
            {
                inputField.ActivateInputField();
                inputField.Select();
            }
        }

        private void RequestExit()
        {
            OnExitRequested?.Invoke();
        }
    }
}
