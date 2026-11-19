using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using TER.MiniGame.SafeKeypad.Audio;

namespace TER.MiniGame.SafeKeypad.UI
{
    /// <summary>
    /// Giao diện Bàn phím số điện tử (Electronic Safe Keypad):
    /// - Hiển thị màn hình LCD số đã nhập (vd: _ _ _ _)
    /// - Hỗ trợ cả Click chuột vào phím VÀ bấm phím số thật trên bàn phím (0-9, Backspace, Enter, Esc/Tab)
    /// - Đèn LED xanh/đỏ phản hồi trực quan khi đúng/sai mã
    /// - Âm thanh bíp bíp, tiếng tít khi đúng và tiếng è è khi sai
    /// </summary>
    public class SafeKeypadUI : MonoBehaviour
    {
        [Header("Màn hình hiển thị LCD")]
        [SerializeField] private TextMeshProUGUI displayCodeText;
        [SerializeField] private TextMeshProUGUI statusPromptText;
        [SerializeField] private Image ledGreen;
        [SerializeField] private Image ledRed;

        [Header("Nút bấm chức năng")]
        [SerializeField] private Button[] numberButtons; // 0-9
        [SerializeField] private Button clearButton;
        [SerializeField] private Button enterButton;
        [SerializeField] private Button tabExitButton;

        [Header("Cấu hình nhập liệu")]
        [SerializeField] private int maxDigits = 4;
        [SerializeField] private string defaultPrompt = "NHẬP MÃ 4 SỐ";

        [Header("Âm thanh Keypad (để trống sẽ tự tạo Procedural Audio)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip beepClip;
        [SerializeField] private AudioClip errorClip;
        [SerializeField] private AudioClip successClip;

        // Trạng thái runtime
        private string currentInput = "";
        private bool isBusy = false; // Đang chạy hiệu ứng đúng/sai, tạm khóa nhập
        private bool isOpen = false;

        public bool IsOpen => isOpen;

        // Sự kiện gửi mã ra ngoài cho Safe Controller kiểm tra
        public event Func<string, bool> OnVerifyCode; // Trả về true nếu mã đúng, false nếu sai
        public event Action OnCloseRequested;

        private void Awake()
        {
            SetupAudio();
            BindButtons();
        }

        private void SetupAudio()
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null)
                {
                    audioSource = gameObject.AddComponent<AudioSource>();
                }
            }

            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D âm thanh UI nổi rõ

            beepClip = SafeAudioSynthesizer.GetButtonBeep(beepClip);
            errorClip = SafeAudioSynthesizer.GetErrorBuzz(errorClip);
            successClip = SafeAudioSynthesizer.GetSuccessChime(successClip);
        }

        private void BindButtons()
        {
            if (numberButtons != null)
            {
                for (int i = 0; i < numberButtons.Length; i++)
                {
                    int digit = i;
                    if (numberButtons[i] != null)
                    {
                        numberButtons[i].onClick.AddListener(() => OnDigitClicked(digit.ToString()));
                    }
                }
            }

            if (clearButton != null)
            {
                clearButton.onClick.AddListener(OnClearClicked);
            }

            if (enterButton != null)
            {
                enterButton.onClick.AddListener(OnEnterClicked);
            }

            if (tabExitButton != null)
            {
                tabExitButton.onClick.AddListener(RequestClose);
            }
        }

        private void Update()
        {
            if (!isOpen || isBusy) return;

            // 1. Phím thoát [TAB] hoặc [ESC]
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape))
            {
                RequestClose();
                return;
            }

            // 2. Nhận phím số từ 0 - 9 (Hỗ trợ cả hàng phím trên Alpha và phím Numpad)
            for (int i = 0; i <= 9; i++)
            {
                KeyCode alphaKey = KeyCode.Alpha0 + i;
                KeyCode keypadKey = KeyCode.Keypad0 + i;

                if (Input.GetKeyDown(alphaKey) || Input.GetKeyDown(keypadKey))
                {
                    OnDigitClicked(i.ToString());
                    return;
                }
            }

            // 3. Phím xóa Backspace hoặc Delete
            if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete))
            {
                OnBackspaceClicked();
                return;
            }

            // 4. Phím xác nhận Enter
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                OnEnterClicked();
                return;
            }
        }

        public void ShowKeypad()
        {
            isOpen = true;
            isBusy = false;
            currentInput = "";
            gameObject.SetActive(true);

            UpdateDisplay();
            SetStatus(defaultPrompt, Color.white);
            SetLeds(false, false);
        }

        public void HideKeypad()
        {
            isOpen = false;
            isBusy = false;
            gameObject.SetActive(false);
        }

        public void RequestClose()
        {
            HideKeypad();
            OnCloseRequested?.Invoke();
        }

        private void OnDigitClicked(string digit)
        {
            if (isBusy) return;

            if (currentInput.Length < maxDigits)
            {
                currentInput += digit;
                PlaySound(beepClip, 0.7f);
                UpdateDisplay();

                // Tự động kiểm tra nếu đã đủ 4 số
                if (currentInput.Length >= maxDigits)
                {
                    OnEnterClicked();
                }
            }
        }

        private void OnBackspaceClicked()
        {
            if (isBusy) return;

            if (currentInput.Length > 0)
            {
                currentInput = currentInput.Substring(0, currentInput.Length - 1);
                PlaySound(beepClip, 0.5f);
                UpdateDisplay();
            }
        }

        private void OnClearClicked()
        {
            if (isBusy) return;

            currentInput = "";
            PlaySound(beepClip, 0.6f);
            UpdateDisplay();
            SetStatus(defaultPrompt, Color.white);
            SetLeds(false, false);
        }

        private void OnEnterClicked()
        {
            if (isBusy) return;

            if (string.IsNullOrEmpty(currentInput))
            {
                return;
            }

            // Gọi SafeController để kiểm tra mã
            bool isCorrect = false;
            if (OnVerifyCode != null)
            {
                isCorrect = OnVerifyCode.Invoke(currentInput);
            }

            if (isCorrect)
            {
                StartCoroutine(CorrectCodeRoutine());
            }
            else
            {
                StartCoroutine(ErrorCodeRoutine());
            }
        }

        private IEnumerator CorrectCodeRoutine()
        {
            isBusy = true;
            PlaySound(successClip, 0.9f);

            SetStatus("MÃ CHÍNH XÁC - MỞ KÉT", new Color(0.2f, 1f, 0.4f));
            SetLeds(true, false);

            // Nhấp nháy số trên màn hình
            for (int i = 0; i < 4; i++)
            {
                if (displayCodeText != null) displayCodeText.color = new Color(0.2f, 1f, 0.4f);
                yield return new WaitForSeconds(0.12f);
                if (displayCodeText != null) displayCodeText.color = Color.white;
                yield return new WaitForSeconds(0.12f);
            }

            yield return new WaitForSeconds(0.4f);

            // Đóng giao diện keypad để người chơi nhìn thấy cửa két sắt quay mở trong thế giới 3D
            RequestClose();
        }

        private IEnumerator ErrorCodeRoutine()
        {
            isBusy = true;
            PlaySound(errorClip, 0.8f);

            SetStatus("SAI MẬT MÃ!", new Color(1f, 0.25f, 0.25f));
            SetLeds(false, true);

            if (displayCodeText != null)
            {
                displayCodeText.text = "ERR-";
                displayCodeText.color = new Color(1f, 0.25f, 0.25f);
            }

            // Rung lắc text nhẹ
            Vector3 originalPos = displayCodeText != null ? displayCodeText.rectTransform.localPosition : Vector3.zero;
            for (int i = 0; i < 6; i++)
            {
                if (displayCodeText != null)
                {
                    float offsetX = (i % 2 == 0 ? 8f : -8f);
                    displayCodeText.rectTransform.localPosition = originalPos + new Vector3(offsetX, 0, 0);
                }
                yield return new WaitForSeconds(0.05f);
            }

            if (displayCodeText != null)
            {
                displayCodeText.rectTransform.localPosition = originalPos;
            }

            yield return new WaitForSeconds(0.4f);

            // Reset lại input
            currentInput = "";
            UpdateDisplay();
            SetStatus(defaultPrompt, Color.white);
            SetLeds(false, false);
            isBusy = false;
        }

        private void UpdateDisplay()
        {
            if (displayCodeText == null) return;

            displayCodeText.color = Color.white;

            // Định dạng hiển thị: ví dụ "3  4  _  _"
            string formatted = "";
            for (int i = 0; i < maxDigits; i++)
            {
                if (i < currentInput.Length)
                {
                    formatted += currentInput[i] + "  ";
                }
                else
                {
                    formatted += "_  ";
                }
            }
            displayCodeText.text = formatted.TrimEnd();
        }

        private void SetStatus(string text, Color color)
        {
            if (statusPromptText != null)
            {
                statusPromptText.text = text;
                statusPromptText.color = color;
            }
        }

        private void SetLeds(bool greenOn, bool redOn)
        {
            if (ledGreen != null)
            {
                ledGreen.color = greenOn ? Color.white : new Color(0.2f, 0.4f, 0.2f, 0.5f);
            }
            if (ledRed != null)
            {
                ledRed.color = redOn ? Color.white : new Color(0.4f, 0.2f, 0.2f, 0.5f);
            }
        }

        private void PlaySound(AudioClip clip, float volume = 1f)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip, volume);
            }
        }
    }
}

