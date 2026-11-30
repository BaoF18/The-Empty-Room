using UnityEngine;
using TMPro;

namespace TER.Auth
{
    public enum OtpPurpose
    {
        Register,
        ResetPassword
    }

    /// <summary>
    /// Shared UI Controller for the OTP Panel.
    /// Manages the shared OTP input field, status text, Resend cooldown, and delegates
    /// purpose-specific Verify/Resend/Return behavior to RegisterOtpUI or ResetPasswordOtpUI.
    /// </summary>
    public class OtpUI : MonoBehaviour
    {
        [Header("Shared UI References")]
        [Tooltip("Text displaying live instructions, email address, and status messages.")]
        [SerializeField] private TMP_Text statusText;

        [Tooltip("Input field for the 6-digit OTP code.")]
        [SerializeField] private TMP_InputField otpInputField;

        [Header("Cooldown Component")]
        [Tooltip("Attach CooldownButton to the Resend button and drag it here.")]
        [SerializeField] private CooldownButton resendCooldownButton;

        private RegisterOtpUI _registerOtpHandler;
        private ResetPasswordOtpUI _resetPasswordOtpHandler;
        private string _targetEmail = string.Empty;
        private OtpPurpose _purpose = OtpPurpose.Register;

        private void Awake()
        {
            EnsureHandlers();
        }

        private void EnsureHandlers()
        {
            if (_registerOtpHandler == null) _registerOtpHandler = GetComponent<RegisterOtpUI>();
            if (_resetPasswordOtpHandler == null) _resetPasswordOtpHandler = GetComponent<ResetPasswordOtpUI>();
        }

        private void OnEnable()
        {
            EnsureHandlers();
            _registerOtpHandler?.SetModeActive(_purpose == OtpPurpose.Register);
            _resetPasswordOtpHandler?.SetModeActive(_purpose == OtpPurpose.ResetPassword);

            if (string.IsNullOrEmpty(_targetEmail))
            {
                SetStatus(
                    "Vui lòng nhập mã OTP gồm 6 chữ số đã gửi về email của bạn rồi bấm [XÁC NHẬN].",
                    "#58B8FF"
                );
            }
        }

        /// <summary>
        /// Opens the OTP panel for registration/account verification.
        /// </summary>
        public void OpenWithEmail(string email)
        {
            OpenPanel(email, OtpPurpose.Register);
        }

        /// <summary>
        /// Opens the OTP panel for password reset verification.
        /// </summary>
        public void OpenForPasswordReset(string email)
        {
            OpenPanel(email, OtpPurpose.ResetPassword);
        }

        private void OpenPanel(string email, OtpPurpose purpose)
        {
            _targetEmail = email != null ? email.Trim() : string.Empty;
            _purpose = purpose;

            if (otpInputField != null)
            {
                otpInputField.text = string.Empty;
            }

            EnsureHandlers();

            // Ensure Resend button is ready when opening the panel
            resendCooldownButton?.ResetCooldown();

            // Toggle mode-specific Return buttons
            _registerOtpHandler?.SetModeActive(_purpose == OtpPurpose.Register);
            _resetPasswordOtpHandler?.SetModeActive(_purpose == OtpPurpose.ResetPassword);

            string purposeLabel = _purpose == OtpPurpose.ResetPassword
                ? "đặt lại mật khẩu"
                : "xác thực tài khoản";

            SetStatus(
                $"Mã OTP {purposeLabel} đã được gửi đến: <color=#58B8FF>{_targetEmail}</color>\n" +
                "Vui lòng kiểm tra hộp thư (cả mục Spam), nhập mã 6 số rồi bấm [XÁC NHẬN].",
                "#58B8FF"
            );

            gameObject.SetActive(true);
        }

        /// <summary>
        /// Action triggered when clicking "Resend Button" (Gửi lại mã OTP).
        /// </summary>
        public void OnResendOtpButtonClicked()
        {
            if (string.IsNullOrEmpty(_targetEmail))
            {
                SetStatus("Lỗi: Không tìm thấy địa chỉ email để gửi lại mã.", "#FF4D4D");
                return;
            }

            if (AuthManager.Instance == null)
            {
                SetStatus("Lỗi: Không tìm thấy AuthManager trong scene.", "#FF4D4D");
                return;
            }

            SetStatus($"Đang gửi lại mã OTP về <color=#58B8FF>{_targetEmail}</color>...", "#FFC83B");
            resendCooldownButton?.StartCooldown();

            if (_purpose == OtpPurpose.ResetPassword)
            {
                if (_resetPasswordOtpHandler == null)
                {
                    SetStatus("Lỗi: Chưa gắn ResetPasswordOtpUI.", "#FF4D4D");
                    return;
                }
                _resetPasswordOtpHandler.Resend(_targetEmail, ShowResendSuccess, ShowResendError);
            }
            else
            {
                if (_registerOtpHandler == null)
                {
                    SetStatus("Lỗi: Chưa gắn RegisterOtpUI.", "#FF4D4D");
                    return;
                }
                _registerOtpHandler.Resend(_targetEmail, ShowResendSuccess, ShowResendError);
            }
        }

        /// <summary>
        /// Action triggered when clicking "Verify Button" (Xác nhận mã OTP).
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

            if (AuthManager.Instance == null)
            {
                SetStatus("Lỗi: Không tìm thấy AuthManager trong scene.", "#FF4D4D");
                return;
            }

            SetStatus("Đang kiểm tra mã OTP...", "#FFC83B");

            if (_purpose == OtpPurpose.ResetPassword)
            {
                if (_resetPasswordOtpHandler == null)
                {
                    SetStatus("Lỗi: Chưa gắn ResetPasswordOtpUI.", "#FF4D4D");
                    return;
                }
                _resetPasswordOtpHandler.Verify(_targetEmail, code, ShowVerifyError);
            }
            else
            {
                if (_registerOtpHandler == null)
                {
                    SetStatus("Lỗi: Chưa gắn RegisterOtpUI.", "#FF4D4D");
                    return;
                }
                _registerOtpHandler.Verify(_targetEmail, code, ShowVerifyError);
            }
        }

        public void SetStatus(string message, string hexColor)
        {
            if (statusText != null)
            {
                statusText.text = $"<color={hexColor}>{message}</color>";
            }
            Debug.Log($"[OtpUI] {message}");
        }

        private void ShowResendSuccess()
        {
            SetStatus(
                $"Đã gửi mã OTP mới về: <color=#58B8FF>{_targetEmail}</color>!\n" +
                "Vui lòng kiểm tra email, nhập 6 số vào ô dưới rồi bấm [XÁC NHẬN].",
                "#00FF88"
            );
        }

        private void ShowResendError(string err)
        {
            SetStatus($"Lỗi gửi lại mã: {err}", "#FF4D4D");
        }

        private void ShowVerifyError(string err)
        {
            SetStatus(
                $"Xác thực thất bại: {err}\n" +
                "Gợi ý: Nếu mã đã hết hạn, bạn hãy bấm [GỬI LẠI MÃ] để nhận mã mới.",
                "#FF4D4D"
            );
        }
    }
}
