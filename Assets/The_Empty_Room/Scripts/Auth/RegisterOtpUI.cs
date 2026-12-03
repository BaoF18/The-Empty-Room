using System;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Auth
{
    /// <summary>
    /// Purpose-specific OTP handler for Registration / Account Verification.
    /// Manages verification against VerifyOtp, navigation to Home, and Return to Login.
    /// </summary>
    public class RegisterOtpUI : MonoBehaviour
    {
        [Header("UI & Panel Navigation")]
        [SerializeField] private GameObject returnToLoginButton;
        [SerializeField] private GameObject loginPanel;

        [Header("Scene Navigation")]
        [Tooltip("When enabled, successful OTP verification loads this scene directly.")]
        [SerializeField] private bool loadSceneOnVerifySuccess = true;
        [SerializeField] private string sceneAfterVerify = "Multiplayer 1";

        [Header("Unity Events")]
        public UnityEvent OnVerifySuccessEvent;

        private OtpUI _otpUI;

        private void Awake()
        {
            _otpUI = GetComponentInParent<OtpUI>();
        }

        /// <summary>
        /// Toggles visibility of the Return to Login button for this mode.
        /// </summary>
        public void SetModeActive(bool isActive)
        {
            if (returnToLoginButton != null)
            {
                returnToLoginButton.SetActive(isActive);
            }
        }

        /// <summary>
        /// Resends account verification OTP.
        /// </summary>
        public void Resend(string email, Action onSuccess, Action<string> onError)
        {
            AuthManager.Instance.ResendVerificationOtp(
                email,
                onSuccess: _ => onSuccess?.Invoke(),
                onError: err => onError?.Invoke(err)
            );
        }

        /// <summary>
        /// Verifies registration OTP and navigates to Home on success.
        /// </summary>
        public void Verify(string email, string code, Action<string> onError)
        {
            AuthManager.Instance.VerifyOtp(
                email,
                code,
                onSuccess: _ =>
                {
                    if (_otpUI != null)
                    {
                        _otpUI.SetStatus("XÁC THỰC THÀNH CÔNG! Đang chuyển vào sảnh game...", "#00FF88");
                    }

                    OnVerifySuccessEvent?.Invoke();

                    if (loadSceneOnVerifySuccess && !string.IsNullOrWhiteSpace(sceneAfterVerify))
                    {
                        Debug.Log($"[RegisterOtpUI] Loading scene after OTP verification: {sceneAfterVerify}");
                        GameSceneManager.Load(sceneAfterVerify);
                        return;
                    }

                    if (loginPanel != null)
                    {
                        loginPanel.SetActive(true);
                        if (_otpUI != null) _otpUI.gameObject.SetActive(false);
                    }
                },
                onError: err => onError?.Invoke(err)
            );
        }

        /// <summary>
        /// Action triggered when clicking "Return to Login" button.
        /// </summary>
        public void OnReturnToLoginClicked()
        {
            if (loginPanel != null)
            {
                loginPanel.SetActive(true);
            }
            else
            {
                Debug.LogWarning("[RegisterOtpUI] loginPanel reference is null!");
            }

            if (_otpUI != null) _otpUI.gameObject.SetActive(false);
        }
    }
}
