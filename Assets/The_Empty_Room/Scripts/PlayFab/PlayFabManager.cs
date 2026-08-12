using System;
using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;

namespace TER.PlayFab
{
    /// <summary>
    /// Pure logic manager for PlayFab authentication (Login, Register, and Logout).
    /// Free of UI references for clean architecture and reusability.
    /// </summary>
    public class PlayFabManager : MonoBehaviour
    {
        public static PlayFabManager Instance { get; private set; }

        public bool IsLoggedIn { get; private set; }
        public string Username { get; private set; }
        public string PlayFabId { get; private set; }
        public string SessionTicket { get; private set; }

        public event Action<LoginResult> OnLoginSuccess;
        public event Action<RegisterPlayFabUserResult> OnRegisterSuccess;
        public event Action<PlayFabError> OnAuthError;
        public event Action OnLoggedOut;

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

        /// <summary>
        /// Registers a new user with PlayFab using Username, Email, and Password.
        /// </summary>
        public void Register(
            string username, 
            string email, 
            string password, 
            Action<RegisterPlayFabUserResult> onSuccess = null, 
            Action<PlayFabError> onError = null)
        {
            var request = new RegisterPlayFabUserRequest
            {
                Username = username,
                Email = email,
                Password = password,
                RequireBothUsernameAndEmail = true
            };

            PlayFabClientAPI.RegisterPlayFabUser(
                request,
                result =>
                {
                    IsLoggedIn = true;
                    Username = username;
                    PlayFabId = result.PlayFabId;
                    SessionTicket = result.SessionTicket;

                    Debug.Log($"[PlayFabManager] Registration Successful. Username: {username}, PlayFabId: {result.PlayFabId}");

                    onSuccess?.Invoke(result);
                    OnRegisterSuccess?.Invoke(result);
                },
                error =>
                {
                    Debug.LogError($"[PlayFabManager] Registration Error: {error.GenerateErrorReport()}");

                    onError?.Invoke(error);
                    OnAuthError?.Invoke(error);
                }
            );
        }

        /// <summary>
        /// Logs in an existing user with PlayFab using Username and Password.
        /// </summary>
        public void Login(
            string username, 
            string password, 
            Action<LoginResult> onSuccess = null, 
            Action<PlayFabError> onError = null)
        {
            var request = new LoginWithPlayFabRequest
            {
                Username = username,
                Password = password
            };

            PlayFabClientAPI.LoginWithPlayFab(
                request,
                result =>
                {
                    IsLoggedIn = true;
                    Username = username;
                    PlayFabId = result.PlayFabId;
                    SessionTicket = result.SessionTicket;

                    Debug.Log($"[PlayFabManager] Login Successful. Username: {username}, PlayFabId: {result.PlayFabId}");

                    onSuccess?.Invoke(result);
                    OnLoginSuccess?.Invoke(result);
                },
                error =>
                {
                    Debug.LogError($"[PlayFabManager] Login Error: {error.GenerateErrorReport()}");

                    onError?.Invoke(error);
                    OnAuthError?.Invoke(error);
                }
            );
        }

        /// <summary>
        /// Logs out current user and clears session credentials.
        /// </summary>
        public void Logout()
        {
            PlayFabClientAPI.ForgetAllCredentials();
            IsLoggedIn = false;
            Username = null;
            PlayFabId = null;
            SessionTicket = null;

            Debug.Log("[PlayFabManager] User Logged Out.");
            OnLoggedOut?.Invoke();
        }
    }
}
