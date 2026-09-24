using UnityEngine;
using TER.Player.Input; 

namespace TER.TDKHOA.UI
{
    public class SettingMenuController : MonoBehaviour
    {
        [Header("UI References")]
        [Tooltip("Kéo SettingPanel vào đây")]
        [SerializeField] private GameObject settingPanel;

        [Header("Input References")]
        [Tooltip("Kéo Player chứa PlayerInputReader vào đây")]
        [SerializeField] private PlayerInputReader inputReader;

        [Tooltip("Kéo AudioPanel vào đây")]
        [SerializeField] private GameObject AudioPanel;

        private void Start()
        {
            if (settingPanel != null)
            {
                settingPanel.SetActive(false);
            }

            if (AudioPanel != null)
            {
                AudioPanel.SetActive(false);
            } 
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnMenuPressed += ToggleSettingPanel;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnMenuPressed -= ToggleSettingPanel;
            }
        }

        public void OpenSettingPanel()
        {
            if (settingPanel == null) return;

            settingPanel.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void CloseSettingPanel()
        {
            if (settingPanel == null) return;

            settingPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

        }

        public void ToggleSettingPanel()
        {
            if (settingPanel == null) return;

            if (settingPanel.activeSelf || (AudioPanel != null && AudioPanel.activeSelf))
            {
                CloseSettingPanel(); 
            }
            else
            {
                OpenSettingPanel();  
            }
        }

        public void OpenAudioPanel()
        {
            if (AudioPanel == null) return;

            AudioPanel.SetActive(true);
        }

        public void CloseAudioPanel()
        {
            if (AudioPanel == null) return;

            AudioPanel.SetActive(false);

            if (settingPanel != null) settingPanel.SetActive(true);
        }
    }
}