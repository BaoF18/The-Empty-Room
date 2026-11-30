using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for the EnterEmailPanel (Forgot Password email entry).
    /// Handles email validation, sending a forgot-password OTP request, and returning to LoginPanel.
    /// </summary>
    public class EnterEmailUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_InputField emailField;
        [SerializeField] private Button sendButton;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private string defaultInstruction = "Enter your registered email address and click Send to receive a reset code.";

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;
        [Tooltip("OTP panel to open in Reset Password mode after the email request succeeds.")]
        [SerializeField] private GameObject otpPanel;
        [Tooltip("Optional fallback panel if otpPanel is not assigned.")]
        [SerializeField] private GameObject nextPanel;

        [Header("Unity Events")]
        public UnityEvent<string> OnSendSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        private bool _isSending;

        private void OnEnable()
        {
            _isSending = false;
            SetSendButtonInteractable(true);
            SetStatus(defaultInstruction);
        }

        /// <summary>
        /// Action triggered when clicking the Send Button.
        /// </summary>
        public void OnSendButtonClicked()
        {
            if (_isSending) return;

            string email = emailField != null ? emailField.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
            {
                SetStatus("Please enter a valid email address.");
                return;
            }

            if (AuthManager.Instance == null)
            {
                SetStatus("Error: AuthManager instance not found in scene!");
                Debug.LogError("[EnterEmailUI] AuthManager.Instance is null! Make sure an AuthManager GameObject exists in the scene.");
                return;
            }

            _isSending = true;
            SetSendButtonInteractable(false);
            SetStatus("Sending reset code...");

            AuthManager.Instance.ForgotPassword(
                email,
                onSuccess: successMessage =>
                {
                    _isSending = false;
                    SetSendButtonInteractable(true);
                    SetStatus(successMessage);
                    OnSendSuccessEvent?.Invoke(email);

                    if (otpPanel != null)
                    {
                        if (otpPanel.TryGetComponent<OtpUI>(out var otpUI))
                        {
                            otpUI.OpenForPasswordReset(email);
                        }
                        else
                        {
                            otpPanel.SetActive(true);
                        }
                        gameObject.SetActive(false);
                    }
                    else if (nextPanel != null)
                    {
                        if (nextPanel.TryGetComponent<OtpUI>(out var nextOtp))
                        {
                            nextOtp.OpenForPasswordReset(email);
                        }
                        else
                        {
                            nextPanel.SetActive(true);
                        }
                        gameObject.SetActive(false);
                    }
                },
                onError: errorMessage =>
                {
                    _isSending = false;
                    SetSendButtonInteractable(true);
                    SetStatus("Error: " + errorMessage);
                    OnErrorEvent?.Invoke(errorMessage);
                }
            );
        }

        /// <summary>
        /// Action triggered when clicking the Login Button to return to the Login panel.
        /// </summary>
        public void OnLoginButtonClicked()
        {
            Debug.Log("[EnterEmailUI] OnLoginButtonClicked pressed.");
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning("[EnterEmailUI] loginPanel reference is null!");
            }
        }

        private void SetSendButtonInteractable(bool interactable)
        {
            if (sendButton != null)
            {
                sendButton.interactable = interactable;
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
                Debug.Log($"[EnterEmailUI] {message}");
            }
        }
    }
}
