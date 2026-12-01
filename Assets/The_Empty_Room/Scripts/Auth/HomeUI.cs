using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Auth
{
    /// <summary>
    /// UI Controller for the Home panel using TextMeshPro.
    /// Displays a welcome message with the logged-in username and handles Logout navigation.
    /// </summary>
    public class HomeUI : MonoBehaviour
    {
        [Header("UI Displays")]
        [SerializeField] private TMP_Text welcomeText;

        [Header("Panel Navigation")]
        [SerializeField] private GameObject loginPanel;
        [SerializeField] private GameObject storePanel;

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
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                SetText(welcomeText, "Welcome, Guest");
                return;
            }

            string username = string.IsNullOrEmpty(AuthManager.Instance.Username)
                ? "User"
                : AuthManager.Instance.Username;

            SetText(welcomeText, $"Welcome, {username}");
        }

        /// <summary>
        /// Action triggered when clicking the Logout Button.
        /// Clears the JWT token from memory and navigates back to the Login panel.
        /// </summary>
        public void OnLogoutButtonClicked()
        {
            Debug.Log("[HomeUI] OnLogoutButtonClicked pressed.");
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.Logout(() =>
                {
                    if (this == null) return;
                    OnLogoutEvent?.Invoke();
                    NavigateToLoginPanel();
                });
                return;
            }

            OnLogoutEvent?.Invoke();
            NavigateToLoginPanel();
        }

        private void NavigateToLoginPanel()
        {
            // Navigate back to Login Panel
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
                gameObject.SetActive(false);
            }
            else
            {
                Debug.LogWarning("[HomeUI] loginPanel reference is null!");
            }
        }

        public void OnGoToStoreButtonClicked()
        {
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                Debug.LogWarning("[HomeUI] A logged-in user is required to open the store.");
                return;
            }

            if (storePanel == null)
            {
                Debug.LogWarning("[HomeUI] storePanel reference is not assigned.");
                return;
            }

            storePanel.SetActive(true);
            gameObject.SetActive(false);
        }

        [Header("Scene Navigation")]
        [SerializeField] private string multiplayerSceneName = "Multiplayer 1";

        public void OnLoadSceneMultiplayerClicked()
        {
            if (string.IsNullOrWhiteSpace(multiplayerSceneName))
            {
                Debug.LogWarning("[HomeUI] Scene name to load is not specified!");
                return;
            }

            Debug.Log($"[HomeUI] Loading scene: {multiplayerSceneName}");
            GameSceneManager.Load(multiplayerSceneName);
        }

        private void SetText(TMP_Text tmpComponent, string textValue)
        {
            if (tmpComponent != null) tmpComponent.text = textValue;
        }
    }
}
