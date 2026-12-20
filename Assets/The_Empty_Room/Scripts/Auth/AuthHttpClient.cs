using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.Auth
{
    /// <summary>
    /// Low-level HTTP client helper handling UnityWebRequest execution,
    /// JSON serialization/deserialization, and network error handling.
    /// </summary>
    public static class AuthHttpClient
    {
        /// <summary>
        /// Sends a GET request with an optional Bearer token and provides both HTTP status code and parsed TResponse.
        /// </summary>
        public static IEnumerator GetJson<TResponse>(
            string url,
            Action<long, TResponse> onResponse,
            Action<string> onError,
            string bearerToken = null)
        {
            using var request = UnityWebRequest.Get(url);
            request.SetRequestHeader("Accept", "application/json");

            if (!string.IsNullOrEmpty(bearerToken))
            {
                request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            }

            yield return request.SendWebRequest();

            string responseText = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
#if UNITY_EDITOR
            Debug.Log($"[AuthHttpClient] GET {url} code {request.responseCode}. Response: {responseText}");
#else
            Debug.Log($"[AuthHttpClient] GET {url} code {request.responseCode}.");
#endif

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError)
            {
                string connErr = $"Network Connection Error: {request.error}";
                Debug.LogError($"[AuthHttpClient] {connErr}");
                onError?.Invoke(connErr);
                yield break;
            }

            if (string.IsNullOrEmpty(responseText))
            {
                string httpErr = $"HTTP {request.responseCode} {request.error}";
                Debug.LogError($"[AuthHttpClient] Empty response body: {httpErr}");
                onError?.Invoke(httpErr);
                yield break;
            }

            try
            {
                TResponse parsed = JsonUtility.FromJson<TResponse>(responseText);
                onResponse?.Invoke(request.responseCode, parsed);
            }
            catch (Exception ex)
            {
                string parseErr = $"Failed to parse response: {ex.Message} (HTTP {request.responseCode})";
                Debug.LogError($"[AuthHttpClient] {parseErr}");
                onError?.Invoke(parseErr);
            }
        }

        /// <summary>
        /// Sends a POST request with a JSON serialized body and parses the response into TResponse.
        /// </summary>
        public static IEnumerator PostJson<TResponse>(
            string url,
            object body,
            Action<TResponse> onSuccess,
            Action<string> onError,
            string bearerToken = null)
        {
            return SendPostJson<TResponse>(
                url,
                body,
                (_, parsed) => onSuccess?.Invoke(parsed),
                onError,
                bearerToken);
        }

        /// <summary>
        /// Sends a POST request with a JSON serialized body and provides both HTTP status code and parsed TResponse.
        /// </summary>
        public static IEnumerator PostJsonWithStatus<TResponse>(
            string url,
            object body,
            Action<long, TResponse> onResponse,
            Action<string> onError,
            string bearerToken = null)
        {
            return SendPostJson(url, body, onResponse, onError, bearerToken);
        }

        /// <summary>
        /// Sends a DELETE request with an optional Bearer token and parses the response into TResponse.
        /// </summary>
        public static IEnumerator DeleteJson<TResponse>(
            string url,
            Action<long, TResponse> onResponse,
            Action<string> onError,
            string bearerToken = null,
            int timeoutSeconds = 10)
        {
            return SendRawRequest(
                UnityWebRequest.kHttpVerbDELETE,
                url,
                null,
                (statusCode, rawBody) =>
                {
                    if (string.IsNullOrWhiteSpace(rawBody))
                    {
                        onResponse?.Invoke(statusCode, default);
                        return;
                    }

                    try
                    {
                        TResponse parsed = JsonUtility.FromJson<TResponse>(rawBody);
                        onResponse?.Invoke(statusCode, parsed);
                    }
                    catch (Exception ex)
                    {
                        string parseErr = $"Failed to parse response: {ex.Message} (HTTP {statusCode})";
                        Debug.LogError($"[AuthHttpClient] {parseErr}");
                        onError?.Invoke(parseErr);
                    }
                },
                onError,
                bearerToken,
                timeoutSeconds);
        }

        /// <summary>
        /// Sends a GET request and returns the raw HTTP status code and response body string.
        /// </summary>
        public static IEnumerator GetRaw(
            string url,
            Action<long, string> onResponse,
            Action<string> onError,
            string bearerToken = null,
            int timeoutSeconds = 10)
        {
            return SendRawRequest(
                UnityWebRequest.kHttpVerbGET,
                url,
                null,
                onResponse,
                onError,
                bearerToken,
                timeoutSeconds);
        }

        /// <summary>
        /// Sends a POST request with an optional JSON body and returns the raw HTTP status code and response body string.
        /// </summary>
        public static IEnumerator PostRaw(
            string url,
            string jsonBody,
            Action<long, string> onResponse,
            Action<string> onError,
            string bearerToken = null,
            int timeoutSeconds = 10)
        {
            return SendRawRequest(
                UnityWebRequest.kHttpVerbPOST,
                url,
                jsonBody,
                onResponse,
                onError,
                bearerToken,
                timeoutSeconds);
        }

        /// <summary>
        /// Sends a DELETE request and returns the raw HTTP status code and response body string.
        /// </summary>
        public static IEnumerator DeleteRaw(
            string url,
            Action<long, string> onResponse,
            Action<string> onError,
            string bearerToken = null,
            int timeoutSeconds = 10)
        {
            return SendRawRequest(
                UnityWebRequest.kHttpVerbDELETE,
                url,
                null,
                onResponse,
                onError,
                bearerToken,
                timeoutSeconds);
        }

        private static IEnumerator SendRawRequest(
            string method,
            string url,
            string jsonBody,
            Action<long, string> onResponse,
            Action<string> onError,
            string bearerToken,
            int timeoutSeconds)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                onError?.Invoke("Network Offline: Không có kết nối mạng.");
                yield break;
            }

            using var request = new UnityWebRequest(url, method);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Mathf.Clamp(timeoutSeconds, 3, 30);
            request.SetRequestHeader("Accept", "application/json");

            if (jsonBody != null)
            {
                byte[] payload = Encoding.UTF8.GetBytes(jsonBody);
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.SetRequestHeader("Content-Type", "application/json");
            }

            if (!string.IsNullOrEmpty(bearerToken))
            {
                request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            }

            yield return request.SendWebRequest();

            string responseText = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
#if UNITY_EDITOR
            Debug.Log($"[AuthHttpClient] {method} {url} code {request.responseCode}. Response: {responseText}");
#else
            Debug.Log($"[AuthHttpClient] {method} {url} code {request.responseCode}.");
#endif

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError)
            {
                string connErr = $"Network Connection Error: {request.error}";
                Debug.LogError($"[AuthHttpClient] {connErr}");
                onError?.Invoke(connErr);
                yield break;
            }

            onResponse?.Invoke(request.responseCode, responseText);
        }

        /// <summary>
        /// Sends a synchronous POST request with a short timeout, intended for OnApplicationQuit cleanup.
        /// </summary>
        public static void PostJsonSync(string url, object body, string bearerToken = null, int timeoutMs = 2000)
        {
            try
            {
                string json = JsonUtility.ToJson(body);
                byte[] payload = Encoding.UTF8.GetBytes(json);

                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Accept = "application/json";
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;

                if (!string.IsNullOrEmpty(bearerToken))
                {
                    request.Headers["Authorization"] = $"Bearer {bearerToken}";
                }

                request.ContentLength = payload.Length;
                using (Stream reqStream = request.GetRequestStream())
                {
                    reqStream.Write(payload, 0, payload.Length);
                }

                using var response = (HttpWebResponse)request.GetResponse();
                Debug.Log($"[AuthHttpClient] Sync POST {url} code {(int)response.StatusCode}.");
            }
            catch (WebException ex)
            {
                if (ex.Response is HttpWebResponse errResponse)
                {
                    Debug.LogWarning($"[AuthHttpClient] Sync POST {url} returned HTTP {(int)errResponse.StatusCode}: {ex.Message}");
                }
                else
                {
                    Debug.LogWarning($"[AuthHttpClient] Sync POST {url} failed: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthHttpClient] Sync POST {url} unexpected error: {ex.Message}");
            }
        }

        private static IEnumerator SendPostJson<TResponse>(
            string url,
            object body,
            Action<long, TResponse> onResponse,
            Action<string> onError,
            string bearerToken)
        {
            string json = JsonUtility.ToJson(body);
            byte[] payload = Encoding.UTF8.GetBytes(json);

            using var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Accept", "application/json");

            if (!string.IsNullOrEmpty(bearerToken))
            {
                request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            }

            yield return request.SendWebRequest();

            string responseText = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
#if UNITY_EDITOR
            Debug.Log($"[AuthHttpClient] POST {url} code {request.responseCode}. Response: {responseText}");
#else
            Debug.Log($"[AuthHttpClient] POST {url} code {request.responseCode}.");
#endif

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError)
            {
                string connErr = $"Network Connection Error: {request.error}";
                Debug.LogError($"[AuthHttpClient] {connErr}");
                onError?.Invoke(connErr);
                yield break;
            }

            if (string.IsNullOrEmpty(responseText))
            {
                string httpErr = $"HTTP {request.responseCode} {request.error}";
                Debug.LogError($"[AuthHttpClient] Empty response body: {httpErr}");
                onError?.Invoke(httpErr);
                yield break;
            }

            try
            {
                TResponse parsed = JsonUtility.FromJson<TResponse>(responseText);
                onResponse?.Invoke(request.responseCode, parsed);
            }
            catch (Exception ex)
            {
                string parseErr = $"Failed to parse response: {ex.Message} (HTTP {request.responseCode})";
                Debug.LogError($"[AuthHttpClient] {parseErr}");
                onError?.Invoke(parseErr);
            }
        }
    }
}
