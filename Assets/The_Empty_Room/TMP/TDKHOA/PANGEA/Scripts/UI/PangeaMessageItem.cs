using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.Pangea
{
    /// <summary>
    /// Hiển thị 1 dòng tin nhắn trong khung chat.
    /// Định dạng rõ ràng:
    /// [Me]: <nội dung tin nhắn>  (Màu xanh cyan sáng)
    /// [PANGEA]: <nội dung tin nhắn> (Màu tím neon ma mị)
    /// Hỗ trợ cả trường hợp chỉ dùng 1 Text TMP duy nhất hoặc tách riêng Sender/Content.
    /// </summary>
    public class PangeaMessageItem : MonoBehaviour
    {
        [Header("UI Elements (Optional / Separate)")]
        [SerializeField] private TMP_Text senderText;
        [SerializeField] private TMP_Text contentText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private Image backgroundBubble;

        [Header("Name Colors (Mã màu HEX cho Rich Text)")]
        [SerializeField] private string mePrefixColor = "#4FC3F7";     // Xanh Cyan sáng dễ nhìn
        [SerializeField] private string pangeaPrefixColor = "#E040FB"; // Tím Neon ma mị kinh dị

        [Header("Text & Bubble Colors")]
        [SerializeField] private Color userBubbleColor = new Color(0.12f, 0.22f, 0.35f, 0.85f);
        [SerializeField] private Color pangeaBubbleColor = new Color(0.24f, 0.12f, 0.32f, 0.85f);
        [SerializeField] private Color userTextColor = new Color(0.92f, 0.96f, 1f);
        [SerializeField] private Color pangeaTextColor = new Color(1f, 0.94f, 0.98f);

        private Coroutine typingCoroutine;

        public void Setup(ChatMessage msg, bool useTypewriter = false, float charSpeed = 40f)
        {
            if (timeText != null)
            {
                timeText.text = msg.Timestamp;
            }

            bool isUser = msg.Role == ChatRole.User;
            string prefix = isUser 
                ? $"<color={mePrefixColor}><b>[Me]:</b></color> " 
                : $"<color={pangeaPrefixColor}><b>[PANGEA]:</b></color> ";

            if (backgroundBubble != null)
            {
                backgroundBubble.color = isUser ? userBubbleColor : pangeaBubbleColor;
            }

            // Nếu prefab có tách riêng SenderText và ContentText
            if (senderText != null)
            {
                senderText.text = isUser ? $"<color={mePrefixColor}>[Me]</color>" : $"<color={pangeaPrefixColor}>[PANGEA]</color>";
            }

            // Cập nhật nội dung tin nhắn
            TMP_Text targetText = contentText != null ? contentText : senderText;
            if (targetText != null)
            {
                targetText.color = isUser ? userTextColor : pangeaTextColor;

                // Nếu không có senderText riêng thì gắn trực tiếp [Prefix] vào đầu nội dung
                string displayPrefix = (senderText == null) ? prefix : "";

                if (useTypewriter && !isUser)
                {
                    if (typingCoroutine != null) StopCoroutine(typingCoroutine);
                    typingCoroutine = StartCoroutine(TypewriterRoutine(targetText, displayPrefix, msg.Content, charSpeed));
                }
                else
                {
                    targetText.text = $"{displayPrefix}{msg.Content}";
                }
            }
        }

        private IEnumerator TypewriterRoutine(TMP_Text textComponent, string prefix, string fullBody, float charSpeed)
        {
            textComponent.text = prefix;
            float delay = 1f / Mathf.Max(1f, charSpeed);

            for (int i = 0; i < fullBody.Length; i++)
            {
                textComponent.text += fullBody[i];
                yield return new WaitForSeconds(delay);
            }
        }
    }
}
