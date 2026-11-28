using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for the ResetPasswordPanel.
    /// Validates the new password and confirmation, submits the reset request, and returns to LoginPanel.
    /// </summary>
    public class ResetPasswordUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_InputField newPasswordField;
        [SerializeField] private TMP_InputField confirmPasswordField;
        [SerializeField] private Button resetButton;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private string defaultInstruction = "Enter your new password and confirm it below.";

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;

        [Header("Unity Events")]
        public UnityEvent OnResetSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        private string _email = string.Empty;
        private string _otpCode = string.Empty;
        private bool _isSubmitting;

        private void OnEnable()
        {
            _isSubmitting = false;
            SetResetButtonInteractable(true);
            ClearPasswordFields();
            SetStatus(defaultInstruction);
        }

        /// <summary>
        /// Opens the ResetPasswordPanel with the verified email and OTP code.
        /// </summary>
        public void OpenWithOtp(string email, string otpCode)
        {
            _email = email != null ? email.Trim() : string.Empty;
            _otpCode = otpCode != null ? otpCode.Trim() : string.Empty;
            gameObject.SetActive(true);
        }

        /// <summary>
        /// Sets the verified email and OTP code (for UnityEvent wiring if opened externally).
        /// </summary>
        public void SetCredentials(string email, string otpCode)
        {
            _email = email != null ? email.Trim() : string.Empty;
            _otpCode = otpCode != null ? otpCode.Trim() : string.Empty;
        }

        /// <summary>
        /// Action triggered when clicking the Reset Button.
        /// </summary>
        public void OnResetButtonClicked()
        {
            if (_isSubmitting) return;

            string newPassword = newPasswordField != null ? newPasswordField.text : string.Empty;
            string confirmPassword = confirmPasswordField != null ? confirmPasswordField.text : string.Empty;

            if (string.IsNullOrWhiteSpace(newPassword) || string.IsNullOrWhiteSpace(confirmPassword))
            {
                SetStatus("Please fill in both password fields.");
                return;
            }

            if (newPassword.Length < 6)
            {
                SetStatus("Password must be at least 6 characters long.");
                return;
            }

            if (newPassword != confirmPassword)
            {
                SetStatus("Passwords do not match!");
                return;
            }

            if (string.IsNullOrEmpty(_email) || string.IsNullOrEmpty(_otpCode))
            {
                SetStatus("Error: Missing verification session. Please restart the password reset flow.");
                return;
            }

            if (AuthManager.Instance == null)
            {
                SetStatus("Error: AuthManager instance not found in scene!");
                Debug.LogError("[ResetPasswordUI] AuthManager.Instance is null! Make sure an AuthManager GameObject exists in the scene.");
                return;
            }

            _isSubmitting = true;
            SetResetButtonInteractable(false);
            SetStatus("Resetting password...");

            AuthManager.Instance.ResetPassword(
                _email,
                _otpCode,
                newPassword,
                onSuccess: successMessage =>
                {
                    _isSubmitting = false;
                    SetResetButtonInteractable(true);
                    SetStatus(successMessage);
                    OnResetSuccessEvent?.Invoke();

                    if (loginPanel != null)
                    {
                        loginPanel.SetActive(true);
                        if (loginPanel.TryGetComponent<LoginUI>(out var loginUI))
                        {
                            string loginNotice = !string.IsNullOrEmpty(successMessage)
                                ? successMessage
                                : "Password reset successfully! Please log in with your new password.";
                            loginUI.ShowStatusMessage(loginNotice);
                        }
                        gameObject.SetActive(false);
                    }
                    else
                    {
                        Debug.LogWarning("[ResetPasswordUI] loginPanel reference is null!");
                    }
                },
                onError: errorMessage =>
                {
                    _isSubmitting = false;
                    SetResetButtonInteractable(true);
                    SetStatus("Error: " + errorMessage);
                    OnErrorEvent?.Invoke(errorMessage);
                }
            );
        }

        private void ClearPasswordFields()
        {
            if (newPasswordField != null) newPasswordField.text = string.Empty;
            if (confirmPasswordField != null) confirmPasswordField.text = string.Empty;
        }

        private void SetResetButtonInteractable(bool interactable)
        {
            if (resetButton != null)
            {
                resetButton.interactable = interactable;
            }
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
            {
                statusText.text = message;
            }
            if (!string.IsNullOrEmpty(message))
            {
                Debug.Log($"[ResetPasswordUI] {message}");
            }
        }
    }
}
