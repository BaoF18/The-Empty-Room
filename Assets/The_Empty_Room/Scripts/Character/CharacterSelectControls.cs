using TMPro;
using UnityEngine;

namespace TER.Player.Character
{
    /// <summary>
    /// Hooks left and right buttons to the local player's appearance. Assign the label in the Inspector.
    /// </summary>
    public class CharacterSelectControls : MonoBehaviour
    {
        [SerializeField] private TMP_Text nameLabel;

        PlayerCharacterAppearance appearance;

        void OnEnable()
        {
            Attach();
        }

        void OnDisable()
        {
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
        }

        public void ShowPrevious()
        {
            Attach();
            appearance?.ShowPrevious();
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
            UpdateLabel(appearance.CurrentDisplayName);
        }

        void Detach()
        {
            if (appearance != null)
                appearance.AppearanceChanged -= UpdateLabel;

            appearance = null;
        }

        void UpdateLabel(string displayName)
        {
            if (nameLabel != null)
                nameLabel.text = displayName;
        }
    }
}
