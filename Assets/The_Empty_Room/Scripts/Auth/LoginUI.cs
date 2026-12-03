using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.UI;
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
        [SerializeField] private GameObject enterEmailPanel;
        [Tooltip("OTP Verification panel for unverified accounts")]
        [SerializeField] private GameObject otpPanel;

        [Header("Scene Navigation")]
        [Tooltip("When enabled, successful login loads this scene directly.")]
        [SerializeField] private bool loadSceneOnLoginSuccess = true;
        [SerializeField] private string sceneAfterLogin = "Multiplayer 1";

        [Header("Remember Me / Auto-Login (7 Days)")]
        [Tooltip("Automatically checks for a valid saved session on startup and skips Login if still within 7 days.")]
        [SerializeField] private bool enableAutoLogin = true;
        [Tooltip("Optional Remember Me Toggle. When unassigned, sessions are remembered for 7 days by default.")]
        [SerializeField] private Toggle rememberMeToggle;
        [Tooltip("Optional Login button disabled temporarily while verifying an existing session.")]
        [SerializeField] private Button loginButton;

        [Header("Unity Events")]
        public UnityEvent<string> OnLoginSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        private bool _isCheckingSession;

        private void OnEnable()
        {
            string sessionNotice = AuthManager.ConsumePendingSessionNotice();
            if (!string.IsNullOrWhiteSpace(sessionNotice))
            {
                SetMessage("Error: " + sessionNotice);
            }
        }

        private void Start()
        {
            CheckExistingSession();
        }

        /// <summary>
        /// Checks for a persisted 7-day session on startup and silently enters the Lobby if still valid.
        /// </summary>
        public void CheckExistingSession()
        {
            if (!enableAutoLogin || _isCheckingSession || AuthManager.Instance == null)
                return;

            // Skip silently with zero UI flicker when no saved session exists.
            if (!AuthManager.Instance.IsLoggedIn && !AuthManager.Instance.HasPersistedSession())
                return;

            _isCheckingSession = true;
            SetLoginInteractable(false);
            SetMessage("Đang kiểm tra phiên đăng nhập...");

            AuthManager.Instance.TryRestoreSession(
                onRestored: result =>
                {
                    _isCheckingSession = false;
                    if (this == null) return;

                    NavigateAfterAuthenticated(result, "Auto-Login Successful!");
                },
                onNotRestored: reason =>
                {
                    _isCheckingSession = false;
                    if (this == null) return;

                    SetLoginInteractable(true);
                    SetMessage(string.IsNullOrEmpty(reason) ? string.Empty : reason);
                }
            );
        }

        /// <summary>
        /// Action triggered when clicking the Login Button.
        /// </summary>
        public void OnLoginButtonClicked()
        {
            if (_isCheckingSession)
                return;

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

            bool rememberMe = rememberMeToggle == null || rememberMeToggle.isOn;
            SetMessage("Logging in...");

            AuthManager.Instance.Login(
                usernameOrEmail,
                password,
                onSuccess: result =>
                {
                    NavigateAfterAuthenticated(result, "Login Successful!");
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
                },
                rememberMe: rememberMe
            );
        }

        private void NavigateAfterAuthenticated(AuthResponse result, string statusMessage)
        {
            SetMessage(statusMessage);
            OnLoginSuccessEvent?.Invoke(result != null ? result.id : string.Empty);

            if (loadSceneOnLoginSuccess && !string.IsNullOrWhiteSpace(sceneAfterLogin))
            {
                Debug.Log($"[LoginUI] Loading scene after login: {sceneAfterLogin}");
                GameSceneManager.Load(sceneAfterLogin);
            }
        }

        private void SetLoginInteractable(bool interactable)
        {
            if (loginButton != null) loginButton.interactable = interactable;
            if (usernameOrEmailInput != null) usernameOrEmailInput.interactable = interactable;
            if (passwordInput != null) passwordInput.interactable = interactable;
            if (rememberMeToggle != null) rememberMeToggle.interactable = interactable;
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
