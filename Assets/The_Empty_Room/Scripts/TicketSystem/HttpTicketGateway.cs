using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.TicketSystem
{
    /// <summary>
    /// Production HTTP implementation of <see cref="ITicketGateway"/> with explicit request timeouts,
    /// instant offline detection, and safe cancellation support.
    /// </summary>
    public sealed class HttpTicketGateway : ITicketGateway
    {
        private readonly string _claimEndpointUrl;
        private readonly string _activeKeyEndpointUrl;
        private readonly int _timeoutSeconds;

        public HttpTicketGateway(
            string apiBaseUrl,
            string claimEndpointPath = "/api/tickets/claim",
            string activeKeyEndpointPath = "/api/tickets/my-key",
            int timeoutSeconds = 10)
        {
            string normalizedBase = (apiBaseUrl ?? string.Empty).TrimEnd('/');
            _claimEndpointUrl = CombineUrl(normalizedBase, claimEndpointPath);
            _activeKeyEndpointUrl = CombineUrl(normalizedBase, activeKeyEndpointPath);
            _timeoutSeconds = Mathf.Clamp(timeoutSeconds, 3, 30);
        }

        public IEnumerator ClaimTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<TicketClaimResult> onCompleted)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                onCompleted?.Invoke(TicketClaimResult.Failed(
                    TicketClaimOutcome.NotLoggedIn,
                    "Vui lòng đăng nhập tài khoản trước khi nhận vé quà tặng."));
                yield break;
            }

            if (IsDeviceOffline())
            {
                onCompleted?.Invoke(TicketClaimResult.Failed(
                    TicketClaimOutcome.NetworkOffline,
                    "Không có kết nối mạng. Hãy kiểm tra Wi-Fi rồi thử lại."));
                yield break;
            }

            using (UnityWebRequest request = CreateEmptyPostRequest(_claimEndpointUrl, bearerToken))
            {
                requestHandle?.RegisterCancelAction(() => SafelyAbortRequest(request));

                yield return request.SendWebRequest();

                if (requestHandle != null && requestHandle.IsCancelled)
                {
                    onCompleted?.Invoke(TicketClaimResult.Failed(
                        TicketClaimOutcome.Cancelled,
                        "Đã hủy yêu cầu."));
                    yield break;
                }

                TicketClaimResult result = MapClaimResponse(request);
                onCompleted?.Invoke(result);
            }
        }

        public IEnumerator FetchActiveTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<ActiveTicketStatus> onCompleted)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                onCompleted?.Invoke(ActiveTicketStatus.Failed("Bạn chưa đăng nhập tài khoản."));
                yield break;
            }

            if (IsDeviceOffline())
            {
                onCompleted?.Invoke(ActiveTicketStatus.Failed("Không có kết nối mạng."));
                yield break;
            }

            using (UnityWebRequest request = CreateGetRequest(_activeKeyEndpointUrl, bearerToken))
            {
                requestHandle?.RegisterCancelAction(() => SafelyAbortRequest(request));

                yield return request.SendWebRequest();

                if (requestHandle != null && requestHandle.IsCancelled)
                {
                    onCompleted?.Invoke(ActiveTicketStatus.Failed("Đã hủy yêu cầu."));
                    yield break;
                }

                ActiveTicketStatus status = MapActiveKeyResponse(request);
                onCompleted?.Invoke(status);
            }
        }

        private UnityWebRequest CreateEmptyPostRequest(string url, string bearerToken)
        {
            var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = _timeoutSeconds
            };
            request.SetRequestHeader("Accept", "application/json");
            request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            return request;
        }

        private UnityWebRequest CreateGetRequest(string url, string bearerToken)
        {
            var request = UnityWebRequest.Get(url);
            request.timeout = _timeoutSeconds;
            request.SetRequestHeader("Accept", "application/json");
            request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            return request;
        }

        private static TicketClaimResult MapClaimResponse(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                bool timedOut = IsTimeoutError(request.error);
                return timedOut
                    ? TicketClaimResult.Failed(
                        TicketClaimOutcome.RequestTimedOut,
                        "Máy chủ phản hồi quá lâu. Tờ vé vẫn còn nguyên — hãy thử lại nhé.")
                    : TicketClaimResult.Failed(
                        TicketClaimOutcome.NetworkOffline,
                        "Mất kết nối tới máy chủ. Hãy kiểm tra Wi-Fi rồi thử lại.");
            }

            long statusCode = request.responseCode;
            string rawBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            TicketApiResponseDto dto = TryParseDto(rawBody);
            string resolvedStatus = dto != null ? dto.ResolveStatus() : string.Empty;
            string resolvedCode = dto != null ? dto.ResolveCode() : string.Empty;
            string resolvedMessage = dto != null ? dto.ResolveMessage() : string.Empty;

            if (statusCode == 401)
            {
                return TicketClaimResult.Failed(
                    TicketClaimOutcome.Unauthorized,
                    string.IsNullOrWhiteSpace(resolvedMessage)
                        ? "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."
                        : resolvedMessage);
            }

            if (statusCode == 429)
            {
                return TicketClaimResult.Failed(
                    TicketClaimOutcome.ServerError,
                    string.IsNullOrWhiteSpace(resolvedMessage)
                        ? "Bạn thao tác quá nhanh. Vui lòng đợi vài giây rồi thử lại."
                        : resolvedMessage);
            }

            if (IsAlreadyHoldingStatus(resolvedStatus) || statusCode == 409)
            {
                return TicketClaimResult.AlreadyHolding(resolvedCode, resolvedMessage);
            }

            if (IsOutOfStockStatus(resolvedStatus) || statusCode == 404 || statusCode == 410)
            {
                return TicketClaimResult.OutOfStock(resolvedMessage);
            }

            bool isHttpSuccess = statusCode >= 200 && statusCode < 300;
            if (isHttpSuccess && !string.IsNullOrWhiteSpace(resolvedCode))
            {
                return TicketClaimResult.Succeeded(resolvedCode, resolvedMessage);
            }

            string fallbackError = !string.IsNullOrWhiteSpace(resolvedMessage)
                ? resolvedMessage
                : $"Lỗi máy chủ (HTTP {statusCode}). Tờ vé vẫn còn nguyên — hãy thử lại sau.";
            return TicketClaimResult.Failed(TicketClaimOutcome.ServerError, fallbackError);
        }

        private static ActiveTicketStatus MapActiveKeyResponse(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                return ActiveTicketStatus.Failed("Không thể kết nối tới máy chủ để kiểm tra trạng thái vé.");
            }

            long statusCode = request.responseCode;
            if (statusCode == 404)
            {
                return ActiveTicketStatus.None();
            }

            string rawBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            TicketApiResponseDto dto = TryParseDto(rawBody);
            if (statusCode < 200 || statusCode >= 300 || dto == null)
            {
                return ActiveTicketStatus.Failed($"Không thể kiểm tra vé quà tặng (HTTP {statusCode}).");
            }

            string code = dto.ResolveCode();
            string status = dto.ResolveStatus();

            if (IsNoKeyStatus(status))
            {
                return ActiveTicketStatus.None();
            }

            bool hasUnused = !string.IsNullOrWhiteSpace(code);
            return hasUnused ? ActiveTicketStatus.Active(code) : ActiveTicketStatus.None();
        }

        private static bool IsNoKeyStatus(string status)
        {
            return string.Equals(status, "NO_KEY", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "NONE", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "USED", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAlreadyHoldingStatus(string status)
        {
            return string.Equals(status, "HAS_UNUSED_KEY", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "ALREADY_HAS_UNUSED_KEY", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "ALREADY_CLAIMED", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOutOfStockStatus(string status)
        {
            return string.Equals(status, "OUT_OF_STOCK", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "OUT_OF_KEYS", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "NO_KEYS_AVAILABLE", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "EXHAUSTED", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDeviceOffline()
        {
            return Application.internetReachability == NetworkReachability.NotReachable;
        }

        private static bool IsTimeoutError(string errorMessage)
        {
            return !string.IsNullOrEmpty(errorMessage) &&
                   errorMessage.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void SafelyAbortRequest(UnityWebRequest request)
        {
            if (request == null || request.isDone)
                return;

            try
            {
                request.Abort();
            }
            catch
            {
                // Request may have already been disposed on the same frame.
            }
        }

        private static TicketApiResponseDto TryParseDto(string rawJson)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
                return null;

            try
            {
                return JsonUtility.FromJson<TicketApiResponseDto>(rawJson);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[HttpTicketGateway] Failed to parse JSON response: {ex.Message}");
                return null;
            }
        }

        private static string CombineUrl(string baseUrl, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return baseUrl;

            string trimmedPath = relativePath.Trim();
            if (trimmedPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmedPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return trimmedPath;
            }

            return trimmedPath.StartsWith("/")
                ? baseUrl + trimmedPath
                : baseUrl + "/" + trimmedPath;
        }
    }
}
