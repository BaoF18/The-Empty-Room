using System;
using TER.Auth;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Coordinates authentication readiness for the Gift Ticket system across both Multiplayer
    /// and Single-Player scenes by reusing <see cref="AuthManager"/> without coupling to any scene hierarchy.
    /// </summary>
    public static class TicketAuthSessionResolver
    {
        /// <summary>
        /// Returns true when <see cref="AuthManager"/> is active and holds a valid logged-in JWT token.
        /// </summary>
        public static bool IsAlreadySignedIn()
        {
            return AuthManager.Instance != null &&
                   AuthManager.Instance.IsLoggedIn &&
                   !string.IsNullOrWhiteSpace(AuthManager.Instance.Token);
        }

        /// <summary>
        /// Returns the active JWT bearer token, or an empty string when unauthenticated.
        /// </summary>
        public static string GetBearerToken()
        {
            return IsAlreadySignedIn() ? AuthManager.Instance.Token : string.Empty;
        }

        /// <summary>
        /// Returns the active authenticated user ID, or an empty string when unauthenticated.
        /// </summary>
        public static string GetCurrentUserId()
        {
            return IsAlreadySignedIn() ? AuthManager.Instance.UserId : string.Empty;
        }

        /// <summary>
        /// Ensures a persistent <see cref="AuthManager"/> instance exists so Single-Player scenes
        /// can restore saved sessions or perform inline sign-in seamlessly.
        /// </summary>
        public static AuthManager EnsureAuthManagerAvailable()
        {
            if (AuthManager.Instance != null)
                return AuthManager.Instance;

            AuthManager existingInScene = UnityEngine.Object.FindFirstObjectByType<AuthManager>(FindObjectsInactive.Include);
            if (existingInScene != null)
                return existingInScene;

            GameObject hostObject = new GameObject("AuthManager_TicketBootstrap");
            return hostObject.AddComponent<AuthManager>();
        }

        /// <summary>
        /// Attempts to restore a saved 7-day Remember-Me session silently when one exists on disk.
        /// Invokes <paramref name="onReady"/> immediately if already signed in or successfully restored,
        /// or <paramref name="onSignInRequired"/> when interactive login is needed.
        /// </summary>
        public static void TryRestoreSavedSessionIfAvailable(
            bool allowAutoRestore,
            TicketRequestHandle requestHandle,
            Action onReady,
            Action<string> onSignInRequired)
        {
            if (IsAlreadySignedIn())
            {
                onReady?.Invoke();
                return;
            }

            if (!allowAutoRestore)
            {
                onSignInRequired?.Invoke(null);
                return;
            }

            AuthManager authManager = EnsureAuthManagerAvailable();
            if (authManager == null || !authManager.HasPersistedSession())
            {
                onSignInRequired?.Invoke(null);
                return;
            }

            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                onSignInRequired?.Invoke("Không có kết nối mạng để xác thực phiên đăng nhập đã lưu.");
                return;
            }

            authManager.TryRestoreSession(
                _ =>
                {
                    if (requestHandle != null && requestHandle.IsCancelled)
                        return;

                    onReady?.Invoke();
                },
                failureReason =>
                {
                    if (requestHandle != null && requestHandle.IsCancelled)
                        return;

                    onSignInRequired?.Invoke(failureReason);
                });
        }

        /// <summary>
        /// Signs the player in using <see cref="AuthManager.Login"/> and persists the 7-day session.
        /// </summary>
        public static void SignInWithCredentials(
            string usernameOrEmail,
            string password,
            TicketRequestHandle requestHandle,
            Action onSucceeded,
            Action<string> onFailed)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                onFailed?.Invoke("Không có kết nối mạng. Hãy kiểm tra Wi-Fi rồi thử lại.");
                return;
            }

            AuthManager authManager = EnsureAuthManagerAvailable();
            if (authManager == null)
            {
                onFailed?.Invoke("Không thể khởi tạo hệ thống đăng nhập. Vui lòng thử lại.");
                return;
            }

            authManager.Login(
                usernameOrEmail,
                password,
                onSuccess: _ =>
                {
                    if (requestHandle != null && requestHandle.IsCancelled)
                        return;

                    onSucceeded?.Invoke();
                },
                onError: errorMessage =>
                {
                    if (requestHandle != null && requestHandle.IsCancelled)
                        return;

                    onFailed?.Invoke(string.IsNullOrWhiteSpace(errorMessage)
                        ? "Đăng nhập thất bại. Vui lòng kiểm tra lại tài khoản và mật khẩu."
                        : errorMessage);
                },
                onRequiresVerification: (email, message) =>
                {
                    if (requestHandle != null && requestHandle.IsCancelled)
                        return;

                    string verificationNotice = !string.IsNullOrWhiteSpace(message)
                        ? message
                        : $"Tài khoản {email} chưa xác thực email. Vui lòng xác thực tài khoản trước khi đăng nhập.";
                    onFailed?.Invoke(verificationNotice);
                },
                rememberMe: true);
        }
    }
}
