using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TER.Auth;
using UnityEngine;

namespace TER.SaveSystem
{
    /// <summary>
    /// Single source of truth for Account-Scoped Local Save paths and progress PlayerPrefs keys.
    /// Isolates Singleplayer and Multiplayer save files per authenticated account (preferring immutable UserId),
    /// with an isolated 'offline_guest' scope when unauthenticated.
    /// Never affects machine-wide settings (audio volume, mouse sensitivity, graphics) or authsession.ter.
    /// </summary>
    public static class SaveAccountScope
    {
        public const string OfflineGuestKey = "offline_guest";
        private const string SavesRootFolder = "Saves";
        private const string SingleFolder = "Single";
        private const string MultiFolder = "Multi";

        private static string _testAccountKeyOverride;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _testAccountKeyOverride = null;
        }

        /// <summary>
        /// Sets an explicit account key override for deterministic automated tests.
        /// Pass null or empty to restore normal AuthManager resolution.
        /// </summary>
        public static void SetTestAccountKeyOverride(string rawAccountId)
        {
            _testAccountKeyOverride = string.IsNullOrWhiteSpace(rawAccountId)
                ? null
                : SanitizeAccountIdentifier(rawAccountId, "uid_");
        }

        public static void ClearTestAccountKeyOverride()
        {
            _testAccountKeyOverride = null;
        }

        /// <summary>
        /// Returns true if an authenticated account (or non-guest test override) is currently active.
        /// </summary>
        public static bool HasAuthenticatedAccount()
        {
            if (!string.IsNullOrEmpty(_testAccountKeyOverride))
            {
                return !string.Equals(_testAccountKeyOverride, OfflineGuestKey, StringComparison.Ordinal);
            }

            AuthManager auth = AuthManager.Instance;
            return auth != null &&
                   auth.IsLoggedIn &&
                   (!string.IsNullOrWhiteSpace(auth.UserId) || !string.IsNullOrWhiteSpace(auth.Username));
        }

        /// <summary>
        /// Resolves the current filesystem-safe account scope key:
        /// 1. Immutable AuthManager.Instance.UserId (preferred)
        /// 2. Lowercased AuthManager.Instance.Username (fallback)
        /// 3. 'offline_guest' when unauthenticated (offline story mode / Editor direct play)
        /// </summary>
        public static string GetCurrentAccountKey()
        {
            if (!string.IsNullOrEmpty(_testAccountKeyOverride))
            {
                return _testAccountKeyOverride;
            }

            AuthManager auth = AuthManager.Instance;
            if (auth != null && auth.IsLoggedIn)
            {
                if (!string.IsNullOrWhiteSpace(auth.UserId))
                {
                    return SanitizeAccountIdentifier(auth.UserId, "uid_");
                }

                if (!string.IsNullOrWhiteSpace(auth.Username))
                {
                    return SanitizeAccountIdentifier(auth.Username.Trim().ToLowerInvariant(), "usr_");
                }
            }

            return OfflineGuestKey;
        }

        public static string GetAccountRootDirectory()
        {
            return Path.Combine(Application.persistentDataPath, SavesRootFolder, GetCurrentAccountKey());
        }

        public static string GetSingleSaveDirectory()
        {
            return Path.Combine(GetAccountRootDirectory(), SingleFolder);
        }

        public static string GetSingleSaveFilePath(string fileName = "gamesave.ter")
        {
            string safeFileName = string.IsNullOrWhiteSpace(fileName) ? "gamesave.ter" : Path.GetFileName(fileName.Trim());
            return Path.Combine(GetSingleSaveDirectory(), safeFileName);
        }

        public static string GetMultiSaveDirectory()
        {
            return Path.Combine(GetAccountRootDirectory(), MultiFolder);
        }

        public static string GetMultiSaveSlotPath(int slotIndex)
        {
            return Path.Combine(GetMultiSaveDirectory(), $"slot_{slotIndex}.ter");
        }

        /// <summary>
        /// Builds an account-scoped PlayerPrefs key (TER_{accountKey}_{rawKey}) for gameplay progress only.
        /// </summary>
        public static string ScopedPrefsKey(string rawKey)
        {
            string normalized = string.IsNullOrWhiteSpace(rawKey) ? "unknown" : rawKey.Trim();
            return $"TER_{GetCurrentAccountKey()}_{normalized}";
        }

        public static int GetInt(string rawKey, int defaultValue = 0)
        {
            return PlayerPrefs.GetInt(ScopedPrefsKey(rawKey), defaultValue);
        }

        public static void SetInt(string rawKey, int value)
        {
            PlayerPrefs.SetInt(ScopedPrefsKey(rawKey), value);
        }

        public static string GetString(string rawKey, string defaultValue = "")
        {
            return PlayerPrefs.GetString(ScopedPrefsKey(rawKey), defaultValue);
        }

        public static void SetString(string rawKey, string value)
        {
            PlayerPrefs.SetString(ScopedPrefsKey(rawKey), value ?? string.Empty);
        }

        public static bool HasKey(string rawKey)
        {
            return PlayerPrefs.HasKey(ScopedPrefsKey(rawKey));
        }

        public static void DeleteKey(string rawKey)
        {
            PlayerPrefs.DeleteKey(ScopedPrefsKey(rawKey));
        }

        /// <summary>
        /// Converts an arbitrary user ID or username into a deterministic, Windows-safe folder identifier.
        /// </summary>
        public static string SanitizeAccountIdentifier(string raw, string prefix)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return OfflineGuestKey;
            }

            string trimmed = raw.Trim();
            if (string.Equals(trimmed, OfflineGuestKey, StringComparison.OrdinalIgnoreCase))
            {
                return OfflineGuestKey;
            }

            string normalizedLower = trimmed.ToLowerInvariant();
            var sb = new StringBuilder(normalizedLower.Length);
            bool hadUnsafeChar = false;

            for (int i = 0; i < normalizedLower.Length; i++)
            {
                char c = normalizedLower[i];
                bool isSafe = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (isSafe)
                {
                    if (sb.Length < 40)
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        hadUnsafeChar = true;
                    }
                }
                else
                {
                    hadUnsafeChar = true;
                }
            }

            string safeBody = sb.ToString();
            if (hadUnsafeChar || safeBody.Length == 0)
            {
                string shortHash = ComputeShortSha256(normalizedLower);
                safeBody = safeBody.Length > 0 ? $"{safeBody}_{shortHash}" : shortHash;
            }

            return string.IsNullOrEmpty(prefix) ? safeBody : prefix + safeBody;
        }

        private static string ComputeShortSha256(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(12);
                for (int i = 0; i < 6 && i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }

                return sb.ToString();
            }
        }
    }
}

