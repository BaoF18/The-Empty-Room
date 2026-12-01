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
            PostSimple(
                "register",
                new RegisterRequest { username = username, email = email, password = password },
                "Register",
                "Registration successful. Please check your email for the verification code.",
                msg =>
                {
                    onSuccess?.Invoke(msg);
                    OnRegisterSuccess?.Invoke(msg);
                },
                onError
            );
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
            var body = new VerifyOtpRequest { email = email, otpCode = otpCode, purpose = "register" };

            StartCoroutine(AuthHttpClient.PostJson<VerifyOtpApiResponse>(
                $"{ApiBaseUrl}/api/Auth/verify-otp",
                body,
                response =>
                {
                    if (!response.success || response.data == null)
                    {
                        HandleAuthError("Verify OTP", response.GetErrorMessage(), onError);
                        return;
                    }

                    var user = response.data.user;
                    var authResponse = new AuthResponse
                    {
                        id        = user != null ? user.id : string.Empty,
                        username  = user != null ? user.username : string.Empty,
                        email     = user != null ? user.email : email,
                        token     = response.data.token,
                        createdAt = DateTime.UtcNow.ToString("o")
                    };

                    CompleteAuthSession(authResponse, "OTP verified", onSuccess);
                },
                errorMsg => HandleAuthError("Verify OTP HTTP", errorMsg, onError)
            ));
        }

        /// <summary>
        /// Verifies a password-reset OTP code via POST /api/Auth/verify-otp.
        /// Returns the issued ResetToken (or empty string if legacy) on success.
        /// </summary>
        public void VerifyResetPasswordOtp(
            string email,
            string otpCode,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            var body = new VerifyOtpRequest { email = email, otpCode = otpCode, purpose = "reset_password" };

            StartCoroutine(AuthHttpClient.PostJson<VerifyOtpApiResponse>(
                $"{ApiBaseUrl}/api/Auth/verify-otp",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        HandleAuthError("Verify reset OTP", response.GetErrorMessage(), onError);
                        return;
                    }

                    string resetToken = response.data != null ? response.data.resetToken : string.Empty;
                    Debug.Log($"[AuthManager] Reset password OTP verified for {email}.");
                    onSuccess?.Invoke(resetToken);
                },
                errorMsg => HandleAuthError("Verify reset OTP HTTP", errorMsg, onError)
            ));
        }

        /// <summary>
        /// Resends a password-reset OTP code via POST /api/Auth/resend-forgot-password-otp.
        /// </summary>
        public void ResendForgotPasswordOtp(
            string email,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            PostSimple(
                "resend-forgot-password-otp",
                new ResendOtpRequest { email = email },
                "Resend forgot-password OTP",
                "If the email is registered, a new OTP has been sent.",
                onSuccess,
                onError,
                invokeGlobalErrorEvent: false
            );
        }

        /// <summary>
        /// Resends a verification OTP code to the specified email.
        /// </summary>
        public void ResendVerificationOtp(
            string email,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            PostSimple(
                "resend-verification-otp",
                new ResendOtpRequest { email = email },
                "Resend OTP",
                "Verification code resent successfully!",
                onSuccess,
                onError,
                invokeGlobalErrorEvent: false
            );
        }

        /// <summary>
        /// Requests a password reset OTP for the specified email via POST /api/Auth/forgot-password.
        /// </summary>
        public void ForgotPassword(
            string email,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            PostSimple(
                "forgot-password",
                new ForgotPasswordRequest { email = email },
                "ForgotPassword",
                "If the email is registered, an OTP has been sent.",
                onSuccess,
                onError
            );
        }

        /// <summary>
        /// Resets the user's password using a verified OTP via POST /api/Auth/reset-password.
        /// </summary>
        public void ResetPassword(
            string email,
            string resetTokenOrOtp,
            string newPassword,
            Action<string> onSuccess = null,
            Action<string> onError = null)
        {
            PostSimple(
                "reset-password",
                new ResetPasswordRequest
                {
                    email       = email,
                    resetToken  = resetTokenOrOtp,
                    otpCode     = resetTokenOrOtp,
                    newPassword = newPassword
                },
                "ResetPassword",
                "Password has been reset successfully.",
                onSuccess,
                onError
            );
        }

        /// <summary>
        /// Logs in an existing user via POST /api/Auth/login.
        /// Accepts either a username or email in the usernameOrEmail field.
        /// </summary>
        public void Login(
            string usernameOrEmail,
            string password,
            Action<AuthResponse> onSuccess = null,
            Action<string>       onError   = null,
            Action<string, string> onRequiresVerification = null)
        {
            var body = new LoginRequest { usernameOrEmail = usernameOrEmail, password = password };

            StartCoroutine(AuthHttpClient.PostJson<AuthApiResponse>(
                $"{ApiBaseUrl}/api/Auth/login",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        string msg = response.GetErrorMessage();
                        if (response.requiresVerification && onRequiresVerification != null)
                        {
                            Debug.LogWarning($"[AuthManager] Login requires email verification for {response.email}.");
                            onRequiresVerification.Invoke(response.email, msg);
                            return;
                        }

                        HandleAuthError("Login", msg, onError);
                        return;
                    }

                    CompleteAuthSession(response.data, "Login", onSuccess);
                },
                errorMsg => HandleAuthError("Login HTTP", errorMsg, onError)
            ));
        }

        /// <summary>
        /// Logs out the current user, cancels in-flight auth coroutines, and clears local auth session data.
        /// </summary>
        public void Logout()
        {
            StopAllCoroutines();

            IsLoggedIn = false;
            UserId     = null;
            Username   = null;
            Email      = null;
            Token      = null;

            // Remove any locally persisted auth keys without wiping player audio/control settings.
            PlayerPrefs.DeleteKey("Auth_Token");
            PlayerPrefs.DeleteKey("Auth_Username");
            PlayerPrefs.DeleteKey("Auth_UserId");
            PlayerPrefs.Save();

            Debug.Log("[AuthManager] User logged out & auth session cleared.");
            OnLoggedOut?.Invoke();
        }

        // ── Private Helpers ──────────────────────────────────────────────────

        private void PostSimple(
            string endpoint,
            object body,
            string actionName,
            string fallbackSuccessMsg,
            Action<string> onSuccess,
            Action<string> onError,
            bool invokeGlobalErrorEvent = true)
        {
            StartCoroutine(AuthHttpClient.PostJson<SimpleApiResponse>(
                $"{ApiBaseUrl}/api/Auth/{endpoint}",
                body,
                response =>
                {
                    if (!response.success)
                    {
                        HandleAuthError(actionName, response.GetErrorMessage(), onError, invokeGlobalErrorEvent);
                        return;
                    }

                    string successMsg = !string.IsNullOrEmpty(response.message)
                        ? response.message
                        : fallbackSuccessMsg;

                    Debug.Log($"[AuthManager] {actionName} succeeded: {successMsg}");
                    onSuccess?.Invoke(successMsg);
                },
                errorMsg => HandleAuthError($"{actionName} HTTP", errorMsg, onError, invokeGlobalErrorEvent)
            ));
        }

        private void CompleteAuthSession(AuthResponse authResponse, string actionName, Action<AuthResponse> onSuccess)
        {
            ApplySession(authResponse);
            Debug.Log($"[AuthManager] {actionName} successful. Username: {Username}, Id: {UserId}");

            InitializeGameServices(Username);

            onSuccess?.Invoke(authResponse);
            OnLoginSuccess?.Invoke(authResponse);
        }

        private void HandleAuthError(string actionName, string message, Action<string> onError, bool invokeGlobalEvent = true)
        {
            Debug.LogError($"[AuthManager] {actionName} failed: {message}");
            onError?.Invoke(message);
            if (invokeGlobalEvent)
            {
                OnAuthError?.Invoke(message);
            }
        }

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
