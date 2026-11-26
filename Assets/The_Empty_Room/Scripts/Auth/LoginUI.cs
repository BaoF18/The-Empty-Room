using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for the Login panel using TextMeshPro.
    /// Handles login inputs (Username or Email, and Password) and navigation to Register or Home panels.
    /// </summary>
    public class LoginUI : MonoBehaviour
    {
        [Header("UI Message Display")]
        [SerializeField] private TMP_Text messageText;

        [Header("Login Inputs")]
        [FormerlySerializedAs("usernameInput")]
        [SerializeField] private TMP_InputField usernameOrEmailInput;
        [SerializeField] private TMP_InputField passwordInput;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject registerPanel;
        [SerializeField] private GameObject homePanel;
        [Tooltip("OTP Verification panel for unverified accounts")]
        [SerializeField] private OtpUI otpPanel;

        [Header("External Links")]
        [Tooltip("Direct URL to the game's website forgot password page. If left blank, defaults to {AuthConfig.WebsiteUrl}/login?forgot=true")]
        [SerializeField] private string customForgotPasswordUrl = "";

        [Header("Unity Events")]
        public UnityEvent<string> OnLoginSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        /// <summary>
        /// Action triggered when clicking the Login Button.
        /// </summary>
        public void OnLoginButtonClicked()
        {
            Debug.Log("[LoginUI] OnLoginButtonClicked pressed.");
            string usernameOrEmail = GetUsernameOrEmail();
            string password        = GetPassword();

            if (string.IsNullOrWhiteSpace(usernameOrEmail) || string.IsNullOrWhiteSpace(password))
            {
                SetMessage("Please enter your username/email and password.");
                return;
            }

            if (AuthManager.Instance == null)
            {
                SetMessage("Error: AuthManager instance not found in scene!");
                Debug.LogError("[LoginUI] AuthManager.Instance is null! Make sure an AuthManager GameObject exists in the scene.");
                return;
            }

            SetMessage("Logging in...");

            AuthManager.Instance.Login(
                usernameOrEmail,
                password,
                onSuccess: result =>
                {
                    SetMessage("Login Successful!");
                    OnLoginSuccessEvent?.Invoke(result.id);

                    // Navigate to Home Panel if configured
                    if (homePanel != null)
                    {
                        homePanel.SetActive(true);
                        gameObject.SetActive(false);
                    }
                },
                onError: errorMessage =>
                {
                    SetMessage("Error: " + errorMessage);
                    OnErrorEvent?.Invoke(errorMessage);

                    // If account is unverified, seamlessly route to OTP panel
                    if (otpPanel != null && (errorMessage.ToLower().Contains("kích hoạt") || errorMessage.ToLower().Contains("verifi")))
                    {
                        string input = usernameOrEmail.Trim();
                        if (input.Contains("@"))
                        {
                            otpPanel.OpenWithEmail(input);
                        }
                    }
                }
            );
        }

        /// <summary>
        /// Action triggered when clicking "Go to Register" button.
        /// </summary>
        public void OnGoToRegisterButtonClicked()
        {
            Debug.Log("[LoginUI] OnGoToRegisterButtonClicked pressed.");
            if (registerPanel != null)
            {
                registerPanel.SetActive(true);
                gameObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning("[LoginUI] registerPanel reference is null!");
            }
        }

        /// <summary>
        /// Action triggered when clicking "Forgot Password" button.
        /// Opens the website reset password page in the player's default web browser.
        /// </summary>
        public void OnForgotPasswordButtonClicked()
        {
            Debug.Log("[LoginUI] OnForgotPasswordButtonClicked pressed.");

            string targetUrl = !string.IsNullOrWhiteSpace(customForgotPasswordUrl)
                ? customForgotPasswordUrl.Trim()
                : $"{AuthConfig.WebsiteUrl}/login?forgot=true";

            Debug.Log($"[LoginUI] Opening browser to: {targetUrl}");
            Application.OpenURL(targetUrl);
        }

        private void SetMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            Debug.Log($"[LoginUI] {message}");
        }

        private string GetUsernameOrEmail()
        {
            return usernameOrEmailInput != null ? usernameOrEmailInput.text : string.Empty;
        }

        private string GetPassword()
        {
            return passwordInput != null ? passwordInput.text : string.Empty;
        }
    }
}
