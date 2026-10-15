using System;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Vivox;
using UnityEngine;

namespace TER.Voice
{
    public class VivoxManager : MonoBehaviour
    {
        public static VivoxManager Instance { get; private set; }

        private string currentChannelName;
        public bool IsMuted { get; private set; } = false;

        // THÊM BIẾN NÀY ĐỂ LƯU TÊN: Giúp NGO biết ai đang nói
        public string LocalUsername { get; private set; }

        public event Action<bool> OnMuteStateChanged;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public async void InitializeAndLogin(string username)
        {
            try
            {
                string safeUsername = username.Replace(" ", "_");
                LocalUsername = safeUsername; // LƯU TÊN LẠI

                InitializationOptions options = new InitializationOptions();
                options.SetProfile(safeUsername);

                await UnityServices.InitializeAsync(options);

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                await VivoxService.Instance.InitializeAsync();

                LoginOptions loginOptions = new LoginOptions { DisplayName = safeUsername };
                await VivoxService.Instance.LoginAsync(loginOptions);

                Debug.Log($"[Vivox] Khởi động động cơ thành công: {safeUsername}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Vivox] Lỗi đăng nhập: {e.Message}");
            }
        }

        // 2. GỌI LÚC VÀO PHÒNG NGO
        public async void JoinPositionalChannel(string roomName)
        {
            if (string.IsNullOrEmpty(roomName)) return;

            try
            {
                currentChannelName = roomName;

                // Tinh chỉnh thông số lan truyền âm thanh chuẩn thực tế
                // Truyền trực tiếp: Audible (30m), Conversational (2m), Rolloff/Fade (1.0f), FadeModel
                Channel3DProperties properties = new Channel3DProperties(30, 2, 1.0f, AudioFadeModel.InverseByDistance);

                await VivoxService.Instance.JoinPositionalChannelAsync(
                    roomName,
                    ChatCapability.AudioOnly,
                    properties
                );

                // [QUAN TRỌNG] THÊM DÒNG NÀY: Ép Vivox truyền giọng nói của mình vào phòng
                await VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.All);

                Debug.Log($"[Vivox] Đã vào kênh Không gian 3D và BẬT TRUYỀN ÂM: {roomName}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Vivox] Lỗi vào kênh: {e.Message}");
            }
        }

        public async void LeaveCurrentChannel()
        {
            if (string.IsNullOrEmpty(currentChannelName)) return;

            try
            {
                await VivoxService.Instance.LeaveChannelAsync(currentChannelName);
                Debug.Log($"[Vivox] Đã ngắt kết nối kênh: {currentChannelName}");
                currentChannelName = "";
            }
            catch (Exception e)
            {
                Debug.LogError($"[Vivox] Lỗi thoát kênh: {e.Message}");
            }
        }

        public void Update3DPosition(Transform cameraTransform)
        {
            if (string.IsNullOrEmpty(currentChannelName)) return;
            if (VivoxService.Instance.ActiveChannels.Count == 0) return;

            try
            {
                VivoxService.Instance.Set3DPosition(cameraTransform.gameObject, currentChannelName);
            }
            catch { }
        }

        public void ToggleMute()
        {
            IsMuted = !IsMuted;

            if (IsMuted) VivoxService.Instance.MuteInputDevice();
            else VivoxService.Instance.UnmuteInputDevice();

            OnMuteStateChanged?.Invoke(IsMuted);
            Debug.Log($"[Vivox] Trạng thái Mic: {(IsMuted ? "TẮT" : "BẬT")}");
        }
    }
}