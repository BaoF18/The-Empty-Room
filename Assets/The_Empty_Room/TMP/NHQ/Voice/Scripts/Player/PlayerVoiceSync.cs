using Photon.Pun;
using TER.Player.Input; 
using TER.Voice;
using UnityEngine;
using Unity.Services.Vivox;

namespace TER.Player.Core
{
    public class PlayerVoiceSync : MonoBehaviourPun
    {
        [Header("3D Voice Settings")]
        [SerializeField] private Transform headCamera;

        [Header("UI Voice Settings")]
        [Tooltip("SpeakerIcon")]
        
        public GameObject speakerIcon;
        private PlayerInputReader inputReader;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();

            if (photonView.IsMine && inputReader != null)
            {
                inputReader.OnMuteToggleAction += HandleMuteToggle;
            }
        }

        private void OnDestroy()
        {
            if (photonView.IsMine && inputReader != null)
            {
                inputReader.OnMuteToggleAction -= HandleMuteToggle;
            }
        }

        private void Update()
        {
            if (speakerIcon == null || photonView.Owner == null) return;

            bool isTalking = false;

            try
            {
                if (VivoxService.Instance != null && VivoxService.Instance.ActiveChannels.Count > 0)
                {
                    string safeName = photonView.Owner.NickName.Replace(" ", "_");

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
            if (!photonView.IsMine || headCamera == null || VivoxManager.Instance == null) return;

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