using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Vivox;
using UnityEngine;

namespace TER.Voice
{
    public class VivoxManager : MonoBehaviour
    {
        public const int MaxChannelNameLength = 64;
        private const int MaxUgsProfileLength = 30;
        private const int MaxVivoxDisplayNameLength = 63;
        private const int HashSuffixLength = 16;

        public static VivoxManager Instance { get; private set; }

        private string currentChannelName;
        private string pendingChannelName;
        private int loginGeneration;
        private int channelGeneration;

        public bool IsMuted { get; private set; } = false;

        /// <summary>
        /// The active sanitized Vivox channel identifier used consistently for Join, Set3DPosition, and Leave.
        /// </summary>
        public string CurrentChannelName => currentChannelName;

        // Stores the Vivox login DisplayName so PlayerVoiceSync matches local participant speech state.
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

        /// <summary>
        /// Deterministically sanitizes any raw channel name into a Vivox-safe channel identifier:
        /// - Strictly ASCII [a-zA-Z0-9_-]
        /// - Non-empty and at most 64 characters
        /// - Collision-resistant across Unicode/Vietnamese/special-character inputs via SHA-256 hex suffix
        ///   (never uses non-deterministic string.GetHashCode() or Guid.NewGuid()).
        /// </summary>
        public static string SanitizeChannelName(string rawChannelName)
        {
            string input = rawChannelName ?? string.Empty;

            if (input.Length > 0 && input.Length <= MaxChannelNameLength && IsAllVivoxSafeAscii(input))
            {
                return input;
            }

            string hashHex = ComputeSha256HexPrefix(input, HashSuffixLength);
            string asciiPrefix = ExtractSafeAsciiPrefix(input);

            if (string.IsNullOrEmpty(asciiPrefix))
            {
                return "ter_ch_" + hashHex;
            }

            // Guarantee prefix + "_" + 16-char hash fits strictly within MaxChannelNameLength (64).
            int maxPrefixLength = MaxChannelNameLength - 1 - HashSuffixLength;
            if (asciiPrefix.Length > maxPrefixLength)
            {
                asciiPrefix = asciiPrefix.Substring(0, maxPrefixLength).TrimEnd('_', '-');
            }

            if (string.IsNullOrEmpty(asciiPrefix))
            {
                return "ter_ch_" + hashHex;
            }

            return asciiPrefix + "_" + hashHex;
        }

        /// <summary>
        /// Produces a Unity Gaming Services profile name restricted to ASCII [a-zA-Z0-9_-] and <= 30 chars.
        /// </summary>
        public static string SanitizeProfileName(string rawName)
        {
            string input = rawName ?? string.Empty;
            if (input.Length > 0 && input.Length <= MaxUgsProfileLength && IsAllVivoxSafeAscii(input))
            {
                return input;
            }

            string hashHex = ComputeSha256HexPrefix(input, 12);
            string asciiPrefix = ExtractSafeAsciiPrefix(input);
            if (string.IsNullOrEmpty(asciiPrefix))
            {
                return "p_" + hashHex;
            }

            int maxPrefixLength = MaxUgsProfileLength - 1 - hashHex.Length;
            if (asciiPrefix.Length > maxPrefixLength)
            {
                asciiPrefix = asciiPrefix.Substring(0, maxPrefixLength).TrimEnd('_', '-');
            }

            return string.IsNullOrEmpty(asciiPrefix) ? "p_" + hashHex : asciiPrefix + "_" + hashHex;
        }

        /// <summary>
        /// Produces a Vivox-safe LoginOptions.DisplayName (no control chars, <= 63 chars, non-empty).
        /// </summary>
        public static string SanitizeDisplayName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return "Player";
            }

            StringBuilder sb = new StringBuilder(Math.Min(rawName.Length, MaxVivoxDisplayNameLength));
            for (int i = 0; i < rawName.Length && sb.Length < MaxVivoxDisplayNameLength; i++)
            {
                char c = rawName[i];
                if (char.IsControl(c))
                    continue;

                sb.Append(c == ' ' ? '_' : c);
            }

            string result = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(result) ? "Player" : result;
        }

        private static bool IsAllVivoxSafeAscii(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (!IsVivoxSafeAsciiChar(value[i]))
                    return false;
            }

            return true;
        }

        private static bool IsVivoxSafeAsciiChar(char c)
        {
            return (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9')
                || c == '_'
                || c == '-';
        }

        private static string ExtractSafeAsciiPrefix(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            StringBuilder sb = new StringBuilder(Math.Min(value.Length, MaxChannelNameLength));
            bool lastWasSeparator = false;

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                    lastWasSeparator = false;
                }
                else if (c == '_' || c == '-' || char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && !lastWasSeparator)
                    {
                        sb.Append(c == '-' ? '-' : '_');
                        lastWasSeparator = true;
                    }
                }
            }

            return sb.ToString().Trim('_', '-');
        }

        private static string ComputeSha256HexPrefix(string input, int hexLength)
        {
            byte[] utf8Bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
            using SHA256 sha256 = SHA256.Create();
            byte[] hashBytes = sha256.ComputeHash(utf8Bytes);

            int safeLen = Math.Min(hexLength, hashBytes.Length * 2);
            StringBuilder sb = new StringBuilder(safeLen);
            for (int i = 0; i < hashBytes.Length && sb.Length < safeLen; i++)
            {
                sb.Append(hashBytes[i].ToString("x2"));
            }

            return sb.Length > safeLen ? sb.ToString(0, safeLen) : sb.ToString();
        }

        public async void InitializeAndLogin(string username)
        {
            int myGeneration = ++loginGeneration;

            try
            {
                string safeDisplayName = SanitizeDisplayName(username);
                string safeProfile = SanitizeProfileName(username);
                LocalUsername = safeDisplayName;

                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                {
                    InitializationOptions options = new InitializationOptions();
                    options.SetProfile(safeProfile);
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

                LoginOptions loginOptions = new LoginOptions { DisplayName = safeDisplayName };
                await VivoxService.Instance.LoginAsync(loginOptions);

                // If player logged out while LoginAsync was in-flight, immediately roll back the Vivox session.
                if (IsStaleLogin(myGeneration))
                {
                    if (VivoxService.Instance != null && VivoxService.Instance.IsLoggedIn)
                        await VivoxService.Instance.LogoutAsync();
                    LocalUsername = null;
                    return;
                }

                Debug.Log($"[Vivox] Khởi động động cơ thành công: {safeDisplayName}");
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
        public async void JoinPositionalChannel(string rawChannelName)
        {
            string sanitizedChannel = SanitizeChannelName(rawChannelName);
            if (string.IsNullOrEmpty(sanitizedChannel))
                return;

            if (VivoxService.Instance == null || !VivoxService.Instance.IsLoggedIn)
            {
                Debug.LogWarning($"[Vivox] Bỏ qua vào kênh '{sanitizedChannel}' vì Vivox chưa đăng nhập.");
                return;
            }

            // Avoid duplicate join when already connected to or joining this exact channel.
            if (string.Equals(currentChannelName, sanitizedChannel, StringComparison.Ordinal) &&
                VivoxService.Instance.ActiveChannels != null &&
                VivoxService.Instance.ActiveChannels.ContainsKey(sanitizedChannel))
            {
                return;
            }

            if (string.Equals(pendingChannelName, sanitizedChannel, StringComparison.Ordinal))
            {
                return;
            }

            int myChannelGen = ++channelGeneration;
            pendingChannelName = sanitizedChannel;

            try
            {
                // Leave any previously active channel cleanly before joining the new channel.
                if (VivoxService.Instance.ActiveChannels != null && VivoxService.Instance.ActiveChannels.Count > 0)
                {
                    List<string> staleChannels = new List<string>(VivoxService.Instance.ActiveChannels.Keys);
                    for (int i = 0; i < staleChannels.Count; i++)
                    {
                        string oldChannel = staleChannels[i];
                        if (!string.Equals(oldChannel, sanitizedChannel, StringComparison.Ordinal))
                        {
                            try
                            {
                                await VivoxService.Instance.LeaveChannelAsync(oldChannel);
                            }
                            catch (Exception leaveEx)
                            {
                                Debug.LogWarning($"[Vivox] Cảnh báo khi rời kênh cũ '{oldChannel}': {leaveEx.Message}");
                            }
                        }
                    }

                    currentChannelName = string.Empty;
                }

                if (myChannelGen != channelGeneration || VivoxService.Instance == null || !VivoxService.Instance.IsLoggedIn)
                    return;

                // 3D positional audio: 30m audible range, 2m conversational range, 1.0f rolloff, InverseByDistance.
                Channel3DProperties properties = new Channel3DProperties(30, 2, 1.0f, AudioFadeModel.InverseByDistance);

                await VivoxService.Instance.JoinPositionalChannelAsync(
                    sanitizedChannel,
                    ChatCapability.AudioOnly,
                    properties
                );

                if (myChannelGen != channelGeneration)
                {
                    // A leave or newer join superseded this call while JoinPositionalChannelAsync was in-flight.
                    try
                    {
                        if (VivoxService.Instance != null &&
                            VivoxService.Instance.ActiveChannels != null &&
                            VivoxService.Instance.ActiveChannels.ContainsKey(sanitizedChannel))
                        {
                            await VivoxService.Instance.LeaveChannelAsync(sanitizedChannel);
                        }
                    }
                    catch { }
                    return;
                }

                currentChannelName = sanitizedChannel;

                // Ensure local microphone transmits into the active channel.
                await VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.All);

                Debug.Log($"[Vivox] Đã vào kênh Không gian 3D và BẬT TRUYỀN ÂM: {sanitizedChannel}");
            }
            catch (Exception e)
            {
                if (myChannelGen == channelGeneration)
                {
                    currentChannelName = string.Empty;
                }
                Debug.LogError($"[Vivox] Lỗi vào kênh '{sanitizedChannel}': {e.Message}");
            }
            finally
            {
                if (string.Equals(pendingChannelName, sanitizedChannel, StringComparison.Ordinal))
                {
                    pendingChannelName = string.Empty;
                }
            }
        }

        public async void LeaveCurrentChannel()
        {
            channelGeneration++;
            string channelToLeave = currentChannelName;
            currentChannelName = string.Empty;
            pendingChannelName = string.Empty;

            if (VivoxService.Instance == null)
                return;

            try
            {
                if (!string.IsNullOrEmpty(channelToLeave) &&
                    VivoxService.Instance.ActiveChannels != null &&
                    VivoxService.Instance.ActiveChannels.ContainsKey(channelToLeave))
                {
                    await VivoxService.Instance.LeaveChannelAsync(channelToLeave);
                    Debug.Log($"[Vivox] Đã ngắt kết nối kênh: {channelToLeave}");
                }
                else if (VivoxService.Instance.ActiveChannels != null && VivoxService.Instance.ActiveChannels.Count > 0)
                {
                    await VivoxService.Instance.LeaveAllChannelsAsync();
                    Debug.Log("[Vivox] Đã ngắt kết nối toàn bộ kênh đang hoạt động.");
                }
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
            // Invalidate any in-flight InitializeAndLogin or JoinPositionalChannel calls immediately.
            loginGeneration++;
            channelGeneration++;
            pendingChannelName = string.Empty;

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
            if (cameraTransform == null || string.IsNullOrEmpty(currentChannelName)) return;
            if (VivoxService.Instance == null || VivoxService.Instance.ActiveChannels == null) return;
            if (!VivoxService.Instance.ActiveChannels.ContainsKey(currentChannelName)) return;

            try
            {
                VivoxService.Instance.Set3DPosition(cameraTransform.gameObject, currentChannelName);
            }
            catch { }
        }

        public void ToggleMute()
        {
            IsMuted = !IsMuted;

            if (VivoxService.Instance != null)
            {
                if (IsMuted) VivoxService.Instance.MuteInputDevice();
                else VivoxService.Instance.UnmuteInputDevice();
            }

            OnMuteStateChanged?.Invoke(IsMuted);
            Debug.Log($"[Vivox] Trạng thái Mic: {(IsMuted ? "TẮT" : "BẬT")}");
        }
    }
}
