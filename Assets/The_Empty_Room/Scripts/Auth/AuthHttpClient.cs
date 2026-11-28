using System;
using System.Collections;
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
        /// Sends a POST request with a JSON serialized body and parses the response into TResponse.
        /// </summary>
        public static IEnumerator PostJson<TResponse>(
            string url,
            object body,
            Action<TResponse> onSuccess,
            Action<string> onError)
        {
            string json = JsonUtility.ToJson(body);
            byte[] payload = Encoding.UTF8.GetBytes(json);

            using var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Accept", "application/json");

            yield return request.SendWebRequest();

            string responseText = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            Debug.Log($"[AuthHttpClient] POST {url} code {request.responseCode}. Response: {responseText}");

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
                onSuccess?.Invoke(parsed);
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
