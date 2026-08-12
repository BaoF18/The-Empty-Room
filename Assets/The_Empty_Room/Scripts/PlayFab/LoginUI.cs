using UnityEngine;
using UnityEngine.Events;
using TMPro;

namespace TER.PlayFab
{
    /// <summary>
    /// UI Controller for the Login panel using TextMeshPro.
    /// Handles login inputs (Username and Password) and navigation to Register or Home panels.
    /// </summary>
    public class LoginUI : MonoBehaviour
    {
        [Header("UI Message Display")]
        [SerializeField] private TMP_Text messageText;

        [Header("Login Inputs")]
        [SerializeField] private TMP_InputField usernameInput;
        [SerializeField] private TMP_InputField passwordInput;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject registerPanel;
        [SerializeField] private GameObject homePanel;

        [Header("Unity Events")]
        public UnityEvent<string> OnLoginSuccessEvent;
        public UnityEvent<string> OnErrorEvent;

        /// <summary>
        /// Action triggered when clicking the Login Button.
        /// </summary>
        public void OnLoginButtonClicked()
        {
            string username = GetUsername();
            string password = GetPassword();

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                SetMessage("Please enter username and password.");
                return;
            }

            SetMessage("Logging in...");

            PlayFabManager.Instance.Login(
                username, 
                password,
                onSuccess: result =>
                {
                    SetMessage("Login Successful!");
                    OnLoginSuccessEvent?.Invoke(result.PlayFabId);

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
        /// Action triggered when clicking "Go to Register" button.
        /// </summary>
        public void OnGoToRegisterButtonClicked()
        {
            if (registerPanel != null)
            {
                registerPanel.SetActive(true);
                gameObject.SetActive(false);
            }
        }

        private void SetMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            Debug.Log($"[LoginUI] {message}");
        }

        private string GetUsername()
        {
            return usernameInput != null ? usernameInput.text : string.Empty;
        }

        private string GetPassword()
        {
            return passwordInput != null ? passwordInput.text : string.Empty;
        }
    }
}
