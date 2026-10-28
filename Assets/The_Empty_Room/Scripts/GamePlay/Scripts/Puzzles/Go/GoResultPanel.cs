using System;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Puzzles.Go
{
    public class GoResultPanel : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Button primaryButton;
        [SerializeField] private Button secondaryButton;

        public event Action PrimaryRequested;
        public event Action SecondaryRequested;

        bool showing;

        void Awake()
        {
            if (primaryButton != null)
                primaryButton.onClick.AddListener(RaisePrimary);
            if (secondaryButton != null)
                secondaryButton.onClick.AddListener(RaiseSecondary);

            if (!showing)
                Hide();
        }

        void OnDestroy()
        {
            if (primaryButton != null)
                primaryButton.onClick.RemoveListener(RaisePrimary);
            if (secondaryButton != null)
                secondaryButton.onClick.RemoveListener(RaiseSecondary);
        }

        public void Show()
        {
            showing = true;
            if (root != null)
                root.SetActive(true);
        }

        public void Hide()
        {
            showing = false;
            if (root != null)
                root.SetActive(false);
        }

        void RaisePrimary()
        {
            PrimaryRequested?.Invoke();
        }

        void RaiseSecondary()
        {
            SecondaryRequested?.Invoke();
        }
    }
}
