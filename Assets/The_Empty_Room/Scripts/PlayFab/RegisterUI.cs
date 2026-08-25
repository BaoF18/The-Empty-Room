using UnityEngine;
using UnityEngine.Events;
using TMPro;

namespace TER.PlayFab
{
    /// <summary>
    /// UI Controller for the Register panel using TextMeshPro.
    /// Handles registration inputs (Email, Username, Password, Confirm Password) and navigation.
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

        [Header("Unity Events")]
        public UnityEvent<string> OnRegisterSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        /// <summary>
        /// Action triggered when clicking the Register Button.
        /// </summary>
        public void OnRegisterButtonClicked()
        {
            string username = GetUsername();
            string email = GetEmail();
            string password = GetPassword();
            string confirmPassword = GetConfirmPassword();

            // Validate UI inputs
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

            if (username.Length < 3 || username.Length > 20)
            {
                SetMessage("Username must be between 3 and 20 characters.");
                return;
            }

            SetMessage("Registering account...");

            PlayFabManager.Instance.Register(
                username, 
                email, 
                password,
                onSuccess: result =>
                {
                    SetMessage("Registered & Logged in successfully!");
                    OnRegisterSuccessEvent?.Invoke(result.PlayFabId);

                    // Navigate to Home Panel if configured
                    if (homePanel != null)
                    {
                        homePanel.SetActive(true);
                        gameObject.SetActive(false);
                    }
                },
                onError: error =>
                {
                    SetMessage("Error: " + error.ErrorMessage);
                    OnErrorEvent?.Invoke(error.ErrorMessage);
                }
            );
        }

        /// <summary>
        /// Action triggered when clicking "Go to Login" button.
        /// </summary>
        public void OnGoToLoginButtonClicked()
        {
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);
            }
        }

        private void SetMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            Debug.Log($"[RegisterUI] {message}");
        }

        private string GetUsername()
        {
            return usernameInput != null ? usernameInput.text : string.Empty;
        }

        private string GetEmail()
        {
            return emailInput != null ? emailInput.text : string.Empty;
        }

        private string GetPassword()
        {
            return passwordInput != null ? passwordInput.text : string.Empty;
        }

        private string GetConfirmPassword()
        {
            return confirmPasswordInput != null ? confirmPasswordInput.text : string.Empty;
        }
    }
}
