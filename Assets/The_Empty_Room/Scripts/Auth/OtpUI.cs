using UnityEngine;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for OTP Registration Verification.
    /// Simplified flow:
    /// - Displays the registered email inside the status text.
    /// - Accepts 6-digit OTP code.
    /// - 3 Buttons: Resend (with 30s cooldown), Verify, and Back.
    /// </summary>
    public class OtpUI : MonoBehaviour
    {
        [Header("UI References")]
        [Tooltip("Text displaying live instructions, email address, and status messages.")]
        [SerializeField] private TMP_Text statusText;

        [Tooltip("Input field for the 6-digit OTP code.")]
        [SerializeField] private TMP_InputField otpInputField;

        [Header("Cooldown Component")]
        [Tooltip("Attach CooldownButton to the Resend button and drag it here.")]
        [SerializeField] private CooldownButton resendCooldownButton;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject loginPanel;

        private string _targetEmail = string.Empty;

        /// <summary>
        /// Opens the OTP panel with the registered email.
        /// </summary>
        public void OpenWithEmail(string email)
        {
            _targetEmail = email != null ? email.Trim() : string.Empty;

            if (otpInputField != null)
            {
                otpInputField.text = string.Empty;
            }

            // Đảm bảo nút Resend ở trạng thái sẵn sàng bấm khi vừa mở bảng
            resendCooldownButton?.ResetCooldown();

            SetStatus(
                $"Mã OTP xác thực đã được gửi đến: <color=#58B8FF>{_targetEmail}</color>\n" +
                "Vui lòng kiểm tra hộp thư (cả mục Spam), nhập mã 6 số rồi bấm [XÁC NHẬN].",
                "#58B8FF"
            );

            gameObject.SetActive(true);
        }

        /// <summary>
        /// 1. Action triggered when clicking "Resend Button" (Gửi lại mã OTP).
        /// </summary>
        public void OnResendOtpButtonClicked()
        {
            if (string.IsNullOrEmpty(_targetEmail))
            {
                SetStatus("Lỗi: Không tìm thấy địa chỉ email để gửi lại mã.", "#FF4D4D");
                return;
            }

            SetStatus($"Đang gửi lại mã OTP về <color=#58B8FF>{_targetEmail}</color>...", "#FFC83B");

            // Kích hoạt đếm ngược 30s ngay khi bấm Resend
            resendCooldownButton?.StartCooldown();

            AuthManager.Instance.ResendVerificationOtp(
                _targetEmail,
                onSuccess: msg =>
                {
                    SetStatus(
                        $"Đã gửi mã OTP mới về: <color=#58B8FF>{_targetEmail}</color>!\n" +
                        "Vui lòng kiểm tra email, nhập 6 số vào ô dưới rồi bấm [XÁC NHẬN].",
                        "#00FF88"
                    );
                },
                onError: err =>
                {
                    SetStatus($"Lỗi gửi lại mã: {err}", "#FF4D4D");
                }
            );
        }

        /// <summary>
        /// 2. Action triggered when clicking "Verify Button" (Xác nhận mã OTP).
        /// </summary>
        public void OnVerifyButtonClicked()
        {
            string code = otpInputField != null ? otpInputField.text.Trim() : string.Empty;

            if (string.IsNullOrEmpty(_targetEmail))
            {
                SetStatus("Lỗi: Không tìm thấy email cần xác thực.", "#FF4D4D");
                return;
            }

            if (string.IsNullOrEmpty(code))
            {
                SetStatus("Vui lòng nhập mã OTP gồm 6 chữ số vào ô bên dưới.", "#FFC83B");
                return;
            }

            if (code.Length < 4)
            {
                SetStatus("Lỗi: Mã OTP không hợp lệ (mã thường gồm 6 chữ số).", "#FF4D4D");
                return;
            }

            SetStatus("Đang kiểm tra mã OTP...", "#FFC83B");

            AuthManager.Instance.VerifyOtp(
                _targetEmail,
                code,
                onSuccess: res =>
                {
                    SetStatus("XÁC THỰC THÀNH CÔNG! Đang chuyển vào sảnh game...", "#00FF88");
                    if (homePanel != null) homePanel.SetActive(true);
                    gameObject.SetActive(false);
                },
                onError: err =>
                {
                    SetStatus(
                        $"Xác thực thất bại: {err}\n" +
                        "Gợi ý: Nếu mã đã hết hạn, bạn hãy bấm [GỬI LẠI MÃ] để nhận mã mới.",
                        "#FF4D4D"
                    );
                }
            );
        }

        /// <summary>
        /// 3. Action triggered when clicking "BackButton" (Quay lại đăng nhập).
        /// </summary>
        public void OnBackButtonClicked()
        {
            if (loginPanel != null) loginPanel.SetActive(true);
            gameObject.SetActive(false);
        }

        private void SetStatus(string message, string hexColor)
        {
            if (statusText != null)
            {
                statusText.text = $"<color={hexColor}>{message}</color>";
            }
            Debug.Log($"[OtpUI] {message}");
        }
    }
}
