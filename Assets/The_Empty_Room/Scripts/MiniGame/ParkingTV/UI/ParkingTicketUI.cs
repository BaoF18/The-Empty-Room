using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.ParkingTV.UI
{
    /// <summary>
    /// Điều khiển giao diện Vé Đỗ Xe (Parking Ticket) cận cảnh khi hoàn thành game:
    /// - Hiển thị dòng chữ: PARKING TICKET — SLOT: 3482 (Mật khẩu)
    /// - Hiệu ứng xuất hiện mượt mà (Pop-up punch scale hoặc in hóa đơn trượt lên)
    /// </summary>
    public class ParkingTicketUI : MonoBehaviour
    {
        [Header("Khung hiển thị vé")]
        [SerializeField] private GameObject ticketContainer;
        [SerializeField] private RectTransform ticketRect;

        [Header("Nội dung Text Mật khẩu")]
        [Tooltip("Text hiển thị mã số (vd: 3482 hoặc 3 4 8 2)")]
        [SerializeField] private TMP_Text passwordTextTMP;
        [SerializeField] private Text passwordTextUI;

        [Tooltip("Text tiêu đề (vd: PARKING TICKET — SLOT: 3482)")]
        [SerializeField] private TMP_Text ticketHeaderTMP;
        [SerializeField] private Text ticketHeaderUI;

        [Header("Nút đóng nhanh trên vé")]
        [SerializeField] private Button closeTicketButton;

        private Coroutine animRoutine;

        private void Awake()
        {
            if (ticketRect == null && ticketContainer != null)
            {
                ticketRect = ticketContainer.GetComponent<RectTransform>();
            }

            if (closeTicketButton != null)
            {
                closeTicketButton.onClick.AddListener(HideTicket);
            }
        }

        public void ShowTicket(string password)
        {
            if (ticketContainer != null)
            {
                ticketContainer.SetActive(true);
            }

            // Cập nhật text mật khẩu
            string formattedCode = string.Join(" ", password.ToCharArray());

            if (passwordTextTMP != null)
            {
                passwordTextTMP.text = formattedCode;
            }
            if (passwordTextUI != null)
            {
                passwordTextUI.text = formattedCode;
            }

            string headerStr = $"PARKING TICKET — SLOT: {password}";
            if (ticketHeaderTMP != null)
            {
                ticketHeaderTMP.text = headerStr;
            }
            if (ticketHeaderUI != null)
            {
                ticketHeaderUI.text = headerStr;
            }

            // Chạy animation pop-up nảy nhẹ
            if (ticketRect != null)
            {
                if (animRoutine != null) StopCoroutine(animRoutine);
                animRoutine = StartCoroutine(PopUpAnimationRoutine());
            }
        }

        private IEnumerator PopUpAnimationRoutine()
        {
            ticketRect.localScale = Vector3.one * 0.3f;
            float elapsed = 0f;
            float duration = 0.35f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = elapsed / duration;
                // Easing Back Out (Nảy nhẹ ra)
                float scale = 1f + 2.7f * Mathf.Pow(t - 1f, 3f) + 1.7f * Mathf.Pow(t - 1f, 2f);
                ticketRect.localScale = Vector3.one * Mathf.Clamp(scale, 0.3f, 1.1f);
                yield return null;
            }

            ticketRect.localScale = Vector3.one;
        }

        public void HideTicket()
        {
            if (animRoutine != null)
            {
                StopCoroutine(animRoutine);
                animRoutine = null;
            }

            if (ticketContainer != null)
            {
                ticketContainer.SetActive(false);
            }
        }

        public bool IsVisible => ticketContainer != null && ticketContainer.activeSelf;
    }
}

