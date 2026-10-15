using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.Auth
{
    /// <summary>
    /// Singleton manager for REST-based authentication against the TheEmptyRoom API.
    /// Handles Login, Register, and client-side Logout.
    /// Free of UI references for clean architecture and reusability.
    ///
    /// Base URL: https://localhost:5001 (HTTP fallback: http://localhost:5000)
    ///   POST /api/Auth/login    → { usernameOrEmail, password }
    ///   POST /api/Auth/register → { username, email, password }
    /// </summary>
    public class AuthManager : MonoBehaviour
    {
        // ── Configuration ────────────────────────────────────────────────────
        //public const string ApiBaseUrl = "https://localhost:5001";
        public const string ApiBaseUrl = "https://be-the-empty-room.onrender.com";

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
        public event Action<AuthResponse> OnRegisterSuccess;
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

        // ── Public API ───────────────────────────────────────────────────────

        /// <summary>
        /// Registers a new user via POST /api/Auth/register.
        /// On success the session is automatically populated (user is logged in).
        /// </summary>
        public void Register(
            string username,
            string email,
            string password,
            Action<AuthResponse> onSuccess = null,
            Action<string>       onError   = null)
        {
            var body = new RegisterRequest
            {
                username = username,
                email    = email,
                password = password
            };

            StartCoroutine(PostRequest<AuthApiResponse>(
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

                    ApplySession(response.data);
                    Debug.Log($"[AuthManager] Register successful. Username: {Username}, Id: {UserId}");
                    _ = TER.Services.UnityServicesManager.Instance.InitializeAndSignInAsync(Username);
                    onSuccess?.Invoke(response.data);
                    OnRegisterSuccess?.Invoke(response.data);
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

            StartCoroutine(PostRequest<AuthApiResponse>(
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
                    TER.Voice.VivoxManager.Instance.InitializeAndLogin(Username);
                    _ = TER.Services.UnityServicesManager.Instance.InitializeAndSignInAsync(Username);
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
        /// Logs out the current user. Clears the JWT token and session data from memory.
        /// There is no server-side logout endpoint; the token simply stops being sent.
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

        /// <summary>
        /// Generic coroutine that POSTs a JSON body and deserializes the response.
        /// </summary>
        private System.Collections.IEnumerator PostRequest<TResponse>(
            string url,
            object body,
            Action<TResponse> onSuccess,
            Action<string>    onError)
        {
            string json    = JsonUtility.ToJson(body);
            byte[] payload = Encoding.UTF8.GetBytes(json);

            using var request = new UnityWebRequest(url, "POST");
            request.uploadHandler   = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Accept",       "application/json");

            yield return request.SendWebRequest();

            string responseText = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            Debug.Log($"[AuthManager] POST {url} response code {request.responseCode}. Response: {responseText}");

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError)
            {
                string connErr = $"Network Connection Error: {request.error}";
                Debug.LogError($"[AuthManager] {connErr}");
                onError?.Invoke(connErr);
                yield break;
            }

            if (string.IsNullOrEmpty(responseText))
            {
                string httpErr = $"HTTP {request.responseCode} {request.error}";
                Debug.LogError($"[AuthManager] Empty response body: {httpErr}");
                onError?.Invoke(httpErr);
                yield break;
            }

            try
            {
                TResponse parsed = JsonUtility.FromJson<TResponse>(responseText);
                onSuccess?.Invoke(parsed);
            }
            catch (Exception ex)
            {
                string parseErr = $"Failed to parse response: {ex.Message} (HTTP {request.responseCode})";
                Debug.LogError($"[AuthManager] {parseErr}");
                onError?.Invoke(parseErr);
            }
        }
    }
}
