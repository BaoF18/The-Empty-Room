using System;
using TER.Auth;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Opens a configured Frontend Web Store URL in the system browser when clicked.
    /// Supports optional SSO auto-login via AuthManager.RequestStoreSsoCode and automatic
    /// owned-items refresh when the player returns focus to the game window.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoreUrlButton : MonoBehaviour
    {
        [Header("Store URL")]
        [Tooltip("Frontend Web Store URL (e.g. https://fe-the-empty-room.vercel.app/store). Falls back to AuthConfig.WebsiteUrl when empty.")]
        [SerializeField] private string storeUrl = "";

        [Header("Button Binding")]
        [Tooltip("Optional Button reference. Defaults to GetComponent<Button>() on this GameObject.")]
        [SerializeField] private Button targetButton;

        [Tooltip("Automatically registers OpenStoreUrl on targetButton.onClick in OnEnable and removes it in OnDisable. Disable this if you manually bind OpenStoreUrl in the Inspector OnClick list.")]
        [SerializeField] private bool autoBindButtonClick = true;

        [Header("Auth & Profile Sync")]
        [Tooltip("When enabled and logged in, requests a single-use SSO code before opening the Web Store so the player signs in automatically.")]
        [SerializeField] private bool useSsoAutoLogin = true;

        [Tooltip("When enabled, refreshes AuthManager owned item keys via GET /api/Users/me when the player returns focus to the game after opening the store.")]
        [SerializeField] private bool refreshProfileOnReturn = true;

        private Button _boundButton;
        private bool _isOpening;
        private bool _wasInteractableBeforeOpen = true;
        private bool _awaitingStoreReturn;
        private int _lastInvokeFrame = -1;

        private void Awake()
        {
            ResolveTargetButton();
        }

        private void OnEnable()
        {
            ResolveTargetButton();
            BindButtonIfNeeded();
        }

        private void OnDisable()
        {
            UnbindButton();
            RestoreButtonInteractableIfOpening();
            _isOpening = false;
        }

        private void OnDestroy()
        {
            UnbindButton();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || !_awaitingStoreReturn)
            {
                return;
            }

            _awaitingStoreReturn = false;

            if (!refreshProfileOnReturn)
            {
                return;
            }

            AuthManager auth = AuthManager.Instance;
            if (auth != null && auth.IsLoggedIn && !string.IsNullOrEmpty(auth.Token))
            {
                auth.RefreshOwnedItems();
            }
        }

        /// <summary>
        /// Opens the configured Web Store URL (with optional SSO code if logged in).
        /// Safe to bind via Inspector OnClick or via autoBindButtonClick; duplicate same-frame invocations are ignored.
        /// </summary>
        public void OpenStoreUrl()
        {
            if (_isOpening || _lastInvokeFrame == Time.frameCount)
            {
                return;
            }

            _lastInvokeFrame = Time.frameCount;

            string baseUrl = ResolveStoreUrl();
            if (!TryValidateHttpUrl(baseUrl, out string validationError))
            {
                Debug.LogError($"[StoreUrlButton] Invalid store URL on '{name}': {validationError}", this);
                return;
            }

            AuthManager auth = AuthManager.Instance;
            bool canUseSso = useSsoAutoLogin
                && auth != null
                && auth.IsLoggedIn
                && !string.IsNullOrEmpty(auth.Token);

            if (!canUseSso)
            {
                LaunchUrl(baseUrl);
                return;
            }

            ResolveTargetButton();
            _isOpening = true;
            if (targetButton != null)
            {
                _wasInteractableBeforeOpen = targetButton.interactable;
                targetButton.interactable = false;
            }

            auth.RequestStoreSsoCode(
                code =>
                {
                    if (this == null)
                    {
                        return;
                    }

                    CompleteOpening();

                    if (string.IsNullOrWhiteSpace(code))
                    {
                        Debug.LogWarning("[StoreUrlButton] Received empty SSO code. Opening store URL without auto-login.", this);
                        LaunchUrl(baseUrl);
                        return;
                    }

                    string separator = baseUrl.Contains("?") ? "&" : "?";
                    string ssoUrl = $"{baseUrl}{separator}code={Uri.EscapeDataString(code.Trim())}";
                    LaunchUrl(ssoUrl);
                },
                errorMsg =>
                {
                    if (this == null)
                    {
                        return;
                    }

                    CompleteOpening();
                    Debug.LogWarning($"[StoreUrlButton] SSO code request failed ({errorMsg}). Falling back to direct store URL.", this);
                    LaunchUrl(baseUrl);
                });
        }

        private string ResolveStoreUrl()
        {
            string trimmed = storeUrl != null ? storeUrl.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(trimmed))
            {
                return trimmed;
            }

            string fallback = AuthConfig.WebsiteUrl;
            return fallback != null ? fallback.Trim() : string.Empty;
        }

        private static bool TryValidateHttpUrl(string url, out string error)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                error = "URL is empty and AuthConfig.WebsiteUrl fallback is unavailable.";
                return false;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri parsedUri) ||
                (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
            {
                error = $"'{url}' must be an absolute URL starting with http:// or https://.";
                return false;
            }

            error = null;
            return true;
        }

        private void LaunchUrl(string url)
        {
            if (refreshProfileOnReturn)
            {
                _awaitingStoreReturn = true;
            }

            Application.OpenURL(url);
        }

        private void CompleteOpening()
        {
            RestoreButtonInteractableIfOpening();
            _isOpening = false;
        }

        private void RestoreButtonInteractableIfOpening()
        {
            if (_isOpening && targetButton != null)
            {
                targetButton.interactable = _wasInteractableBeforeOpen;
            }
        }

        private void ResolveTargetButton()
        {
            if (targetButton == null)
            {
                targetButton = GetComponent<Button>();
            }
        }

        private void BindButtonIfNeeded()
        {
            if (!autoBindButtonClick || targetButton == null || _boundButton == targetButton)
            {
                return;
            }

            UnbindButton();
            targetButton.onClick.AddListener(OpenStoreUrl);
            _boundButton = targetButton;
        }

        private void UnbindButton()
        {
            if (_boundButton != null)
            {
                _boundButton.onClick.RemoveListener(OpenStoreUrl);
                _boundButton = null;
            }
        }
    }
}

