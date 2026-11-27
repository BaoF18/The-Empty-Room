using System;
using UnityEngine;

namespace TER.Auth
{
    /// <summary>
    /// Singleton manager for REST-based authentication against the TheEmptyRoom API.
    /// Manages session state (Token, UserID, Username) and delegates HTTP network
    /// operations to AuthHttpClient and configuration to AuthConfig.
    /// </summary>
    public class AuthManager : MonoBehaviour
    {
        // ── Configuration Proxy ──────────────────────────────────────────────
        /// <summary>
        /// Base URL của Backend API. Tự động đọc từ file .env qua AuthConfig.
        /// </summary>
        public static string ApiBaseUrl => AuthConfig.ApiBaseUrl;

        // ── Singleton ────────────────────────────────────────────────────────
        public static AuthManager Instance { get; private set; }

        // ── Session State ────────────────────────────────────────────────────
        public bool   IsLoggedIn { get; private set; }
        public string UserId     { get; private set; }
        public string Username   { get; private set; }
        public string Email      { get; private set; }
        public string Token      { get; private set; }

        // ── Events ───────────────────────────────────────────────────────────
        public event Action<AuthResponse> OnLoginSuccess;
        public event Action<string>       OnRegisterSuccess;
        public event Action<string>       OnAuthError;
        public event Action               OnLoggedOut;

        // ── Lifecycle ────────────────────────────────────────────────────────
        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        // ── Public Authentication APIs ───────────────────────────────────────

        /// <summary>
        /// Registers a new user via POST /api/Auth/register.
        /// On success, the backend sends an OTP verification code to the registered email.
        /// </summary>
        public void Register(
            string username,
            string email,
            string password,
            Action<string> onSuccess = null,
            Action<string> onError   = null)
        {
            var body = new RegisterRequest
            {
                username = username,
                email    = email,
                password = password
            };

            StartCoroutine(AuthHttpClient.PostJson<SimpleApiResponse>(
                $"{ApiBaseUrl}/api/Auth/register",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        string msg = response.GetErrorMessage();
                        Debug.LogError($"[AuthManager] Register failed: {msg}");
                        onError?.Invoke(msg);
                        OnAuthError?.Invoke(msg);
                        return;
                    }

                    string successMsg = !string.IsNullOrEmpty(response.message)
                        ? response.message
                        : "Registration successful. Please check your email for the verification code.";

                    Debug.Log($"[AuthManager] Register successful for {email}: {successMsg}");
                    onSuccess?.Invoke(successMsg);
                    OnRegisterSuccess?.Invoke(successMsg);
                },
                errorMsg =>
                {
                    Debug.LogError($"[AuthManager] Register HTTP error: {errorMsg}");
                    onError?.Invoke(errorMsg);
                    OnAuthError?.Invoke(errorMsg);
                }
            ));
        }

        /// <summary>
        /// Verifies OTP code for account activation via POST /api/Auth/verify-otp.
        /// On success, receives JWT Token and automatically logs the player into the game.
        /// </summary>
        public void VerifyOtp(
            string email,
            string otpCode,
            Action<AuthResponse> onSuccess = null,
            Action<string> onError = null)
        {
            var body = new VerifyOtpRequest
            {
                email   = email,
                otpCode = otpCode,
                purpose = "register"
            };

            StartCoroutine(AuthHttpClient.PostJson<VerifyOtpApiResponse>(
                $"{ApiBaseUrl}/api/Auth/verify-otp",
                body,
                response =>
                {
                    if (!response.success || response.data == null)
                    {
                        string msg = response.GetErrorMessage();
                        Debug.LogError($"[AuthManager] Verify OTP failed: {msg}");
                        onError?.Invoke(msg);
                        OnAuthError?.Invoke(msg);
                        return;
                    }

                    var authResponse = new AuthResponse
                    {
                        id        = response.data.user != null ? response.data.user.id : string.Empty,
                        username  = response.data.user != null ? response.data.user.username : string.Empty,
                        email     = response.data.user != null ? response.data.user.email : email,
                        token     = response.data.token,
                        createdAt = DateTime.UtcNow.ToString("o")
                    };

                    ApplySession(authResponse);
                    Debug.Log($"[AuthManager] OTP verified successfully. User: {Username}, Id: {UserId}");

                    InitializeGameServices(Username);

                    onSuccess?.Invoke(authResponse);
                    OnLoginSuccess?.Invoke(authResponse);
                },
                errorMsg =>
                {
                    Debug.LogError($"[AuthManager] Verify OTP HTTP error: {errorMsg}");
                    onError?.Invoke(errorMsg);
                    OnAuthError?.Invoke(errorMsg);
                }
            ));
        }

        /// <summary>
        /// Resends a verification OTP code to the specified email.
        /// </summary>
        public void ResendVerificationOtp(
            string email,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            var body = new ResendOtpRequest { email = email };

            StartCoroutine(AuthHttpClient.PostJson<SimpleApiResponse>(
                $"{ApiBaseUrl}/api/Auth/resend-verification-otp",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        string msg = response.GetErrorMessage();
                        onError?.Invoke(msg);
                        return;
                    }

                    string successMsg = !string.IsNullOrEmpty(response.message)
                        ? response.message
                        : "Verification code resent successfully!";
                    onSuccess?.Invoke(successMsg);
                },
                errorMsg => onError?.Invoke(errorMsg)
            ));
        }

        /// <summary>
        /// Logs in an existing user via POST /api/Auth/login.
        /// Accepts either a username or email in the usernameOrEmail field.
        /// </summary>
        public void Login(
            string usernameOrEmail,
            string password,
            Action<AuthResponse> onSuccess = null,
            Action<string>       onError   = null)
        {
            var body = new LoginRequest
            {
                usernameOrEmail = usernameOrEmail,
                password        = password
            };

            StartCoroutine(AuthHttpClient.PostJson<AuthApiResponse>(
                $"{ApiBaseUrl}/api/Auth/login",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        string msg = response.GetErrorMessage();
                        Debug.LogError($"[AuthManager] Login failed: {msg}");
                        onError?.Invoke(msg);
                        OnAuthError?.Invoke(msg);
                        return;
                    }

                    ApplySession(response.data);
                    Debug.Log($"[AuthManager] Login successful. Username: {Username}, Id: {UserId}");

                    InitializeGameServices(Username);

                    onSuccess?.Invoke(response.data);
                    OnLoginSuccess?.Invoke(response.data);
                },
                errorMsg =>
                {
                    Debug.LogError($"[AuthManager] Login HTTP error: {errorMsg}");
                    onError?.Invoke(errorMsg);
                    OnAuthError?.Invoke(errorMsg);
                }
            ));
        }

        /// <summary>
        /// Logs out the current user and clears session data.
        /// </summary>
        public void Logout()
        {
            IsLoggedIn = false;
            UserId     = null;
            Username   = null;
            Email      = null;
            Token      = null;

            Debug.Log("[AuthManager] User logged out.");
            OnLoggedOut?.Invoke();
        }

        // ── Private Helpers ──────────────────────────────────────────────────

        private void ApplySession(AuthResponse data)
        {
            IsLoggedIn = true;
            UserId     = data.id;
            Username   = data.username;
            Email      = data.email;
            Token      = data.token;
        }

        private void InitializeGameServices(string playerName)
        {
            try
            {
                TER.Voice.VivoxManager.Instance?.InitializeAndLogin(playerName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthManager] Vivox initialization warning: {ex.Message}");
            }

            try
            {
                _ = TER.Services.UnityServicesManager.Instance?.InitializeAndSignInAsync(playerName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthManager] UGS initialization warning: {ex.Message}");
            }
        }
    }
}
