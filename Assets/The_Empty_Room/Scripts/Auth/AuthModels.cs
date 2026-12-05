using System;
using System.Collections.Generic;

namespace TER.Auth
{
    // ─────────────────────────────────────────────
    // Request Models
    // ─────────────────────────────────────────────

    [Serializable]
    public class LoginRequest
    {
        public string usernameOrEmail;
        public string password;
        public string platform = "game";
    }

    [Serializable]
    public class RegisterRequest
    {
        public string username;
        public string email;
        public string password;
    }

    [Serializable]
    public class VerifyOtpRequest
    {
        public string email;
        public string otpCode;
        public string purpose = "register";
        public string platform = "game";
    }

    [Serializable]
    public class LogoutRequest
    {
        public string platform = "game";
    }

    [Serializable]
    public class ResendOtpRequest
    {
        public string email;
    }

    [Serializable]
    public class ForgotPasswordRequest
    {
        public string email;
    }

    [Serializable]
    public class ResetPasswordRequest
    {
        public string email;
        public string resetToken;
        public string otpCode;
        public string newPassword;
    }

    // ─────────────────────────────────────────────
    // Response Models
    // ─────────────────────────────────────────────

    /// <summary>
    /// Matches the AuthResponse data object returned by /api/Auth/login and /api/Auth/register.
    /// </summary>
    [Serializable]
    public class AuthResponse
    {
        public string id;
        public string username;
        public string email;
        public string token;
        public UserDto user;
        public string createdAt;
    }

    /// <summary>
    /// Generic API wrapper returned by all endpoints:
    /// { success, message, data, errors[] }
    /// </summary>
    [Serializable]
    public class ApiResponse<T>
    {
        public bool success;
        public string message;
        public T data;
        public List<string> errors;

        /// <summary>
        /// Returns the first error string, or the message, or a fallback.
        /// </summary>
        public string GetErrorMessage()
        {
            if (errors != null && errors.Count > 0)
                return string.Join(", ", errors);
            if (!string.IsNullOrEmpty(message))
                return message;
            return "An unknown error occurred.";
        }
    }

    /// <summary>
    /// Concrete specialization used for JSON deserialization of auth endpoints.
    /// Unity's JsonUtility does not support open generic types, so we define
    /// a closed version for the auth endpoints.
    /// </summary>
    [Serializable]
    public class AuthApiResponse : ApiResponse<AuthResponse>
    {
        public bool requiresVerification;
        public string email;
        public string platform;
    }

    [Serializable]
    public class UserDto
    {
        public string id;
        public string username;
        public string email;
        public string displayName;
        public bool isWebOnline;
        public bool isGameOnline;
        public List<string> ownedItemKeys = new List<string>();
    }

    /// <summary>
    /// User profile payload returned by GET /api/Users/me.
    /// </summary>
    [Serializable]
    public class UserProfileData
    {
        public string id;
        public string username;
        public string displayName;
        public string email;
        public List<string> ownedItemKeys = new List<string>();
    }

    /// <summary>
    /// Closed generic response wrapper for GET /api/Users/me (Unity JsonUtility compatible).
    /// </summary>
    [Serializable]
    public class UserProfileResponse : ApiResponse<UserProfileData> { }

    [Serializable]
    public class VerifyOtpData
    {
        public string purpose;
        public string token;
        public string resetToken;
        public UserDto user;
    }

    [Serializable]
    public class VerifyOtpApiResponse : ApiResponse<VerifyOtpData> { }

    [Serializable]
    public class SimpleApiResponse : ApiResponse<string> { }

    [Serializable]
    public class EmptyRequest { }

    [Serializable]
    public class SsoCodeData
    {
        public string code;
        public int expiresInSeconds;
    }

    [Serializable]
    public class SsoCodeApiResponse : ApiResponse<SsoCodeData> { }

    /// <summary>
    /// Pending cross-platform game action returned by POST /api/Auth/heartbeat.
    /// </summary>
    [Serializable]
    public class PendingGameActionData
    {
        public string type;
        public long orderCode;
        public string itemKey;
        public string requestedAt;
        public List<string> ownedItemKeys;
    }

    /// <summary>
    /// Payload wrapped inside POST /api/Auth/heartbeat responses.
    /// </summary>
    [Serializable]
    public class HeartbeatData
    {
        public PendingGameActionData pendingGameAction;
    }

    /// <summary>
    /// Closed generic response wrapper for POST /api/Auth/heartbeat (Unity JsonUtility compatible).
    /// </summary>
    [Serializable]
    public class HeartbeatApiResponse : ApiResponse<HeartbeatData> { }
}
