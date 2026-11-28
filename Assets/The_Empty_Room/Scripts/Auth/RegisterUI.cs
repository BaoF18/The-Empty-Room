using UnityEngine;
using UnityEngine.Events;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for the Register panel using TextMeshPro.
    /// Handles registration inputs (Username, Email, Password, Confirm Password) and navigation.
    /// </summary>
    public class RegisterUI : MonoBehaviour
    {
        [Header("UI Message Display")]
        [SerializeField] private TMP_Text messageText;

        [Header("Register Inputs")]
        [SerializeField] private TMP_InputField usernameInput;
        [SerializeField] private TMP_InputField emailInput;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private TMP_InputField confirmPasswordInput;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;
        [SerializeField] private GameObject homePanel;
        [Tooltip("OTP Verification panel to open upon successful registration")]
        [SerializeField] private GameObject otpPanel;

        [Header("Unity Events")]
        public UnityEvent<string> OnRegisterSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        /// <summary>
        /// Action triggered when clicking the Register Button.
        /// </summary>
        public void OnRegisterButtonClicked()
        {
            Debug.Log("[RegisterUI] OnRegisterButtonClicked pressed.");
            string username         = GetUsername();
            string email            = GetEmail();
            string password         = GetPassword();
            string confirmPassword  = GetConfirmPassword();

            // Validate UI inputs (client-side, mirrors API server validation)
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(confirmPassword))
            {
                SetMessage("Please fill in all registration fields.");
                return;
            }

            if (password != confirmPassword)
            {
                SetMessage("Passwords do not match!");
                return;
            }

            if (password.Length < 6)
            {
                SetMessage("Password must be at least 6 characters long.");
                return;
            }

            if (username.Length < 3 || username.Length > 50)
            {
                SetMessage("Username must be between 3 and 50 characters.");
                return;
            }

            if (AuthManager.Instance == null)
            {
                SetMessage("Error: AuthManager instance not found in scene!");
                Debug.LogError("[RegisterUI] AuthManager.Instance is null! Make sure an AuthManager GameObject exists in the scene.");
                return;
            }

            SetMessage("Registering account...");

            AuthManager.Instance.Register(
                username,
                email,
                password,
                onSuccess: successMessage =>
                {
                    SetMessage("Registered successfully! Opening OTP verification...");
                    OnRegisterSuccessEvent?.Invoke(email);

                    // If OtpPanel is wired up, open it and pass the email
                    if (otpPanel != null && otpPanel.TryGetComponent<OtpUI>(out var otpUI))
                    {
                        otpUI.OpenWithEmail(email);
                        gameObject.SetActive(false);
                    }
                    else if (otpPanel != null)
                    {
                        otpPanel.SetActive(true);
                        gameObject.SetActive(false);
                    }
                    else if (homePanel != null)
                    {
                        homePanel.SetActive(true);
                        gameObject.SetActive(false);
                    }
                    else if (loginPanel != null)
                    {
                        loginPanel.SetActive(true);
                        gameObject.SetActive(false);
                    }
                },
                onError: errorMessage =>
                {
                    SetMessage("Error: " + errorMessage);
                    OnErrorEvent?.Invoke(errorMessage);
                }
            );
        }

        /// <summary>
        /// Action triggered when clicking "Go to Login" button.
        /// </summary>
        public void OnGoToLoginButtonClicked()
        {
            Debug.Log("[RegisterUI] OnGoToLoginButtonClicked pressed.");
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning("[RegisterUI] loginPanel reference is null!");
            }
        }

        private void SetMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            Debug.Log($"[RegisterUI] {message}");
        }

        private string GetUsername()        => usernameInput        != null ? usernameInput.text        : string.Empty;
        private string GetEmail()           => emailInput           != null ? emailInput.text           : string.Empty;
        private string GetPassword()        => passwordInput        != null ? passwordInput.text        : string.Empty;
        private string GetConfirmPassword() => confirmPasswordInput != null ? confirmPasswordInput.text : string.Empty;
    }
}
