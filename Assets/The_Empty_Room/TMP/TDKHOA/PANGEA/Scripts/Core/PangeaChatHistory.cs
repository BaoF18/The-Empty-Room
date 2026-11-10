using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.Pangea
{
    [Serializable]
    public enum ChatRole
    {
        User,
        Model,
        System
    }

    [Serializable]
    public class ChatMessage
    {
        public ChatRole Role;
        [TextArea(1, 4)]
        public string Content;
        public string Timestamp;

        public ChatMessage(ChatRole role, string content)
        {
            Role = role;
            Content = content;
            Timestamp = DateTime.Now.ToString("HH:mm:ss");
        }
    }

    /// <summary>
    /// Lưu trữ lịch sử chat trong suốt session/scene hiện tại.
    /// Dữ liệu sẽ tự động giải phóng khi đổi scene hoặc tắt game.
    /// </summary>
    public class PangeaChatHistory : MonoBehaviour
    {
        public static PangeaChatHistory Instance { get; private set; }

        private readonly List<ChatMessage> messages = new List<ChatMessage>();

        public IReadOnlyList<ChatMessage> Messages => messages;

        public event Action<ChatMessage> OnMessageAdded;
        public event Action OnHistoryCleared;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public void AddMessage(ChatRole role, string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return;

            var msg = new ChatMessage(role, content.Trim());
            messages.Add(msg);
            OnMessageAdded?.Invoke(msg);
        }

        public void ClearHistory()
        {
            messages.Clear();
            OnHistoryCleared?.Invoke();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}

