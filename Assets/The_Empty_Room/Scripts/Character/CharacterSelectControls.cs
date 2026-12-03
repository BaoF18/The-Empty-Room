using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Player.Character
{
    /// <summary>
    /// Hooks left and right buttons to the local player's appearance. Assign the label in the Inspector.
    /// Automatically fetches owned characters from GET /api/Users/me and disables switching if only 1 is owned.
    /// </summary>
    public class CharacterSelectControls : MonoBehaviour
    {
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;

        PlayerCharacterAppearance appearance;

        void OnEnable()
        {
            if (TER.Auth.AuthManager.Instance != null)
            {
                TER.Auth.AuthManager.Instance.OnOwnedCharactersUpdated += HandleOwnedCharactersUpdated;
                if (TER.Auth.AuthManager.Instance.IsLoggedIn)
                {
                    TER.Auth.AuthManager.Instance.FetchUserProfile();
                }
            }

            Attach();
            RefreshNavigationState();
        }

        void OnDisable()
        {
            if (TER.Auth.AuthManager.Instance != null)
                TER.Auth.AuthManager.Instance.OnOwnedCharactersUpdated -= HandleOwnedCharactersUpdated;

            Detach();
        }

        void Update()
        {
            if (appearance == null)
                Attach();
        }

        public void ShowNext()
        {
            Attach();
            appearance?.ShowNext();
            RefreshNavigationState();
        }

        public void ShowPrevious()
        {
            Attach();
            appearance?.ShowPrevious();
            RefreshNavigationState();
        }

        void Attach()
        {
            PlayerCharacterAppearance local = PlayerCharacterAppearance.Local;
            if (local == appearance)
                return;

            Detach();
            appearance = local;
            if (appearance == null)
                return;

            appearance.AppearanceChanged += UpdateLabel;
            appearance.EnforceOwnedSelection();
            UpdateLabel(appearance.CurrentDisplayName);
            RefreshNavigationState();
        }

        void Detach()
        {
            if (appearance != null)
                appearance.AppearanceChanged -= UpdateLabel;

            appearance = null;
        }

        void HandleOwnedCharactersUpdated()
        {
            if (appearance != null)
            {
                appearance.EnforceOwnedSelection();
                UpdateLabel(appearance.CurrentDisplayName);
            }

            RefreshNavigationState();
        }

        void RefreshNavigationState()
        {
            bool canSwitch = appearance != null && appearance.AllowedCharacterCount > 1;
            if (previousButton != null) previousButton.interactable = canSwitch;
            if (nextButton != null) nextButton.interactable = canSwitch;
        }

        void UpdateLabel(string displayName)
        {
            if (nameLabel != null)
                nameLabel.text = displayName;
            RefreshNavigationState();
        }
    }
}
