using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using Unity.Services.Core.Environments;

namespace TER.Services
{
    public class UnityServicesManager : MonoBehaviour
    {
        private static UnityServicesManager _instance;
        public static UnityServicesManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<UnityServicesManager>();
                    if (_instance == null)
                    {
                        GameObject go = new GameObject("UnityServicesManager_Auto");
                        _instance = go.AddComponent<UnityServicesManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        // CỜ CHỐNG KẸT: Đảm bảo không bao giờ gọi đăng nhập 2 lần cùng lúc
        private bool isAuthenticating = false;
        private int authGeneration = 0;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public async Task InitializeAndSignInAsync(string playerName)
        {
            // Nếu đang chạy dở tiến trình đăng nhập, lập tức dừng lại tránh đụng độ
            if (isAuthenticating) return;
            isAuthenticating = true;
            int myGeneration = ++authGeneration;

            try
            {
                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                {
                    var options = new InitializationOptions();
                    options.SetProfile(Guid.NewGuid().ToString().Substring(0, 8));
                    options.SetEnvironmentName("production");
                    await UnityServices.InitializeAsync(options);
                }

                if (myGeneration != authGeneration) return;

                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                    if (myGeneration != authGeneration)
                    {
                        if (AuthenticationService.Instance.IsSignedIn)
                            AuthenticationService.Instance.SignOut(clearCredentials: true);
                        return;
                    }

                    Debug.Log($"[UnityServices] Đăng nhập Unity Cloud thành công! PlayerID: {AuthenticationService.Instance.PlayerId}");

                    string safeName = playerName.Length > 40 ? playerName.Substring(0, 40) : playerName;
                    await AuthenticationService.Instance.UpdatePlayerNameAsync(safeName);
                    if (myGeneration != authGeneration)
                    {
                        if (AuthenticationService.Instance.IsSignedIn)
                            AuthenticationService.Instance.SignOut(clearCredentials: true);
                        return;
                    }

                    Debug.Log($"[UnityServices] Đã đồng bộ tên hiển thị: {safeName}");
                }
                else
                {
                    Debug.Log("[UnityServices] Đã đăng nhập từ trước, bỏ qua bước Sign In.");
                }
            }
            catch (AuthenticationException ex) when (ex.Message.Contains("already signing in"))
            {
                // Bắt gọn lỗi đỏ trong ảnh của ông và ép nó thành cảnh báo nhẹ nhàng
                Debug.LogWarning("[UnityServices] Vivox hoặc tiến trình khác đang ngầm đăng nhập. Bỏ qua lệnh trùng lặp...");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UnityServices] Lỗi: {ex.Message}");
            }
            finally
            {
                // Mở khóa khi xử lý xong (dù thành công hay thất bại)
                isAuthenticating = false;
            }
        }

        /// <summary>
        /// Signs out of Unity Authentication and clears cached credentials so a subsequent login
        /// receives a fresh identity and display name.
        /// </summary>
        public void SignOutCleanly()
        {
            // Invalidate any in-flight InitializeAndSignInAsync call immediately.
            authGeneration++;

            try
            {
                if (UnityServices.State == ServicesInitializationState.Initialized &&
                    AuthenticationService.Instance != null &&
                    AuthenticationService.Instance.IsSignedIn)
                {
                    AuthenticationService.Instance.SignOut(clearCredentials: true);
                    Debug.Log("[UnityServices] Đã đăng xuất Unity Authentication.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityServices] Cảnh báo khi SignOut: {ex.Message}");
            }
            finally
            {
                isAuthenticating = false;
            }
        }
    }
}