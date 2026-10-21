using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;
using Unity.Netcode;

namespace TER.TDKHOA.UI
{
    public class SettingMenuController : MonoBehaviour
    {
        [Header("UI References")]
        [Tooltip("Kéo SettingPanel vào đây")]
        [SerializeField] private GameObject settingPanel;

        /*
        [Header("Input References")]
        [Tooltip("Kéo Player chứa PlayerInputReader vào đây")]
        [SerializeField] private PlayerInputReader inputReader;
        */


        [Tooltip("Kéo AudioPanel vào đây")]
        [SerializeField] private GameObject AudioPanel;

        [Tooltip("Kéo ControlPanel vào đây")]
        [SerializeField] private GameObject controlPanel;

        private PlayerInputReader inputReader;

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

            if (controlPanel != null)
                controlPanel.SetActive(false);

            FindAndBindLocalPlayerInput();
        }

        private void FindAndBindLocalPlayerInput()
        {
            // Nếu đang chạy Multiplayer
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                var players = FindObjectsByType<PlayerInputReader>(FindObjectsSortMode.None);
                foreach (var reader in players)
                {
                    var netObj = reader.GetComponent<NetworkObject>();
                    // Chỉ bắt đúng input của nhân vật do mình sở hữu (IsOwner)
                    if (netObj != null && netObj.IsOwner)
                    {
                        inputReader = reader;
                        break;
                    }
                }
            }
            else // Nếu chơi Single-player (Offline) thì tìm bình thường
            {
                inputReader = FindFirstObjectByType<PlayerInputReader>();
            }

            // Đăng ký sự kiện sau khi đã tìm thấy inputReader
            if (inputReader != null)
            {
                inputReader.OnMenuPressed += ToggleSettingPanel;
            }
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnMenuPressed -= ToggleSettingPanel; 
                inputReader.OnMenuPressed += ToggleSettingPanel;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnMenuPressed -= ToggleSettingPanel;
            }

            if (!PlayerInteractionLock.IsBusy)
                PlayerCameraController.LookLocked = false;
        }

        public void OpenSettingPanel()
        {
            if (settingPanel == null) return;

            settingPanel.SetActive(true);
            PlayerCameraController.LookLocked = true;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void CloseSettingPanel()
        {
            if (settingPanel == null) return;

            settingPanel.SetActive(false);
            if (AudioPanel != null) AudioPanel.SetActive(false);
            if (controlPanel != null) controlPanel.SetActive(false);

            if (PlayerInteractionLock.IsBusy)
                return;

            PlayerCameraController.LookLocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void ToggleSettingPanel()
        {
            if (settingPanel == null) return;

            if (settingPanel.activeSelf
                || (AudioPanel != null && AudioPanel.activeSelf)
                || (controlPanel != null && controlPanel.activeSelf))
            {
                PlayerInteractionLock.ConsumeEscape();
                CloseSettingPanel();
                return;
            }

            if (PlayerInteractionLock.IsBusy)
                return;

            OpenSettingPanel();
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

        public void OpenControlPanel()
        {
            if (controlPanel == null) return;

            if (AudioPanel != null) AudioPanel.SetActive(false);
            controlPanel.SetActive(true);
        }

        public void CloseControlPanel()
        {
            if (controlPanel == null) return;

            controlPanel.SetActive(false);
            if (settingPanel != null) settingPanel.SetActive(true);
        }
    }
}
