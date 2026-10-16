using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Puzzles.Go
{
    public class GoStatusLabel : MonoBehaviour
    {
        [SerializeField] private TMP_Text tmpText;
        [SerializeField] private Text uiText;
        [SerializeField] private GameObject root;

        public void Show(string message)
        {
            if (root != null && !root.activeSelf)
                root.SetActive(true);

            if (tmpText != null)
                tmpText.text = message;
            if (uiText != null)
                uiText.text = message;
        }

        public void Hide()
        {
            if (root != null)
                root.SetActive(false);
        }
    }
}
