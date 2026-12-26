using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TER.Auth;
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
        private readonly string _myTicketsEndpointUrl;
        private readonly string _sendToFriendEndpointUrl;
        private readonly int _timeoutSeconds;

        public HttpTicketGateway(
            string apiBaseUrl,
            string claimEndpointPath = "/api/tickets/claim",
            string activeKeyEndpointPath = "/api/tickets/my-key",
            int timeoutSeconds = 10,
            string myTicketsEndpointPath = "/api/tickets/my-tickets",
            string sendToFriendEndpointPath = "/api/tickets/send-to-friend")
        {
            string normalizedBase = (apiBaseUrl ?? string.Empty).TrimEnd('/');
            _claimEndpointUrl = CombineUrl(normalizedBase, claimEndpointPath);
            _activeKeyEndpointUrl = CombineUrl(normalizedBase, activeKeyEndpointPath);
            _myTicketsEndpointUrl = CombineUrl(normalizedBase, myTicketsEndpointPath);
            _sendToFriendEndpointUrl = CombineUrl(normalizedBase, sendToFriendEndpointPath);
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

        public IEnumerator FetchMyTickets(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<MyTicketsStatus> onCompleted)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                onCompleted?.Invoke(MyTicketsStatus.Failed("Bạn chưa đăng nhập tài khoản.", 401));
                yield break;
            }

            if (IsDeviceOffline())
            {
                onCompleted?.Invoke(MyTicketsStatus.Failed("Không có kết nối mạng."));
                yield break;
            }

            bool fallbackToLegacyKey = false;
            MyTicketsStatus primaryResult = null;

            using (UnityWebRequest request = CreateGetRequest(_myTicketsEndpointUrl, bearerToken))
            {
                requestHandle?.RegisterCancelAction(() => SafelyAbortRequest(request));

                yield return request.SendWebRequest();

                if (requestHandle != null && requestHandle.IsCancelled)
                {
                    onCompleted?.Invoke(MyTicketsStatus.Failed("Đã hủy yêu cầu."));
                    yield break;
                }

                if (request.result != UnityWebRequest.Result.ConnectionError && request.responseCode == 404)
                {
                    fallbackToLegacyKey = true;
                }
                else
                {
                    primaryResult = MapMyTicketsResponse(request);
                }
            }

            if (!fallbackToLegacyKey)
            {
                onCompleted?.Invoke(primaryResult ?? MyTicketsStatus.Failed("Không thể tải số lượng vé."));
                yield break;
            }

            // Legacy fallback when the backend only exposes GET /api/tickets/my-key.
            yield return FetchActiveTicketKey(
                bearerToken,
                requestHandle,
                legacy =>
                {
                    if (legacy == null || !legacy.RequestSucceeded)
                    {
                        onCompleted?.Invoke(MyTicketsStatus.Failed(
                            legacy != null ? legacy.Message : "Không thể kiểm tra vé quà tặng."));
                        return;
                    }

                    int fallbackCount = legacy.HasUnusedKey ? Mathf.Max(1, legacy.AvailableCount) : 0;
                    onCompleted?.Invoke(MyTicketsStatus.Succeeded(fallbackCount));
                });
        }

        public IEnumerator SendTicketToFriend(
            string bearerToken,
            string friendUserId,
            TicketRequestHandle requestHandle,
            Action<SendTicketResult> onCompleted)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                onCompleted?.Invoke(SendTicketResult.Failed("Vui lòng đăng nhập lại.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(friendUserId))
            {
                onCompleted?.Invoke(SendTicketResult.Failed("Không tìm thấy mã người nhận.", 400));
                yield break;
            }

            if (IsDeviceOffline())
            {
                onCompleted?.Invoke(SendTicketResult.Failed("Không có kết nối mạng. Hãy kiểm tra Wi-Fi rồi thử lại."));
                yield break;
            }

            var payloadObj = new SendTicketToFriendRequestDto { friendUserId = friendUserId.Trim() };
            string json = JsonUtility.ToJson(payloadObj);

            using (UnityWebRequest request = CreateJsonPostRequest(_sendToFriendEndpointUrl, json, bearerToken))
            {
                requestHandle?.RegisterCancelAction(() => SafelyAbortRequest(request));

                yield return request.SendWebRequest();

                if (requestHandle != null && requestHandle.IsCancelled)
                {
                    onCompleted?.Invoke(SendTicketResult.Failed("Đã hủy yêu cầu."));
                    yield break;
                }

                onCompleted?.Invoke(MapSendTicketResponse(request));
            }
        }

        [Serializable]
        private sealed class SendTicketToFriendRequestDto
        {
            public string friendUserId;
        }

        private UnityWebRequest CreateJsonPostRequest(string url, string jsonBody, string bearerToken)
        {
            byte[] payload = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(payload),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = _timeoutSeconds
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Accept", "application/json");
            request.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            return request;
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
            string resolvedTicketId = dto != null ? dto.ResolveTicketId() : string.Empty;
            string resolvedMessage = dto != null ? dto.ResolveMessage() : string.Empty;
            int resolvedOwnedCount = dto != null ? dto.ResolveAvailableCount() : 0;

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
                return TicketClaimResult.AlreadyHolding(
                    resolvedCode,
                    resolvedMessage,
                    resolvedTicketId,
                    Mathf.Max(1, resolvedOwnedCount));
            }

            if (IsOutOfStockStatus(resolvedStatus) || statusCode == 404 || statusCode == 410)
            {
                return TicketClaimResult.OutOfStock(resolvedMessage);
            }

            bool isHttpSuccess = statusCode >= 200 && statusCode < 300;
            bool hasClaimedConfirmation = IsClaimedStatus(resolvedStatus) ||
                                          !string.IsNullOrWhiteSpace(resolvedTicketId) ||
                                          !string.IsNullOrWhiteSpace(resolvedCode);
            if (isHttpSuccess && hasClaimedConfirmation)
            {
                return TicketClaimResult.Succeeded(
                    resolvedCode,
                    resolvedMessage,
                    resolvedTicketId,
                    Mathf.Max(1, resolvedOwnedCount));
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
            string ticketId = dto.ResolveTicketId();
            string status = dto.ResolveStatus();

            if (IsNoKeyStatus(status))
            {
                return ActiveTicketStatus.None();
            }

            bool hasUnused = dto.ResolveHasActiveTicket() ||
                             IsAlreadyHoldingStatus(status) ||
                             !string.IsNullOrWhiteSpace(ticketId) ||
                             !string.IsNullOrWhiteSpace(code);
            if (!hasUnused)
            {
                return ActiveTicketStatus.None();
            }

            int availableCount = Mathf.Max(1, dto.ResolveAvailableCount());
            return ActiveTicketStatus.Active(code, ticketId, availableCount);
        }

        private static MyTicketsStatus MapMyTicketsResponse(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                return MyTicketsStatus.Failed("Không thể kết nối tới máy chủ để kiểm tra vé.");
            }

            long statusCode = request.responseCode;
            string rawBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            Dictionary<string, object> root = SimpleJson.ParseObject(rawBody);

            if (statusCode == 401)
            {
                string msg = SimpleJson.ExtractErrorMessage(root, "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
                return MyTicketsStatus.Failed(msg, 401);
            }

            if (statusCode < 200 || statusCode >= 300)
            {
                string err = SimpleJson.ExtractErrorMessage(root, $"Không thể tải danh sách vé (HTTP {statusCode}).");
                return MyTicketsStatus.Failed(err, statusCode);
            }

            if (root == null)
            {
                return MyTicketsStatus.Succeeded(0, Array.Empty<TicketSummaryItem>(), null, statusCode);
            }

            Dictionary<string, object> dataObj = SimpleJson.GetObject(root, "data");
            Dictionary<string, object> primaryScope = dataObj ?? root;

            List<object> rawItems =
                SimpleJson.GetArray(primaryScope, "tickets", "items", "availableTickets") ??
                SimpleJson.GetArray(root, "data", "tickets", "items");

            var parsedItems = new List<TicketSummaryItem>();
            int activeFromItems = 0;

            if (rawItems != null)
            {
                for (int i = 0; i < rawItems.Count; i++)
                {
                    if (!(rawItems[i] is Dictionary<string, object> itemObj))
                    {
                        continue;
                    }

                    string id = SimpleJson.GetString(itemObj, "id", "ticketId");
                    string source = SimpleJson.GetString(itemObj, "source", "origin", "type");
                    string sender = SimpleJson.GetString(itemObj, "senderUsername", "fromUsername", "giftedByUsername", "senderName");
                    if (string.IsNullOrEmpty(sender))
                    {
                        Dictionary<string, object> senderObj = SimpleJson.GetObject(itemObj, "sender", "fromUser", "giftedBy");
                        if (senderObj != null)
                        {
                            sender = SimpleJson.GetString(senderObj, "username", "name");
                        }
                    }

                    string status = SimpleJson.GetString(itemObj, "status");
                    string createdAt = SimpleJson.GetString(itemObj, "createdAt", "claimedAt", "receivedAt");
                    parsedItems.Add(new TicketSummaryItem(id, source, sender, status, createdAt));

                    bool isUsed = string.Equals(status, "USED", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(status, "REDEEMED", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(status, "EXPIRED", StringComparison.OrdinalIgnoreCase);
                    if (!isUsed)
                    {
                        activeFromItems++;
                    }
                }
            }

            int availableCount;
            if (SimpleJson.TryGetInt(primaryScope, out int explicitCount, "availableCount", "unusedCount", "count", "totalAvailable", "ticketCount"))
            {
                availableCount = Mathf.Max(0, explicitCount);
            }
            else if (SimpleJson.TryGetInt(root, out int rootCount, "availableCount", "unusedCount", "count", "totalAvailable"))
            {
                availableCount = Mathf.Max(0, rootCount);
            }
            else if (rawItems != null)
            {
                availableCount = activeFromItems;
            }
            else if (SimpleJson.TryGetBool(primaryScope, out bool hasUnused, "hasUnusedKey", "hasKey", "hasAvailableTicket"))
            {
                availableCount = hasUnused ? 1 : 0;
            }
            else
            {
                availableCount = 0;
            }

            return MyTicketsStatus.Succeeded(availableCount, parsedItems, SimpleJson.GetString(root, "message"), statusCode);
        }

        private static SendTicketResult MapSendTicketResponse(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                bool timedOut = IsTimeoutError(request.error);
                return SendTicketResult.Failed(timedOut
                    ? "Máy chủ phản hồi quá lâu. Vui lòng thử lại."
                    : "Không có kết nối mạng. Vui lòng thử lại.");
            }

            long statusCode = request.responseCode;
            string rawBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
            Dictionary<string, object> root = SimpleJson.ParseObject(rawBody);

            if (statusCode == 401)
            {
                return SendTicketResult.Failed(
                    SimpleJson.ExtractErrorMessage(root, "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."),
                    401);
            }

            if (statusCode == 429)
            {
                return SendTicketResult.Failed(
                    SimpleJson.ExtractErrorMessage(root, "Bạn thao tác quá nhanh. Vui lòng đợi vài giây."),
                    429);
            }

            if (statusCode == 403)
            {
                return SendTicketResult.Failed(
                    SimpleJson.ExtractErrorMessage(root, "Bạn chỉ có thể tặng thẻ cho người đã kết bạn."),
                    403);
            }

            if (statusCode == 409 || statusCode == 400 || statusCode == 404)
            {
                return SendTicketResult.Failed(
                    SimpleJson.ExtractErrorMessage(root, "Không Đủ Thẻ Quà Tặng !!"),
                    statusCode);
            }

            if (statusCode >= 200 && statusCode < 300)
            {
                bool explicitFailure = root != null &&
                                       SimpleJson.TryGetBool(root, out bool successFlag, "success") &&
                                       !successFlag;
                if (explicitFailure)
                {
                    return SendTicketResult.Failed(
                        SimpleJson.ExtractErrorMessage(root, "Không thể tặng thẻ quà tặng."),
                        statusCode);
                }

                Dictionary<string, object> dataObj = SimpleJson.GetObject(root, "data");
                int remaining = -1;
                if (dataObj != null && SimpleJson.TryGetInt(dataObj, out int remData, "remainingCount", "availableCount", "senderAvailableCount"))
                {
                    remaining = remData;
                }
                else if (root != null && SimpleJson.TryGetInt(root, out int remRoot, "remainingCount", "availableCount"))
                {
                    remaining = remRoot;
                }

                string msg = root != null ? SimpleJson.GetString(root, "message") : string.Empty;
                return SendTicketResult.Succeeded(msg, remaining, statusCode);
            }

            return SendTicketResult.Failed(
                SimpleJson.ExtractErrorMessage(root, $"Lỗi máy chủ (HTTP {statusCode}). Vui lòng thử lại."),
                statusCode);
        }

        private static bool IsClaimedStatus(string status)
        {
            return string.Equals(status, "CLAIMED", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);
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
