using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Điều khiển Canvas chính của minigame Casino:
    /// - Tự động tách khỏi đối tượng 3D để không bị ảnh hưởng Scale/Rotation của máy
    /// - Đảm bảo Sorting Order cao nhất để luôn hiển thị đè lên màn hình
    /// - Hiển thị số Coin hiện tại từ PlayerPrefs
    /// - Quản lý nút Đóng [X], nút Hướng Dẫn [?]
    /// - Bật/tắt mở khóa chuột và khóa di chuyển nhân vật
    /// - Hiển thị Text thông báo thắng (WIN x...) và tự động xóa trắng khi gạt cần, đóng/mở máy
    /// </summary>
    public class CasinoUIController : MonoBehaviour
    {
        [Header("Giao diện Header")]
        [Tooltip("Text hiển thị số coin người chơi đang có")]
        [SerializeField] private TMP_Text coinLabelTMP;
        [SerializeField] private Text coinLabelUI;

        [Tooltip("Nút đóng trò chơi [X] ở góc trên bên phải")]
        [SerializeField] private Button closeButton;

        [Tooltip("Nút xem hướng dẫn [?] ở góc trên bên phải")]
        [SerializeField] private Button helpButton;

        [Header("Bảng Hướng Dẫn")]
        [Tooltip("Panel chứa ảnh hướng dẫn chơi và luật thưởng")]
        [SerializeField] private GameObject tutorialPanel;
        [Tooltip("Nút đóng bảng hướng dẫn")]
        [SerializeField] private Button closeTutorialButton;

        [Header("Thông báo kết quả thắng (WIN Message)")]
        [Tooltip("TextMeshPro hiển thị kết quả (vd: WIN x12 COIN, WIN x3 BÌNH MÁU)")]
        [SerializeField] private TMP_Text resultMessageTMP;
        [SerializeField] private Text resultMessageUI;

        [Header("Phím tắt")]
        [Tooltip("Cho phép nhấn ESC để thoát nhanh")]
        [SerializeField] private bool allowEscapeToClose = true;

        public event Action OnCloseRequested;
        private Coroutine messageRoutine;

        private void Awake()
        {
            // TỰ ĐỘNG SỬA LỖI: Nếu Canvas bị kéo làm con của SlotMachine 3D (vốn bị Scale 100 và Rotate -180)
            // Tách Canvas ra làm Root Object trong Scene để hiển thị chuẩn 2D Screen Space
            if (transform.parent != null)
            {
                transform.SetParent(null, false);
            }
            transform.localScale = Vector3.one;
            transform.localRotation = Quaternion.identity;

            // Đảm bảo Sorting Order cao để đè lên mọi HUD trong game
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                if (canvas.sortingOrder < 100)
                {
                    canvas.sortingOrder = 150;
                }
            }

            if (closeButton != null)
                closeButton.onClick.AddListener(CloseUI);

            if (helpButton != null)
                helpButton.onClick.AddListener(ToggleTutorial);

            if (closeTutorialButton != null)
                closeTutorialButton.onClick.AddListener(() => SetTutorialVisible(false));

            if (tutorialPanel != null)
                tutorialPanel.SetActive(false);

            ClearMessage();
        }

        private void Update()
        {
            if (allowEscapeToClose && gameObject.activeInHierarchy && Input.GetKeyDown(KeyCode.Escape))
            {
                if (tutorialPanel != null && tutorialPanel.activeSelf)
                {
                    SetTutorialVisible(false);
                }
                else
                {
                    CloseUI();
                }
            }
        }

        public void OpenUI()
        {
            gameObject.SetActive(true);
            SetTutorialVisible(false);
            ClearMessage(); // Xóa trắng thông báo khi mở Canvas

            // Khóa di chuyển nhân vật & mở con trỏ chuột
            PlayerInteractionLock.SetBusy(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void CloseUI()
        {
            if (tutorialPanel != null && tutorialPanel.activeSelf)
            {
                SetTutorialVisible(false);
                return;
            }

            ClearMessage(); // Xóa trắng thông báo khi đóng Canvas

            // Mở lại di chuyển nhân vật & ẩn con trỏ chuột
            PlayerInteractionLock.SetBusy(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            OnCloseRequested?.Invoke();

            // Tắt hoàn toàn GameObject Canvas
            gameObject.SetActive(false);
        }

        public void UpdateCoinDisplay(int coins)
        {
            string formatted = $"{coins}";
            if (coinLabelTMP != null)
                coinLabelTMP.text = formatted;
            if (coinLabelUI != null)
                coinLabelUI.text = formatted;
        }

        /// <summary>
        /// Hiển thị thông báo thắng cố định (WIN x2 COIN, WIN x3 ITEM...), hiển thị cho đến khi gạt cần lượt tiếp theo.
        /// </summary>
        public void ShowWinMessage(string winText, Color color)
        {
            if (messageRoutine != null)
            {
                StopCoroutine(messageRoutine);
                messageRoutine = null;
            }

            if (resultMessageTMP != null)
            {
                resultMessageTMP.text = winText;
                resultMessageTMP.color = color;
                resultMessageTMP.gameObject.SetActive(true);
            }
            if (resultMessageUI != null)
            {
                resultMessageUI.text = winText;
                resultMessageUI.color = color;
                resultMessageUI.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// Hiển thị thông báo tạm thời (như cảnh báo thiếu tiền) và tự động tắt sau vài giây.
        /// </summary>
        public void ShowMessage(string message, Color color, float duration = 2.5f)
        {
            if (messageRoutine != null)
                StopCoroutine(messageRoutine);

            messageRoutine = StartCoroutine(ShowMessageRoutine(message, color, duration));
        }

        private IEnumerator ShowMessageRoutine(string message, Color color, float duration)
        {
            if (resultMessageTMP != null)
            {
                resultMessageTMP.text = message;
                resultMessageTMP.color = color;
                resultMessageTMP.gameObject.SetActive(true);
            }
            if (resultMessageUI != null)
            {
                resultMessageUI.text = message;
                resultMessageUI.color = color;
                resultMessageUI.gameObject.SetActive(true);
            }

            yield return new WaitForSecondsRealtime(duration);
            ClearMessage();
        }

        /// <summary>
        /// Xóa trắng nội dung TMP (khi bắt đầu gạt cần quay, mở máy hoặc đóng máy).
        /// </summary>
        public void ClearMessage()
        {
            if (messageRoutine != null)
            {
                StopCoroutine(messageRoutine);
                messageRoutine = null;
            }

            if (resultMessageTMP != null)
            {
                resultMessageTMP.text = string.Empty;
                resultMessageTMP.gameObject.SetActive(false);
            }
            if (resultMessageUI != null)
            {
                resultMessageUI.text = string.Empty;
                resultMessageUI.gameObject.SetActive(false);
            }
        }

        public void ToggleTutorial()
        {
            if (tutorialPanel != null)
            {
                SetTutorialVisible(!tutorialPanel.activeSelf);
            }
        }

        public void SetTutorialVisible(bool visible)
        {
            if (tutorialPanel != null)
            {
                tutorialPanel.SetActive(visible);
            }
        }
    }
}
