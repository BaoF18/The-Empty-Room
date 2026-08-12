using UnityEngine;
using UnityEngine.Events;
using TMPro;

namespace TER.PlayFab
{
    /// <summary>
    /// UI Controller for the Home panel using TextMeshPro.
    /// Displays a welcome message and handles Logout navigation back to the login screen.
    /// </summary>
    public class HomeUI : MonoBehaviour
    {
        [Header("UI Displays")]
        [SerializeField] private TMP_Text welcomeText;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;

        [Header("Unity Events")]
        public UnityEvent OnLogoutEvent;

        private void OnEnable()
        {
            UpdateUserDisplay();
        }

        /// <summary>
        /// Updates the welcome text with the logged-in username.
        /// </summary>
        public void UpdateUserDisplay()
        {
            if (PlayFabManager.Instance == null || !PlayFabManager.Instance.IsLoggedIn)
            {
                SetText(welcomeText, "Welcome, Guest");
                return;
            }

            string username = string.IsNullOrEmpty(PlayFabManager.Instance.Username) 
                ? "User" 
                : PlayFabManager.Instance.Username;

            SetText(welcomeText, $"Welcome, {username}");
        }

        /// <summary>
        /// Action triggered when clicking the Logout Button.
        /// </summary>
        public void OnLogoutButtonClicked()
        {
            if (PlayFabManager.Instance != null)
            {
                PlayFabManager.Instance.Logout();
            }

            OnLogoutEvent?.Invoke();

            // Navigate back to Login Panel
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);
            }
        }

        private void SetText(TMP_Text tmpComponent, string textValue)
        {
            if (tmpComponent != null) tmpComponent.text = textValue;
        }
    }
}
