using System;
using System.Threading.Tasks;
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
        private int loginGeneration;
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
            int myGeneration = ++loginGeneration;

            try
            {
                string safeUsername = string.IsNullOrWhiteSpace(username) ? "Player" : username.Replace(" ", "_");
                LocalUsername = safeUsername;

                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                {
                    InitializationOptions options = new InitializationOptions();
                    options.SetProfile(safeUsername);
                    await UnityServices.InitializeAsync(options);
                }

                if (IsStaleLogin(myGeneration)) return;

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                if (IsStaleLogin(myGeneration))
                {
                    if (AuthenticationService.Instance.IsSignedIn)
                        AuthenticationService.Instance.SignOut(clearCredentials: true);
                    return;
                }

                await VivoxService.Instance.InitializeAsync();
                if (IsStaleLogin(myGeneration)) return;

                if (VivoxService.Instance.IsLoggedIn)
                {
                    await VivoxService.Instance.LogoutAsync();
                }

                if (IsStaleLogin(myGeneration)) return;

                LoginOptions loginOptions = new LoginOptions { DisplayName = safeUsername };
                await VivoxService.Instance.LoginAsync(loginOptions);

                // If player logged out while LoginAsync was in-flight, immediately roll back the Vivox session.
                if (IsStaleLogin(myGeneration))
                {
                    if (VivoxService.Instance != null && VivoxService.Instance.IsLoggedIn)
                        await VivoxService.Instance.LogoutAsync();
                    LocalUsername = null;
                    return;
                }

                Debug.Log($"[Vivox] Khởi động động cơ thành công: {safeUsername}");
            }
            catch (Exception e)
            {
                if (myGeneration == loginGeneration)
                    Debug.LogError($"[Vivox] Lỗi đăng nhập: {e.Message}");
            }
        }

        private bool IsStaleLogin(int expectedGeneration)
        {
            if (expectedGeneration != loginGeneration)
                return true;

            if (TER.Auth.AuthManager.Instance != null && !TER.Auth.AuthManager.Instance.IsLoggedIn)
                return true;

            return false;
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

        /// <summary>
        /// Leaves all active Vivox voice channels, restores mic mute state, and logs out of Vivox cleanly.
        /// Safe to await during player logout before changing scenes.
        /// </summary>
        public async Task LogoutAndDisconnectAsync()
        {
            // Invalidate any in-flight InitializeAndLogin call immediately.
            loginGeneration++;

            try
            {
                if (VivoxService.Instance != null)
                {
                    if (VivoxService.Instance.ActiveChannels != null && VivoxService.Instance.ActiveChannels.Count > 0)
                    {
                        await VivoxService.Instance.LeaveAllChannelsAsync();
                    }

                    if (IsMuted)
                    {
                        VivoxService.Instance.UnmuteInputDevice();
                    }

                    if (VivoxService.Instance.IsLoggedIn)
                    {
                        await VivoxService.Instance.LogoutAsync();
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Vivox] Cảnh báo khi đăng xuất Vivox: {e.Message}");
            }
            finally
            {
                currentChannelName = string.Empty;
                LocalUsername = null;
                IsMuted = false;
                OnMuteStateChanged?.Invoke(false);
                Debug.Log("[Vivox] Đã ngắt kết nối toàn bộ kênh và đăng xuất Vivox.");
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