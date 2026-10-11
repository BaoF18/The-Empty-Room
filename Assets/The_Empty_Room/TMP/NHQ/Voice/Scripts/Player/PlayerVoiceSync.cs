using TER.Player.Input;
using TER.Voice;
using UnityEngine;
using Unity.Services.Vivox;

namespace TER.Player.Core
{
    // Đã đổi từ MonoBehaviourPun thành MonoBehaviour
    public class PlayerVoiceSync : MonoBehaviour
    {
        [Header("3D Voice Settings")]
        [SerializeField] private Transform headCamera;

        [Header("UI Voice Settings")]
        [Tooltip("SpeakerIcon")]
        public GameObject speakerIcon;

        [Header("Network/Identity Placeholder")]
        [Tooltip("Đánh dấu đây là nhân vật của máy mình (Local Player)")]
        public bool isLocalPlayer = true;
        [Tooltip("Tên hiển thị để Vivox nhận diện người đang nói")]
        public string playerName = "Player";

        private PlayerInputReader inputReader;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();

            // Thay thế photonView.IsMine bằng isLocalPlayer
            if (isLocalPlayer && inputReader != null)
            {
                inputReader.OnMuteToggleAction += HandleMuteToggle;
            }
        }

        private void OnDestroy()
        {
            if (isLocalPlayer && inputReader != null)
            {
                inputReader.OnMuteToggleAction -= HandleMuteToggle;
            }
        }

        private void Update()
        {
            // Xóa điều kiện check photonView.Owner
            if (speakerIcon == null) return;

            bool isTalking = false;

            try
            {
                if (VivoxService.Instance != null && VivoxService.Instance.ActiveChannels.Count > 0)
                {
                    // Lấy tên từ biến độc lập thay vì Photon
                    string safeName = playerName.Replace(" ", "_");

                    foreach (var channel in VivoxService.Instance.ActiveChannels.Values)
                    {
                        foreach (var participant in channel)
                        {
                            if (participant.PlayerId == safeName || participant.DisplayName == safeName)
                            {
                                isTalking = participant.SpeechDetected;
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            if (speakerIcon.activeSelf != isTalking)
            {
                speakerIcon.SetActive(isTalking);
            }
        }

        private void LateUpdate()
        {
            // Thay thế photonView.IsMine bằng isLocalPlayer
            if (!isLocalPlayer || headCamera == null || VivoxManager.Instance == null) return;

            VivoxManager.Instance.Update3DPosition(headCamera);
        }

        private void HandleMuteToggle()
        {
            if (VivoxManager.Instance != null)
            {
                VivoxManager.Instance.ToggleMute();
            }
        }
    }
}