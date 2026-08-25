using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
using PlayFab;
using PlayFab.ClientModels;

namespace TER.PlayFab
{
    /// <summary>
    /// UI Controller for the Forgot Password panel.
    /// Handles the password recovery pipeline via PlayFab API and UI cooldowns.
    /// </summary>
    public class ForgotPasswordUI : MonoBehaviour
    {
        [Header("UI Message Display")]
        [SerializeField] private TMP_Text messageText;

        [Header("Inputs")]
        [SerializeField] private TMP_InputField recoveryEmailInput;

        [Header("Buttons & Interactions")]
        [SerializeField] private Button sendEmailButton;
        [SerializeField] private TMP_Text sendButtonText; // To show "Resend (59s)"
        [SerializeField] private int cooldownSeconds = 60;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;

        [Header("Unity Events")]
        public UnityEvent<string> OnErrorEvent;

        private Coroutine cooldownCoroutine;
        private string originalButtonText;

        private void Start()
        {
            if (sendButtonText != null)
            {
                originalButtonText = sendButtonText.text;
            }
        }

        /// <summary>
        /// Action triggered when clicking "Send Recovery Email" button.
        /// </summary>
        public void OnSendRecoveryEmailButtonClicked()
        {
            string email = GetRecoveryEmail();

            if (string.IsNullOrWhiteSpace(email))
            {
                SetMessage("Please enter your email address.");
                return;
            }

            SetMessage("Sending recovery email...");

            // Temporarily disable button to prevent double-clicking while waiting for API
            if (sendEmailButton != null) sendEmailButton.interactable = false;

            var request = new SendAccountRecoveryEmailRequest
            {
                Email = email,
                TitleId = PlayFabSettings.TitleId
            };

            PlayFabClientAPI.SendAccountRecoveryEmail(request, OnRecoveryEmailSuccess, OnRecoveryEmailError);
        }

        /// <summary>
        /// Action triggered when clicking "Back" button to return to Login.
        /// </summary>
        public void OnBackToLoginButtonClicked()
        {
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);

                // Clear state when leaving
                SetMessage("");
                if (recoveryEmailInput != null) recoveryEmailInput.text = string.Empty;
            }
        }

        private void OnRecoveryEmailSuccess(SendAccountRecoveryEmailResult result)
        {
            SetMessage("Recovery email sent! Please check your inbox.");

            // Start the 60s cooldown timer
            if (cooldownCoroutine != null) StopCoroutine(cooldownCoroutine);
            cooldownCoroutine = StartCoroutine(CooldownTimerCoroutine());
        }

        private void OnRecoveryEmailError(PlayFabError error)
        {
            SetMessage("Error: " + error.ErrorMessage);
            OnErrorEvent?.Invoke(error.ErrorMessage);

            // Re-enable button immediately if API call failed
            if (sendEmailButton != null) sendEmailButton.interactable = true;
        }

        /// <summary>
        /// Handles the UI countdown and disables the button.
        /// </summary>
        private IEnumerator CooldownTimerCoroutine()
        {
            if (sendEmailButton == null || sendButtonText == null) yield break;

            sendEmailButton.interactable = false;

            for (int i = cooldownSeconds; i > 0; i--)
            {
                sendButtonText.text = $"Resend ({i}s)";
                yield return new WaitForSeconds(1f); // Wait for 1 real-time second
            }

            sendButtonText.text = originalButtonText;
            sendEmailButton.interactable = true;
        }

        private void SetMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            Debug.Log($"[ForgotPasswordUI] {message}");
        }

        private string GetRecoveryEmail()
        {
            return recoveryEmailInput != null ? recoveryEmailInput.text : string.Empty;
        }
    }
}