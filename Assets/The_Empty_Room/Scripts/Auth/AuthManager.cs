using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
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

        private const float HeartbeatIntervalSeconds = 30f;
        private const float FocusRefreshCooldownSeconds = 5f;
        private const string ReturnFromStoreActionType = "RETURN_FROM_STORE";
        private const string DefaultLoginSceneName = "Home 1";
        private const int SessionLifetimeDays = 7;
        private const long ClockRollbackToleranceSeconds = 300;
        private const string SessionKeySalt = "TER_AuthSession_v1_#9f3A7c1E";

        public static string PendingSessionNotice { get; private set; }

        public static string ConsumePendingSessionNotice()
        {
            string notice = PendingSessionNotice;
            PendingSessionNotice = null;
            return notice;
        }

        private bool _isLoggingOut;
        private Coroutine _heartbeatCoroutine;
        private float _lastFocusRefreshRealtime = -999f;
        private bool _isRefreshingOwnedItems;
        private bool _queuedOwnedItemsRefresh;
        private Action<IReadOnlyList<string>> _queuedOwnedItemsSuccess;
        private Action<string> _queuedOwnedItemsError;

        [Serializable]
        private class PersistedAuthSession
        {
            public string userId;
            public string username;
            public string email;
            public string token;
            public long createdUtcUnix;
            public long expiryUtcUnix;
            public long lastSeenUtcUnix;
        }

        [Serializable]
        private class JwtExpPayload
        {
            public long exp;
        }

        private string SessionFilePath
        {
            get
            {
                string fileName = "authsession.ter";
#if UNITY_EDITOR
                // Isolate persisted sessions per project path when running ParrelSync clones on one machine.
                string pathHash = Math.Abs(Application.dataPath.GetHashCode()).ToString("X8");
                fileName = $"authsession_{pathHash}.ter";
#endif
                return Path.Combine(Application.persistentDataPath, fileName);
            }
        }

        // ── Owned Characters / Profile Cache ─────────────────────────────────
        private readonly List<string> _ownedCharacters = new List<string>();
        private readonly HashSet<string> _ownedCharacterSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> CurrentOwnedCharacters => _ownedCharacters;
        public bool HasLoadedUserProfile { get; private set; }

        // ── Events ───────────────────────────────────────────────────────────
        public event Action<AuthResponse> OnLoginSuccess;
        public event Action<string>       OnRegisterSuccess;
        public event Action<string>       OnAuthError;
        public event Action               OnLoggedOut;
        public event Action<string>       OnSessionRevoked;
        public event Action               OnOwnedCharactersUpdated;
        public event Action<PendingGameActionData> OnReturnFromStore;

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

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || !IsLoggedIn || _isLoggingOut || string.IsNullOrEmpty(Token))
            {
                return;
            }

            if (Time.realtimeSinceStartup - _lastFocusRefreshRealtime < FocusRefreshCooldownSeconds)
            {
                return;
            }

            RefreshOwnedItems();
        }

        private void OnApplicationQuit()
        {
            if (!IsLoggedIn || string.IsNullOrEmpty(Token) || _isLoggingOut)
            {
                return;
            }

            bool keepPersistedSession = HasPersistedSession();
            string currentToken = Token;
            // Preserve the persisted 7-day Remember-Me file across app restarts; only clear in-memory state.
            ClearSession(deletePersisted: false);

            // Do not revoke the backend session on app exit when 7-day Remember Me is active;
            // otherwise the next launch's auto-login heartbeat would be rejected with HTTP 401.
            if (!keepPersistedSession)
            {
                AuthHttpClient.PostJsonSync(
                    $"{ApiBaseUrl}/api/Auth/logout",
                    new LogoutRequest { platform = "game" },
                    currentToken);
            }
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
            var body = new VerifyOtpRequest
            {
                email = email,
                otpCode = otpCode,
                purpose = "register",
                platform = "game"
            };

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
            Action<string, string> onRequiresVerification = null,
            bool rememberMe = true)
        {
            var body = new LoginRequest
            {
                usernameOrEmail = usernameOrEmail,
                password = password,
                platform = "game"
            };

            StartCoroutine(AuthHttpClient.PostJsonWithStatus<AuthApiResponse>(
                $"{ApiBaseUrl}/api/Auth/login",
                body,
                (statusCode, response) =>
                {
                    if (statusCode == 409)
                    {
                        string conflictMsg = response != null && !string.IsNullOrEmpty(response.message)
                            ? response.message
                            : "Tài khoản hiện đang đăng nhập trên một phiên game khác. Không thể đăng nhập thêm phiên mới.";

                        Debug.LogWarning($"[AuthManager] Login conflict (409): {conflictMsg}");
                        HandleAuthError("Login", conflictMsg, onError);
                        return;
                    }

                    if (response == null || !response.success)
                    {
                        string msg = response != null ? response.GetErrorMessage() : "Login failed.";
                        if (response != null && response.requiresVerification && onRequiresVerification != null)
                        {
                            Debug.LogWarning($"[AuthManager] Login requires email verification for {response.email}.");
                            onRequiresVerification.Invoke(response.email, msg);
                            return;
                        }

                        HandleAuthError("Login", msg, onError);
                        return;
                    }

                    CompleteAuthSession(response.data, "Login", onSuccess, persistSession: rememberMe);
                },
                errorMsg => HandleAuthError("Login HTTP", errorMsg, onError)
            ));
        }

        /// <summary>
        /// Returns true if an encrypted persisted session file currently exists on disk.
        /// </summary>
        public bool HasPersistedSession()
        {
            return File.Exists(SessionFilePath);
        }

        /// <summary>
        /// Persists the current authenticated session encrypted with AES-256 and a strict 7-day UTC lifetime.
        /// </summary>
        public void SaveSession(bool rememberMe = true)
        {
            if (!rememberMe || !IsLoggedIn || string.IsNullOrWhiteSpace(Token))
            {
                ClearPersistedSession();
                return;
            }

            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long sevenDayExpiry = DateTimeOffset.UtcNow.AddDays(SessionLifetimeDays).ToUnixTimeSeconds();
            long jwtExp = TryReadJwtExpiryUtcUnix(Token);
            long finalExpiry = (jwtExp > nowUtc && jwtExp < sevenDayExpiry) ? jwtExp : sevenDayExpiry;

            var payload = new PersistedAuthSession
            {
                userId = UserId ?? string.Empty,
                username = Username ?? string.Empty,
                email = Email ?? string.Empty,
                token = Token,
                createdUtcUnix = nowUtc,
                expiryUtcUnix = finalExpiry,
                lastSeenUtcUnix = nowUtc
            };

            try
            {
                byte[] plainBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
                File.WriteAllBytes(SessionFilePath, EncryptSessionBytes(plainBytes));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthManager] Failed to save persisted session: {ex.Message}");
            }
        }

        /// <summary>
        /// Attempts silent auto-login using a valid persisted 7-day session.
        /// Validates UTC expiry, detects local clock rollbacks, and confirms the token with the backend server.
        /// </summary>
        public void TryRestoreSession(
            Action<AuthResponse> onRestored,
            Action<string> onNotRestored = null)
        {
            if (_isLoggingOut)
            {
                onNotRestored?.Invoke(null);
                return;
            }

            if (IsLoggedIn && !string.IsNullOrEmpty(Token))
            {
                onRestored?.Invoke(new AuthResponse
                {
                    id = UserId,
                    username = Username,
                    email = Email,
                    token = Token
                });
                return;
            }

            PersistedAuthSession saved = LoadSession();
            if (saved == null)
            {
                onNotRestored?.Invoke(null);
                return;
            }

            StartCoroutine(AuthHttpClient.PostJsonWithStatus<HeartbeatApiResponse>(
                $"{ApiBaseUrl}/api/Auth/heartbeat",
                new LogoutRequest { platform = "game" },
                (statusCode, response) =>
                {
                    bool accepted = statusCode >= 200 && statusCode < 300 && (response == null || response.success);
                    if (!accepted)
                    {
                        Debug.LogWarning($"[AuthManager] Auto-login rejected by server (HTTP {statusCode}). Clearing persisted session.");
                        ClearPersistedSession();
                        onNotRestored?.Invoke("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
                        return;
                    }

                    var restored = new AuthResponse
                    {
                        id = saved.userId,
                        username = saved.username,
                        email = saved.email,
                        token = saved.token
                    };

                    CompleteAuthSession(restored, "Auto-Login", onRestored, persistSession: false);
                },
                errorMsg =>
                {
                    if (IsUnauthorized(0, errorMsg))
                    {
                        Debug.LogWarning("[AuthManager] Auto-login rejected with HTTP 401 (empty body). Clearing persisted session.");
                        ClearPersistedSession();
                        onNotRestored?.Invoke("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
                        return;
                    }

                    Debug.LogWarning($"[AuthManager] Auto-login server verification failed: {errorMsg}");
                    onNotRestored?.Invoke(errorMsg);
                },
                bearerToken: saved.token
            ));
        }

        /// <summary>
        /// Fetches the authenticated user's profile via GET /api/Users/me and caches ownedItemKeys.
        /// </summary>
        public void FetchUserProfile(
            Action<UserProfileData> onSuccess = null,
            Action<string> onError = null)
        {
            if (!IsLoggedIn || string.IsNullOrEmpty(Token))
            {
                onError?.Invoke("User is not logged in.");
                return;
            }

            StartCoroutine(AuthHttpClient.GetJson<UserProfileResponse>(
                $"{ApiBaseUrl}/api/Users/me",
                (statusCode, response) =>
                {
                    if (IsUnauthorized(statusCode))
                    {
                        string revokedReason = response != null && !string.IsNullOrEmpty(response.message)
                            ? response.message
                            : "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.";
                        HandleSessionRevoked(revokedReason);
                        onError?.Invoke(revokedReason);
                        return;
                    }

                    if (statusCode < 200 || statusCode >= 300 || response == null || !response.success || response.data == null)
                    {
                        string err = response != null ? response.GetErrorMessage() : $"HTTP {statusCode}";
                        Debug.LogWarning($"[AuthManager] FetchUserProfile failed: {err}");
                        onError?.Invoke(err);
                        return;
                    }

                    HasLoadedUserProfile = true;
                    ApplyOwnedCharacters(response.data.ownedItemKeys);

                    Debug.Log($"[AuthManager] Loaded {CurrentOwnedCharacters.Count} owned items for {response.data.username}.");
                    onSuccess?.Invoke(response.data);
                },
                errorMsg =>
                {
                    if (IsUnauthorized(0, errorMsg))
                    {
                        const string revokedReason = "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.";
                        HandleSessionRevoked(revokedReason);
                        onError?.Invoke(revokedReason);
                        return;
                    }

                    Debug.LogWarning($"[AuthManager] FetchUserProfile HTTP error: {errorMsg}");
                    onError?.Invoke(errorMsg);
                },
                bearerToken: Token
            ));
        }

        /// <summary>
        /// Refreshes the player's owned item keys via GET /api/Users/me and notifies character UI listeners.
        /// Coalesces concurrent triggers from deep links, heartbeats, and window focus return events.
        /// </summary>
        public void RefreshOwnedItems(
            Action<IReadOnlyList<string>> onSuccess = null,
            Action<string> onError = null)
        {
            if (!IsLoggedIn || string.IsNullOrEmpty(Token) || _isLoggingOut)
            {
                onError?.Invoke("User is not logged in.");
                return;
            }

            _lastFocusRefreshRealtime = Time.realtimeSinceStartup;

            if (_isRefreshingOwnedItems)
            {
                _queuedOwnedItemsRefresh = true;
                if (onSuccess != null) _queuedOwnedItemsSuccess += onSuccess;
                if (onError != null) _queuedOwnedItemsError += onError;
                return;
            }

            _isRefreshingOwnedItems = true;
            FetchUserProfile(
                _ =>
                {
                    _isRefreshingOwnedItems = false;
                    onSuccess?.Invoke(CurrentOwnedCharacters);
                    DrainQueuedOwnedItemsRefresh();
                },
                err =>
                {
                    _isRefreshingOwnedItems = false;
                    onError?.Invoke(err);
                    DrainQueuedOwnedItemsRefresh();
                });
        }

        /// <summary>
        /// Returns true if the given characterId is the free default character or is present in ownedItemKeys.
        /// </summary>
        public bool IsCharacterOwned(string characterId, string defaultCharacterId = "kane")
        {
            if (string.IsNullOrWhiteSpace(characterId))
                return false;

            string normalized = characterId.Trim();
            if (!string.IsNullOrWhiteSpace(defaultCharacterId) &&
                string.Equals(normalized, defaultCharacterId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return _ownedCharacterSet.Contains(normalized);
        }

        /// <summary>
        /// Deletes the persisted 7-day session file and any legacy auth PlayerPrefs keys immediately.
        /// </summary>
        public void ClearPersistedSession()
        {
            try
            {
                if (File.Exists(SessionFilePath))
                    File.Delete(SessionFilePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthManager] Failed to delete persisted session file: {ex.Message}");
            }

            PlayerPrefs.DeleteKey("Auth_Token");
            PlayerPrefs.DeleteKey("Auth_Username");
            PlayerPrefs.DeleteKey("Auth_UserId");
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Logs out the current user via POST /api/Auth/logout, cancels in-flight auth coroutines, and clears local auth session data.
        /// </summary>
        public void Logout(Action onComplete = null)
        {
            if (_isLoggingOut)
            {
                ClearSession(deletePersisted: true);
                return;
            }

            string currentToken = Token;
            bool hadSession = IsLoggedIn || !string.IsNullOrEmpty(currentToken);

            StopAllCoroutines();
            _heartbeatCoroutine = null;

            // Synchronously clear BOTH disk and in-memory session state BEFORE sending the logout request
            // so returning to Home 1 on a slow network can never auto-login from stale RAM state.
            ClearSession(deletePersisted: true);

            if (!hadSession)
            {
                Debug.Log("[AuthManager] User logged out & auth session cleared.");
                OnLoggedOut?.Invoke();
                onComplete?.Invoke();
                return;
            }

            _isLoggingOut = true;
            StartCoroutine(LogoutCoroutine(currentToken, onComplete));
        }

        private IEnumerator LogoutCoroutine(string token, Action onComplete)
        {
            if (!string.IsNullOrEmpty(token))
            {
                yield return AuthHttpClient.PostJson<SimpleApiResponse>(
                    $"{ApiBaseUrl}/api/Auth/logout",
                    new LogoutRequest { platform = "game" },
                    response =>
                    {
                        if (response != null && !response.success)
                        {
                            Debug.LogWarning($"[AuthManager] Logout API returned failure: {response.GetErrorMessage()}");
                        }
                    },
                    errorMsg => Debug.LogWarning($"[AuthManager] Logout API error: {errorMsg}"),
                    bearerToken: token
                );
            }

            ClearSession();
            _isLoggingOut = false;

            Debug.Log("[AuthManager] User logged out & auth session cleared.");
            OnLoggedOut?.Invoke();
            onComplete?.Invoke();
        }

        /// <summary>
        /// Requests a short-lived, single-use SSO handoff code via POST /api/Auth/sso-code
        /// so the Web Store can automatically sign in the current player.
        /// </summary>
        public void RequestStoreSsoCode(
            Action<string> onSuccess,
            Action<string> onError = null)
        {
            if (!IsLoggedIn || string.IsNullOrEmpty(Token))
            {
                onError?.Invoke("User is not logged in.");
                return;
            }

            StartCoroutine(AuthHttpClient.PostJsonWithStatus<SsoCodeApiResponse>(
                $"{ApiBaseUrl}/api/Auth/sso-code",
                new EmptyRequest(),
                (statusCode, response) =>
                {
                    if (IsUnauthorized(statusCode))
                    {
                        string revokedReason = response != null && !string.IsNullOrEmpty(response.message)
                            ? response.message
                            : "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.";
                        HandleSessionRevoked(revokedReason);
                        onError?.Invoke(revokedReason);
                        return;
                    }

                    if (statusCode < 200 || statusCode >= 300 || response == null || !response.success || response.data == null || string.IsNullOrEmpty(response.data.code))
                    {
                        string msg = response != null ? response.GetErrorMessage() : $"HTTP {statusCode}";
                        Debug.LogWarning($"[AuthManager] RequestStoreSsoCode failed: {msg}");
                        onError?.Invoke(msg);
                        return;
                    }

                    onSuccess?.Invoke(response.data.code);
                },
                errorMsg =>
                {
                    if (IsUnauthorized(0, errorMsg))
                    {
                        const string revokedReason = "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.";
                        HandleSessionRevoked(revokedReason);
                        onError?.Invoke(revokedReason);
                        return;
                    }

                    Debug.LogWarning($"[AuthManager] RequestStoreSsoCode error: {errorMsg}");
                    onError?.Invoke(errorMsg);
                },
                bearerToken: Token
            ));
        }

        private static bool IsUnauthorized(long statusCode, string errorMsg = null)
        {
            return statusCode == 401 ||
                   (!string.IsNullOrEmpty(errorMsg) && errorMsg.StartsWith("HTTP 401", StringComparison.OrdinalIgnoreCase));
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

        private void CompleteAuthSession(
            AuthResponse authResponse,
            string actionName,
            Action<AuthResponse> onSuccess,
            bool persistSession = true)
        {
            ApplySession(authResponse);
            if (persistSession)
            {
                SaveSession(rememberMe: true);
            }

            Debug.Log($"[AuthManager] {actionName} successful. Username: {Username}, Id: {UserId}");

            FetchUserProfile();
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
            HasLoadedUserProfile = false;

            // Pre-populate owned characters immediately if the login response already included them.
            if (data.user != null && data.user.ownedItemKeys != null)
            {
                ApplyOwnedCharacters(data.user.ownedItemKeys);
            }
            else
            {
                ApplyOwnedCharacters(null);
            }

            // Clear any cross-account in-memory save/load & tracked Web Store window state whenever a new session starts.
            TER.TDKHOA.SaveSystem.LocalSaveSystem.ResetPendingLoadState();
            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            WebStoreLauncher.ResetTrackedStoreSession();

            StartHeartbeat();
        }

        private void ApplyOwnedCharacters(IEnumerable<string> keys)
        {
            _ownedCharacters.Clear();
            _ownedCharacterSet.Clear();

            if (keys != null)
            {
                foreach (string rawKey in keys)
                {
                    if (string.IsNullOrWhiteSpace(rawKey))
                        continue;

                    string normalized = rawKey.Trim();
                    if (_ownedCharacterSet.Add(normalized))
                    {
                        _ownedCharacters.Add(normalized);
                    }
                }
            }

            OnOwnedCharactersUpdated?.Invoke();
        }

        private void ClearSession(bool deletePersisted = true)
        {
            StopHeartbeat();
            IsLoggedIn = false;
            UserId     = null;
            Username   = null;
            Email      = null;
            Token      = null;
            HasLoadedUserProfile = false;
            _lastFocusRefreshRealtime = -999f;
            _isRefreshingOwnedItems = false;
            _queuedOwnedItemsRefresh = false;
            _queuedOwnedItemsSuccess = null;
            _queuedOwnedItemsError = null;
            TER.TDKHOA.SaveSystem.LocalSaveSystem.ResetPendingLoadState();
            TER.SaveSystem.MultiplayerLocalSaveSystem.ClearPendingLoad();
            WebStoreLauncher.ResetTrackedStoreSession();
            ApplyOwnedCharacters(null);

            if (deletePersisted)
            {
                ClearPersistedSession();
            }
        }

        private PersistedAuthSession LoadSession()
        {
            if (!File.Exists(SessionFilePath))
                return null;

            try
            {
                byte[] encrypted = File.ReadAllBytes(SessionFilePath);
                byte[] plainBytes = DecryptSessionBytes(encrypted);
                string json = Encoding.UTF8.GetString(plainBytes);
                PersistedAuthSession session = JsonUtility.FromJson<PersistedAuthSession>(json);

                if (session == null || string.IsNullOrWhiteSpace(session.token))
                {
                    ClearPersistedSession();
                    return null;
                }

                long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                // Detect backwards local clock tampering beyond normal NTP drift.
                if (session.lastSeenUtcUnix > 0 && nowUtc + ClockRollbackToleranceSeconds < session.lastSeenUtcUnix)
                {
                    Debug.LogWarning("[AuthManager] System clock rollback detected. Invalidating persisted session.");
                    ClearPersistedSession();
                    return null;
                }

                long jwtExp = TryReadJwtExpiryUtcUnix(session.token);
                long effectiveExpiry = (jwtExp > 0 && jwtExp < session.expiryUtcUnix)
                    ? jwtExp
                    : session.expiryUtcUnix;

                if (nowUtc >= effectiveExpiry)
                {
                    Debug.Log("[AuthManager] Persisted session expired (> 7 days UTC). Clearing session.");
                    ClearPersistedSession();
                    return null;
                }

                if (nowUtc > session.lastSeenUtcUnix)
                {
                    session.lastSeenUtcUnix = nowUtc;
                    byte[] updated = EncryptSessionBytes(Encoding.UTF8.GetBytes(JsonUtility.ToJson(session)));
                    File.WriteAllBytes(SessionFilePath, updated);
                }

                return session;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthManager] Failed to load persisted session ({ex.Message}). Clearing.");
                ClearPersistedSession();
                return null;
            }
        }

        private static long TryReadJwtExpiryUtcUnix(string jwt)
        {
            try
            {
                string[] parts = jwt.Split('.');
                if (parts.Length < 2) return 0;

                string payloadB64 = parts[1].Replace('-', '+').Replace('_', '/');
                switch (payloadB64.Length % 4)
                {
                    case 2: payloadB64 += "=="; break;
                    case 3: payloadB64 += "="; break;
                }

                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payloadB64));
                JwtExpPayload parsed = JsonUtility.FromJson<JwtExpPayload>(json);
                return parsed != null ? parsed.exp : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static byte[] DeriveSessionAesKey()
        {
            using var sha = SHA256.Create();
            string seed = SessionKeySalt + SystemInfo.deviceUniqueIdentifier;
            return sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
        }

        private static byte[] EncryptSessionBytes(byte[] plainBytes)
        {
            using var aes = Aes.Create();
            aes.Key = DeriveSessionAesKey();
            aes.GenerateIV();

            using var ms = new MemoryStream();
            ms.Write(aes.IV, 0, aes.IV.Length);
            using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
            {
                cs.Write(plainBytes, 0, plainBytes.Length);
                cs.FlushFinalBlock();
            }
            return ms.ToArray();
        }

        private static byte[] DecryptSessionBytes(byte[] cipherWithIv)
        {
            if (cipherWithIv == null || cipherWithIv.Length <= 16)
                throw new InvalidDataException("Persisted session payload is too short.");

            using var aes = Aes.Create();
            aes.Key = DeriveSessionAesKey();

            byte[] iv = new byte[16];
            Buffer.BlockCopy(cipherWithIv, 0, iv, 0, 16);
            aes.IV = iv;

            using var ms = new MemoryStream();
            using (var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
            {
                cs.Write(cipherWithIv, 16, cipherWithIv.Length - 16);
                cs.FlushFinalBlock();
            }
            return ms.ToArray();
        }

        private void StartHeartbeat()
        {
            StopHeartbeat();
            _heartbeatCoroutine = StartCoroutine(HeartbeatCoroutine());
        }

        private void StopHeartbeat()
        {
            if (_heartbeatCoroutine != null)
            {
                StopCoroutine(_heartbeatCoroutine);
                _heartbeatCoroutine = null;
            }
        }

        private IEnumerator HeartbeatCoroutine()
        {
            var wait = new WaitForSecondsRealtime(HeartbeatIntervalSeconds);
            while (IsLoggedIn && !string.IsNullOrEmpty(Token) && !_isLoggingOut)
            {
                yield return wait;

                if (!IsLoggedIn || string.IsNullOrEmpty(Token) || _isLoggingOut)
                {
                    yield break;
                }

                bool sessionRevoked = false;
                string revokedReason = null;
                PendingGameActionData pendingReturnAction = null;

                yield return AuthHttpClient.PostJsonWithStatus<HeartbeatApiResponse>(
                    $"{ApiBaseUrl}/api/Auth/heartbeat",
                    new LogoutRequest { platform = "game" },
                    (statusCode, response) =>
                    {
                        if (statusCode == 401)
                        {
                            sessionRevoked = true;
                            revokedReason = response != null && !string.IsNullOrEmpty(response.message)
                                ? response.message
                                : "Phiên đăng nhập đã hết hạn hoặc tài khoản đang được sử dụng trên thiết bị khác.";
                            return;
                        }

                        if (statusCode >= 200 && statusCode < 300 && response != null && response.success && response.data != null)
                        {
                            PendingGameActionData action = response.data.pendingGameAction;
                            if (action != null &&
                                !string.IsNullOrEmpty(action.type) &&
                                string.Equals(action.type, ReturnFromStoreActionType, StringComparison.OrdinalIgnoreCase))
                            {
                                pendingReturnAction = action;
                            }
                        }
                    },
                    errorMsg =>
                    {
                        if (!string.IsNullOrEmpty(errorMsg) && errorMsg.StartsWith("HTTP 401", StringComparison.OrdinalIgnoreCase))
                        {
                            sessionRevoked = true;
                            revokedReason = "Phiên đăng nhập đã hết hạn hoặc tài khoản đang được sử dụng trên thiết bị khác.";
                            return;
                        }

                        Debug.LogWarning($"[AuthManager] Heartbeat warning: {errorMsg}");
                    },
                    bearerToken: Token
                );

                if (sessionRevoked)
                {
                    HandleSessionRevoked(revokedReason);
                    yield break;
                }

                if (pendingReturnAction != null)
                {
                    HandlePendingReturnFromStore(pendingReturnAction);
                }
            }
        }

        private void HandlePendingReturnFromStore(PendingGameActionData action)
        {
            Debug.Log($"[AuthManager] Received {ReturnFromStoreActionType} from heartbeat (orderCode={action.orderCode}, itemKey={action.itemKey}).");

            // Update focus refresh timestamp so regaining window focus does not immediately issue a duplicate profile fetch.
            _lastFocusRefreshRealtime = Time.realtimeSinceStartup;

            if (action.ownedItemKeys != null && action.ownedItemKeys.Count > 0)
            {
                HasLoadedUserProfile = true;
                ApplyOwnedCharacters(action.ownedItemKeys);
            }
            else
            {
                RefreshOwnedItems();
            }

            OnReturnFromStore?.Invoke(action);
            GameDeepLinkBridge.BringCurrentWindowToForeground();
        }

        private void DrainQueuedOwnedItemsRefresh()
        {
            if (!_queuedOwnedItemsRefresh)
            {
                return;
            }

            _queuedOwnedItemsRefresh = false;
            Action<IReadOnlyList<string>> queuedSuccess = _queuedOwnedItemsSuccess;
            Action<string> queuedError = _queuedOwnedItemsError;
            _queuedOwnedItemsSuccess = null;
            _queuedOwnedItemsError = null;

            if (IsLoggedIn && !string.IsNullOrEmpty(Token) && !_isLoggingOut)
            {
                RefreshOwnedItems(queuedSuccess, queuedError);
            }
        }

        /// <summary>
        /// Allows external authenticated API clients (Tickets, Friends, Store) to trigger the unified
        /// single-session 401 revocation flow when the backend rejects the current JWT.
        /// </summary>
        public bool HandleUnauthorizedResponse(long statusCode, string reason = null)
        {
            if (!IsUnauthorized(statusCode, reason))
            {
                return false;
            }

            string finalReason = string.IsNullOrWhiteSpace(reason)
                ? "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại."
                : reason.Trim();
            HandleSessionRevoked(finalReason);
            return true;
        }

        private void HandleSessionRevoked(string reason)
        {
            if (_isLoggingOut)
            {
                return;
            }

            _isLoggingOut = true;
            try
            {
                Debug.LogWarning($"[AuthManager] Game session revoked: {reason}");
                StopAllCoroutines();
                _heartbeatCoroutine = null;
                ClearSession(deletePersisted: true);

                PendingSessionNotice = reason;
                OnSessionRevoked?.Invoke(reason);
                OnLoggedOut?.Invoke();

                try
                {
                    if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
                    {
                        if (TER.Services.SessionManager.Instance != null)
                        {
                            _ = TER.Services.SessionManager.Instance.LeaveSessionAsync(reason, returnToMultiplayerScene: false);
                        }
                        else
                        {
                            Unity.Netcode.NetworkManager.Singleton.Shutdown();
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AuthManager] Error disconnecting multiplayer on session revoke: {ex.Message}");
                }

                try
                {
                    TER.Voice.VivoxManager.Instance?.LeaveCurrentChannel();
                    TER.Services.UnityServicesManager.Instance?.SignOutCleanly();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AuthManager] Error cleaning up services on session revoke: {ex.Message}");
                }

                Time.timeScale = 1f;
                TER.Player.Core.PlayerInteractionLock.ForceInterruptAll();
                TER.Player.Core.PlayerCameraController.LookLocked = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (!string.Equals(activeScene, DefaultLoginSceneName, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(activeScene, "Home", StringComparison.OrdinalIgnoreCase))
                {
                    if (GameSceneManager.Instance != null)
                    {
                        GameSceneManager.Instance.ForceLoadScene(DefaultLoginSceneName);
                    }
                    else
                    {
                        UnityEngine.SceneManagement.SceneManager.LoadScene(
                            DefaultLoginSceneName,
                            UnityEngine.SceneManagement.LoadSceneMode.Single);
                    }
                }
            }
            finally
            {
                _isLoggingOut = false;
            }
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
