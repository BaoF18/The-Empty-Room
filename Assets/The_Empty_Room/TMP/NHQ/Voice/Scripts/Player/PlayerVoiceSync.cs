using TER.Player.Input;
using TER.Voice;
using UnityEngine;
using Unity.Services.Vivox;
using Unity.Netcode;
using Unity.Collections;
using TMPro;

namespace TER.Player.Core
{
    public class PlayerVoiceSync : NetworkBehaviour
    {
        [Header("3D Voice Settings")]
        [SerializeField] private Transform headCamera;

        [Header("UI Voice & Name Settings")]
        public GameObject speakerIcon;
        public TMP_Text playerNameText;

        // 1. Biến mạng đồng bộ tên người chơi
        public NetworkVariable<FixedString32Bytes> networkPlayerName = new NetworkVariable<FixedString32Bytes>("", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // 2. BIẾN MẠNG MỚI: Đồng bộ trạng thái "đang nói chuyện"
        public NetworkVariable<bool> isTalkingNetwork = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private PlayerInputReader inputReader;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                if (VivoxManager.Instance != null && !string.IsNullOrEmpty(VivoxManager.Instance.LocalUsername))
                {
                    networkPlayerName.Value = VivoxManager.Instance.LocalUsername;
                }
                else
                {
                    networkPlayerName.Value = "Player_" + Random.Range(100, 999);
                }

                if (inputReader != null)
                {
                    inputReader.OnMuteToggleAction += HandleMuteToggle;
                }
            }

            networkPlayerName.OnValueChanged += OnPlayerNameChanged;

            UpdateNameTag(networkPlayerName.Value.ToString());
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner && inputReader != null)
            {
                inputReader.OnMuteToggleAction -= HandleMuteToggle;
            }

            networkPlayerName.OnValueChanged -= OnPlayerNameChanged;
        }

        private void OnPlayerNameChanged(FixedString32Bytes previousValue, FixedString32Bytes newValue)
        {
            UpdateNameTag(newValue.ToString());
        }

        private void UpdateNameTag(string newName)
        {
            if (playerNameText != null && !string.IsNullOrEmpty(newName))
            {
                playerNameText.text = newName;
            }
        }

        private void Update()
        {
            if (speakerIcon == null) return;

            // BƯỚC 1: CHỈ NGƯỜI CHỦ (Owner) MỚI ĐƯỢC CHECK TRẠNG THÁI VÀ BÁO LÊN SERVER
            if (IsOwner)
            {
                bool isCurrentlyTalking = false;

                try
                {
                    if (VivoxService.Instance != null && VivoxService.Instance.ActiveChannels.Count > 0)
                    {
                        string safeName = networkPlayerName.Value.ToString();

                        foreach (var channel in VivoxService.Instance.ActiveChannels.Values)
                        {
                            foreach (var participant in channel)
                            {
                                // Chủ nhân tự check mic của chính mình
                                if (participant.PlayerId == safeName || participant.DisplayName == safeName)
                                {
                                    isCurrentlyTalking = participant.SpeechDetected;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }

                // Nếu trạng thái thay đổi thì gán vào biến mạng (nó sẽ truyền siêu tốc sang máy khác)
                if (isTalkingNetwork.Value != isCurrentlyTalking)
                {
                    isTalkingNetwork.Value = isCurrentlyTalking;
                }
            }

            // BƯỚC 2: TẤT CẢ MỌI MÁY ĐỀU ĐỌC BIẾN MẠNG ĐỂ BẬT/TẮT ICON TRÊN MÀN HÌNH CỦA HỌ
            if (speakerIcon.activeSelf != isTalkingNetwork.Value)
            {
                speakerIcon.SetActive(isTalkingNetwork.Value);
            }
        }

        private void LateUpdate()
        {
            if (!IsOwner || headCamera == null || VivoxManager.Instance == null) return;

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