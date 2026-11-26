using System;
using System.IO;
using UnityEngine;

namespace TER.Auth
{
    /// <summary>
    /// Manages backend API URLs and website addresses.
    /// Dynamically loads values from the project's .env file, with safe fallbacks.
    /// </summary>
    public static class AuthConfig
    {
        public const string DefaultApiBaseUrl = "https://be-the-empty-room-7mz2.onrender.com";
        public const string DefaultWebsiteUrl = "https://the-empty-room-client.onrender.com";

        private static string _cachedApiBaseUrl;
        private static string _cachedWebsiteUrl;

        /// <summary>
        /// Backend API Base URL. Auto-reads from .env (API_BASE_URL or VITE_API_BASE_URL).
        /// </summary>
        public static string ApiBaseUrl
        {
            get
            {
                if (!string.IsNullOrEmpty(_cachedApiBaseUrl))
                    return _cachedApiBaseUrl;

                _cachedApiBaseUrl = LoadEnvKey(
                    new[] { "API_BASE_URL", "VITE_API_BASE_URL", "BACKEND_URL" },
                    DefaultApiBaseUrl
                ).TrimEnd('/');

                return _cachedApiBaseUrl;
            }
        }

        /// <summary>
        /// Frontend Website URL. Auto-reads from .env (WEBSITE_URL or FRONTEND_URL).
        /// </summary>
        public static string WebsiteUrl
        {
            get
            {
                if (!string.IsNullOrEmpty(_cachedWebsiteUrl))
                    return _cachedWebsiteUrl;

                _cachedWebsiteUrl = LoadEnvKey(
                    new[] { "WEBSITE_URL", "FRONTEND_URL", "CLIENT_URL" },
                    DefaultWebsiteUrl
                ).TrimEnd('/');

                return _cachedWebsiteUrl;
            }
        }

        private static string LoadEnvKey(string[] targetKeys, string fallbackDefault)
        {
            string[] candidatePaths = new string[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), ".env"),
                Path.Combine(Application.dataPath, "..", ".env"),
                Path.Combine(Application.persistentDataPath, ".env")
            };

            foreach (var path in candidatePaths)
            {
                try
                {
                    string fullPath = Path.GetFullPath(path);
                    if (!File.Exists(fullPath)) continue;

                    var lines = File.ReadAllLines(fullPath);
                    foreach (var rawLine in lines)
                    {
                        string line = rawLine.Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;

                        int eqIdx = line.IndexOf('=');
                        if (eqIdx <= 0) continue;

                        string key = line.Substring(0, eqIdx).Trim();
                        string val = line.Substring(eqIdx + 1).Trim().Trim('"', '\'');

                        foreach (var targetKey in targetKeys)
                        {
                            if (string.Equals(key, targetKey, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(val))
                            {
                                Debug.Log($"[AuthConfig] Loaded {key} from .env: {val}");
                                return val;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AuthConfig] Could not read .env at {path}: {ex.Message}");
                }
            }

            return fallbackDefault;
        }
    }
}
