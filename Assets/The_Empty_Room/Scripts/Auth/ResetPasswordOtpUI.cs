using System;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Auth
{
    /// <summary>
    /// Purpose-specific OTP handler for Password Reset.
    /// Manages verification against VerifyResetPasswordOtp, navigation to ResetPasswordPanel,
    /// and Return to Email Verification.
    /// </summary>
    public class ResetPasswordOtpUI : MonoBehaviour
    {
        [Header("UI & Panel Navigation")]
        [SerializeField] private GameObject returnToEmailButton;
        [SerializeField] private GameObject enterEmailPanel;
        [SerializeField] private GameObject resetPasswordPanel;

        [Header("Unity Events")]
        [Tooltip("Invoked with (email, otpCode) when the Reset Password OTP is verified.")]
        public UnityEvent<string, string> OnResetPasswordOtpVerified;

        private OtpUI _otpUI;

        private void Awake()
        {
            _otpUI = GetComponentInParent<OtpUI>();
        }

        /// <summary>
        /// Toggles visibility of the Return to Email Verification button for this mode.
        /// </summary>
        public void SetModeActive(bool isActive)
        {
            if (returnToEmailButton != null)
            {
                returnToEmailButton.SetActive(isActive);
            }
        }

        /// <summary>
        /// Resends password reset OTP via ForgotPassword.
        /// </summary>
        public void Resend(string email, Action onSuccess, Action<string> onError)
        {
            AuthManager.Instance.ResendForgotPasswordOtp(
                email,
                onSuccess: _ => onSuccess?.Invoke(),
                onError: err => onError?.Invoke(err)
            );
        }

        /// <summary>
        /// Verifies password reset OTP and navigates to ResetPasswordPanel on success.
        /// </summary>
        public void Verify(string email, string code, Action<string> onError)
        {
            AuthManager.Instance.VerifyResetPasswordOtp(
                email,
                code,
                onSuccess: resetToken =>
                {
                    string tokenOrOtp = !string.IsNullOrWhiteSpace(resetToken) ? resetToken : code;

                    if (_otpUI != null)
                    {
                        _otpUI.SetStatus("MÃ OTP HỢP LỆ! Đang chuyển sang đặt lại mật khẩu...", "#00FF88");
                    }

                    OnResetPasswordOtpVerified?.Invoke(email, tokenOrOtp);

                    if (resetPasswordPanel != null)
                    {
                        if (resetPasswordPanel.TryGetComponent<ResetPasswordUI>(out var resetUI))
                        {
                            resetUI.OpenWithOtp(email, tokenOrOtp);
                        }
                        else
                        {
                            resetPasswordPanel.SetActive(true);
                        }

                        if (_otpUI != null) _otpUI.gameObject.SetActive(false);
                    }
                    else
                    {
                        Debug.LogWarning("[ResetPasswordOtpUI] resetPasswordPanel reference is null!");
                    }
                },
                onError: err => onError?.Invoke(err)
            );
        }

        /// <summary>
        /// Action triggered when clicking "Return to Email Verification" button.
        /// </summary>
        public void OnReturnToEmailVerificationClicked()
        {
            if (enterEmailPanel != null)
            {
                enterEmailPanel.SetActive(true);
            }
            else
            {
                Debug.LogWarning("[ResetPasswordOtpUI] enterEmailPanel reference is null!");
            }

            if (_otpUI != null) _otpUI.gameObject.SetActive(false);
        }
    }
}
