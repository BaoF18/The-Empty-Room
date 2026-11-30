using System;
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
        [SerializeField] private GameObject enterEmailPanel;
        [Tooltip("OTP Verification panel for unverified accounts")]
        [SerializeField] private GameObject otpPanel;

        [Header("Scene Navigation")]
        [Tooltip("When enabled, successful login loads this scene directly instead of activating homePanel.")]
        [SerializeField] private bool loadSceneOnLoginSuccess = true;
        [SerializeField] private string sceneAfterLogin = "Multiplayer 1";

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

                    if (loadSceneOnLoginSuccess && !string.IsNullOrWhiteSpace(sceneAfterLogin))
                    {
                        Debug.Log($"[LoginUI] Loading scene after login: {sceneAfterLogin}");
                        GameSceneManager.Load(sceneAfterLogin);
                        return;
                    }

                    // Navigate to Home Panel if scene redirect is disabled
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

                    // Route unverified accounts to the OTP verification panel before entering Home
                    if (IsUnverifiedAccountError(errorMessage))
                    {
                        RouteToVerification(usernameOrEmail.Trim());
                    }
                },
                onRequiresVerification: (verifiedEmail, message) =>
                {
                    SetMessage(message);
                    string targetEmail = !string.IsNullOrWhiteSpace(verifiedEmail)
                        ? verifiedEmail.Trim()
                        : usernameOrEmail.Trim();
                    RouteToVerification(targetEmail);
                }
            );
        }

        private void RouteToVerification(string emailCandidate)
        {
            if (otpPanel == null)
            {
                Debug.LogWarning("[LoginUI] otpPanel reference is null!");
                return;
            }

            if (!string.IsNullOrEmpty(emailCandidate) && emailCandidate.Contains("@"))
            {
                if (otpPanel.TryGetComponent<OtpUI>(out var otpUI))
                {
                    otpUI.OpenWithEmail(emailCandidate);
                }
                else
                {
                    otpPanel.SetActive(true);
                }
                gameObject.SetActive(false);
            }
            else
            {
                SetMessage("Account is not verified. Please log in with your email address to verify.");
            }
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
        /// Navigates to the EnterEmailPanel.
        /// </summary>
        public void OnForgotPasswordButtonClicked()
        {
            Debug.Log("[LoginUI] OnForgotPasswordButtonClicked pressed.");
            if (enterEmailPanel != null)
            {
                enterEmailPanel.SetActive(true);
                gameObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning("[LoginUI] enterEmailPanel reference is null!");
            }
        }

        private static bool IsUnverifiedAccountError(string errorMessage)
        {
            if (string.IsNullOrEmpty(errorMessage)) return false;

            return errorMessage.IndexOf("verify", StringComparison.OrdinalIgnoreCase) >= 0
                || errorMessage.IndexOf("verifi", StringComparison.OrdinalIgnoreCase) >= 0
                || errorMessage.IndexOf("kích hoạt", StringComparison.OrdinalIgnoreCase) >= 0
                || errorMessage.IndexOf("xác minh", StringComparison.OrdinalIgnoreCase) >= 0
                || errorMessage.IndexOf("xác thực", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Displays a status message on the Login panel (e.g., after password reset).
        /// </summary>
        public void ShowStatusMessage(string message)
        {
            SetMessage(message);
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
