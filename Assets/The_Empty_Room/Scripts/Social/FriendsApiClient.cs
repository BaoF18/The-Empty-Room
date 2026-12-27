using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TER.Auth;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.Social
{
    public enum FriendRelationStatus
    {
        None,
        PendingSent,
        PendingReceived,
        Friend
    }

    public sealed class FriendUserDto
    {
        public string UserId { get; }
        public string FriendshipId { get; }
        public string Username { get; }
        public bool IsOnline { get; }
        public string LastSeenAt { get; }
        public long? LastSeenSecondsAgo { get; }
        public float FetchedRealtime { get; }

        public FriendUserDto(
            string userId,
            string friendshipId,
            string username,
            bool isOnline,
            string lastSeenAt = null,
            long? lastSeenSecondsAgo = null,
            float fetchedRealtime = -1f)
        {
            UserId = userId ?? string.Empty;
            FriendshipId = friendshipId ?? string.Empty;
            Username = username ?? string.Empty;
            IsOnline = isOnline;
            LastSeenAt = lastSeenAt ?? string.Empty;
            LastSeenSecondsAgo = lastSeenSecondsAgo;
            FetchedRealtime = fetchedRealtime;
        }

        /// <summary>
        /// Computes elapsed seconds since last seen using server-provided lastSeenSecondsAgo
        /// plus local monotonic elapsed time (immune to client clock skew), falling back to UTC ISO-8601 LastSeenAt.
        /// </summary>
        public long? GetEffectiveSecondsAgo()
        {
            if (IsOnline)
            {
                return 0L;
            }

            if (LastSeenSecondsAgo.HasValue)
            {
                long elapsedSinceFetch = FetchedRealtime >= 0f
                    ? (long)Math.Max(0f, Time.realtimeSinceStartup - FetchedRealtime)
                    : 0L;
                return Math.Max(0L, LastSeenSecondsAgo.Value + elapsedSinceFetch);
            }

            if (!string.IsNullOrWhiteSpace(LastSeenAt) &&
                DateTime.TryParse(
                    LastSeenAt,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime parsedUtc))
            {
                long diffSeconds = (long)(DateTime.UtcNow - parsedUtc.ToUniversalTime()).TotalSeconds;
                return Math.Max(0L, diffSeconds);
            }

            return null;
        }

        public string GetFormattedPresenceVi()
        {
            return FormatPresenceStatusVi(IsOnline, GetEffectiveSecondsAgo());
        }

        public static string FormatPresenceStatusVi(bool isOnline, long? secondsAgo)
        {
            if (isOnline)
            {
                return "Đang trực tuyến";
            }

            if (!secondsAgo.HasValue)
            {
                return "Ngoại tuyến";
            }

            long sec = Math.Max(0L, secondsAgo.Value);
            if (sec < 60L)
            {
                return "Vừa truy cập";
            }

            if (sec < 3600L)
            {
                return $"{sec / 60L} phút trước";
            }

            if (sec < 86400L)
            {
                return $"{sec / 3600L} giờ trước";
            }

            if (sec < 2592000L)
            {
                return $"{sec / 86400L} ngày trước";
            }

            return $"{sec / 2592000L} tháng trước";
        }
    }

    public sealed class FriendRequestDto
    {
        public string FriendshipId { get; }
        public string FromUserId { get; }
        public string Username { get; }
        public bool IsOnline { get; }
        public string CreatedAt { get; }

        public FriendRequestDto(string friendshipId, string fromUserId, string username, bool isOnline, string createdAt)
        {
            FriendshipId = friendshipId ?? string.Empty;
            FromUserId = fromUserId ?? string.Empty;
            Username = username ?? string.Empty;
            IsOnline = isOnline;
            CreatedAt = createdAt ?? string.Empty;
        }
    }

    public sealed class FriendSearchResultDto
    {
        public string UserId { get; }
        public string Username { get; }
        public FriendRelationStatus RelationStatus { get; }
        public string RawRelationStatus { get; }
        public string FriendshipId { get; }
        public bool IsOnline { get; }

        public FriendSearchResultDto(
            string userId,
            string username,
            FriendRelationStatus relationStatus,
            string friendshipId,
            bool isOnline,
            string rawRelationStatus = null)
        {
            UserId = userId ?? string.Empty;
            Username = username ?? string.Empty;
            RelationStatus = relationStatus;
            RawRelationStatus = rawRelationStatus ?? string.Empty;
            FriendshipId = friendshipId ?? string.Empty;
            IsOnline = isOnline;
        }
    }

    public sealed class FriendsListResult<T>
    {
        public bool Success { get; }
        public List<T> Items { get; }
        public string Message { get; }
        public long StatusCode { get; }

        public FriendsListResult(bool success, List<T> items, string message, long statusCode)
        {
            Success = success;
            Items = items ?? new List<T>();
            Message = message ?? string.Empty;
            StatusCode = statusCode;
        }
    }

    public sealed class FriendActionResult
    {
        public bool Success { get; }
        public bool AutoAccepted { get; }
        public string Message { get; }
        public string ErrorCode { get; }
        public long StatusCode { get; }

        public FriendActionResult(bool success, bool autoAccepted, string message, long statusCode, string errorCode = null)
        {
            Success = success;
            AutoAccepted = autoAccepted;
            Message = message ?? string.Empty;
            ErrorCode = errorCode ?? string.Empty;
            StatusCode = statusCode;
        }
    }

    /// <summary>
    /// REST client for the Backend Friends endpoints (/api/friends/*).
    /// Shares AuthManager JWT, unified 401 session revocation, and AuthHttpClient transport.
    /// </summary>
    public static class FriendsApiClient
    {
        [Serializable]
        private sealed class SendFriendRequestBody
        {
            public string targetUserId;
        }

        private static string BaseUrl => (AuthManager.ApiBaseUrl ?? string.Empty).TrimEnd('/');

        private static string CurrentToken => AuthManager.Instance != null ? AuthManager.Instance.Token : null;

        public static IEnumerator GetFriends(Action<FriendsListResult<FriendUserDto>> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendsListResult<FriendUserDto>(false, null, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends";
            yield return AuthHttpClient.GetRaw(
                url,
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể tải danh sách bạn bè.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendsListResult<FriendUserDto>(false, null, err, statusCode));
                        return;
                    }

                    List<object> rawList = ExtractArray(root, "friends", "items", "list");
                    var items = new List<FriendUserDto>();
                    float fetchedRealtime = Time.realtimeSinceStartup;
                    if (rawList != null)
                    {
                        for (int i = 0; i < rawList.Count; i++)
                        {
                            if (!(rawList[i] is Dictionary<string, object> row)) continue;

                            Dictionary<string, object> nestedUser = SimpleJson.GetObject(row, "friend", "user", "targetUser");
                            string userId = SimpleJson.GetString(row, "friendUserId", "userId", "id");
                            if (string.IsNullOrEmpty(userId) && nestedUser != null)
                            {
                                userId = SimpleJson.GetString(nestedUser, "id", "userId");
                            }

                            string friendshipId = SimpleJson.GetString(row, "friendshipId");
                            string username = SimpleJson.GetString(row, "username", "friendUsername", "name", "displayName");
                            if (string.IsNullOrEmpty(username) && nestedUser != null)
                            {
                                username = SimpleJson.GetString(nestedUser, "username", "name", "displayName");
                            }

                            bool isOnline = ReadBool(row, nestedUser, "isOnline", "online", "isActive");
                            string lastSeenAt = ReadString(row, nestedUser, "lastSeenAt", "lastSeenAtUtc", "lastActiveAt", "lastOnlineAt");
                            long? lastSeenSecondsAgo = ReadNullableLong(row, nestedUser, "lastSeenSecondsAgo", "lastSeenSeconds", "secondsSinceLastSeen");

                            if (!string.IsNullOrWhiteSpace(userId) || !string.IsNullOrWhiteSpace(username))
                            {
                                items.Add(new FriendUserDto(
                                    userId,
                                    friendshipId,
                                    username,
                                    isOnline,
                                    lastSeenAt,
                                    lastSeenSecondsAgo,
                                    fetchedRealtime));
                            }
                        }
                    }

                    onCompleted?.Invoke(new FriendsListResult<FriendUserDto>(true, items, string.Empty, statusCode));
                },
                error => onCompleted?.Invoke(new FriendsListResult<FriendUserDto>(false, null, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator GetIncomingRequests(Action<FriendsListResult<FriendRequestDto>> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendsListResult<FriendRequestDto>(false, null, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/requests";
            yield return AuthHttpClient.GetRaw(
                url,
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể tải lời mời kết bạn.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendsListResult<FriendRequestDto>(false, null, err, statusCode));
                        return;
                    }

                    List<object> rawList = ExtractArray(root, "incoming", "requests", "received", "items");
                    var items = new List<FriendRequestDto>();
                    if (rawList != null)
                    {
                        for (int i = 0; i < rawList.Count; i++)
                        {
                            if (!(rawList[i] is Dictionary<string, object> row)) continue;

                            Dictionary<string, object> senderObj = SimpleJson.GetObject(row, "requester", "sender", "fromUser", "user");
                            string friendshipId = SimpleJson.GetString(row, "friendshipId", "requestId", "id");
                            string fromUserId = SimpleJson.GetString(row, "requesterUserId", "fromUserId", "senderId", "userId");
                            if (string.IsNullOrEmpty(fromUserId) && senderObj != null)
                            {
                                fromUserId = SimpleJson.GetString(senderObj, "id", "userId");
                            }

                            string username = SimpleJson.GetString(row, "requesterUsername", "fromUsername", "senderUsername", "username", "name");
                            if (string.IsNullOrEmpty(username) && senderObj != null)
                            {
                                username = SimpleJson.GetString(senderObj, "username", "name", "displayName");
                            }

                            // Privacy: never expose online status for pending (non-accepted) friend requests.
                            string createdAt = SimpleJson.GetString(row, "createdAt", "requestedAt");

                            if (!string.IsNullOrWhiteSpace(friendshipId) || !string.IsNullOrWhiteSpace(username))
                            {
                                items.Add(new FriendRequestDto(friendshipId, fromUserId, username, false, createdAt));
                            }
                        }
                    }

                    onCompleted?.Invoke(new FriendsListResult<FriendRequestDto>(true, items, string.Empty, statusCode));
                },
                error => onCompleted?.Invoke(new FriendsListResult<FriendRequestDto>(false, null, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator SearchUsers(string query, Action<FriendsListResult<FriendSearchResultDto>> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendsListResult<FriendSearchResultDto>(false, null, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            string trimmed = query != null ? query.Trim() : string.Empty;
            if (trimmed.Length < 2)
            {
                onCompleted?.Invoke(new FriendsListResult<FriendSearchResultDto>(false, null, "Nhập ít nhất 2 ký tự để tìm kiếm.", 400));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/search?q={UnityWebRequest.EscapeURL(trimmed)}";
            yield return AuthHttpClient.GetRaw(
                url,
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể tìm kiếm người chơi.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendsListResult<FriendSearchResultDto>(false, null, err, statusCode));
                        return;
                    }

                    List<object> rawList = ExtractArray(root, "users", "results", "items");
                    var items = new List<FriendSearchResultDto>();
                    if (rawList != null)
                    {
                        for (int i = 0; i < rawList.Count; i++)
                        {
                            if (!(rawList[i] is Dictionary<string, object> row)) continue;

                            string userId = SimpleJson.GetString(row, "userId", "id");
                            string username = SimpleJson.GetString(row, "username", "name", "displayName");
                            string relationRaw = SimpleJson.GetString(row, "relationStatus", "friendshipStatus", "friendStatus", "status");
                            string friendshipId = SimpleJson.GetString(row, "friendshipId", "requestId");
                            // Privacy: never expose online presence on public search results.
                            FriendRelationStatus parsedRelation = ParseRelationStatus(relationRaw);

#if UNITY_EDITOR
                            Debug.Log($"[FriendsApi] Search row: userId='{userId}', username='{username}', relationRaw='{relationRaw}', parsed={parsedRelation}, friendshipId='{friendshipId}'.");
#endif

                            if (!string.IsNullOrWhiteSpace(userId) || !string.IsNullOrWhiteSpace(username))
                            {
                                items.Add(new FriendSearchResultDto(
                                    userId,
                                    username,
                                    parsedRelation,
                                    friendshipId,
                                    false,
                                    relationRaw));
                            }
                        }
                    }

                    onCompleted?.Invoke(new FriendsListResult<FriendSearchResultDto>(true, items, string.Empty, statusCode));
                },
                error => onCompleted?.Invoke(new FriendsListResult<FriendSearchResultDto>(false, null, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator SendFriendRequest(string targetUserId, Action<FriendActionResult> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(targetUserId))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Không tìm thấy người chơi mục tiêu.", 400));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/requests";
            string json = JsonUtility.ToJson(new SendFriendRequestBody { targetUserId = targetUserId.Trim() });

            yield return AuthHttpClient.PostRaw(
                url,
                json,
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể gửi lời mời kết bạn.", out Dictionary<string, object> root, out string err))
                    {
                        string errorCode = ExtractErrorCode(root);
                        onCompleted?.Invoke(new FriendActionResult(false, false, err, statusCode, errorCode));
                        return;
                    }

                    Dictionary<string, object> dataObj = SimpleJson.GetObject(root, "data");
                    bool autoAccepted = ReadBool(dataObj, root, "autoAccepted");
                    string msg = root != null ? SimpleJson.GetString(root, "message") : string.Empty;
                    if (string.IsNullOrWhiteSpace(msg))
                    {
                        msg = autoAccepted ? "Đã trở thành bạn bè!" : "Đã gửi lời mời kết bạn!";
                    }

                    onCompleted?.Invoke(new FriendActionResult(true, autoAccepted, msg, statusCode));
                },
                error => onCompleted?.Invoke(new FriendActionResult(false, false, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator AcceptFriendRequest(string friendshipId, Action<FriendActionResult> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(friendshipId))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Không tìm thấy lời mời kết bạn.", 400));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/requests/{UnityWebRequest.EscapeURL(friendshipId.Trim())}/accept";
            yield return AuthHttpClient.PostRaw(
                url,
                "{}",
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể chấp nhận lời mời.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendActionResult(false, false, err, statusCode, ExtractErrorCode(root)));
                        return;
                    }

                    string msg = root != null ? SimpleJson.GetString(root, "message") : string.Empty;
                    onCompleted?.Invoke(new FriendActionResult(true, true, string.IsNullOrWhiteSpace(msg) ? "Đã chấp nhận kết bạn!" : msg, statusCode));
                },
                error => onCompleted?.Invoke(new FriendActionResult(false, false, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator RejectFriendRequest(string friendshipId, Action<FriendActionResult> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(friendshipId))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Không tìm thấy lời mời kết bạn.", 400));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/requests/{UnityWebRequest.EscapeURL(friendshipId.Trim())}/reject";
            yield return AuthHttpClient.PostRaw(
                url,
                "{}",
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể từ chối lời mời.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendActionResult(false, false, err, statusCode));
                        return;
                    }

                    string msg = root != null ? SimpleJson.GetString(root, "message") : string.Empty;
                    onCompleted?.Invoke(new FriendActionResult(true, false, string.IsNullOrWhiteSpace(msg) ? "Đã từ chối lời mời." : msg, statusCode));
                },
                error => onCompleted?.Invoke(new FriendActionResult(false, false, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        public static IEnumerator RemoveFriend(string friendUserId, Action<FriendActionResult> onCompleted)
        {
            string token = CurrentToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Bạn chưa đăng nhập.", 401));
                yield break;
            }

            if (string.IsNullOrWhiteSpace(friendUserId))
            {
                onCompleted?.Invoke(new FriendActionResult(false, false, "Không tìm thấy người bạn cần xóa.", 400));
                yield break;
            }

            string url = $"{BaseUrl}/api/friends/{UnityWebRequest.EscapeURL(friendUserId.Trim())}";
            yield return AuthHttpClient.DeleteRaw(
                url,
                (statusCode, rawBody) =>
                {
                    if (!ValidateHttpSuccess(statusCode, rawBody, "Không thể hủy kết bạn.", out Dictionary<string, object> root, out string err))
                    {
                        onCompleted?.Invoke(new FriendActionResult(false, false, err, statusCode));
                        return;
                    }

                    string msg = root != null ? SimpleJson.GetString(root, "message") : string.Empty;
                    onCompleted?.Invoke(new FriendActionResult(true, false, string.IsNullOrWhiteSpace(msg) ? "Đã hủy kết bạn." : msg, statusCode));
                },
                error => onCompleted?.Invoke(new FriendActionResult(false, false, MapNetworkError(error), 0)),
                bearerToken: token);
        }

        private static bool ValidateHttpSuccess(
            long statusCode,
            string rawBody,
            string defaultError,
            out Dictionary<string, object> root,
            out string errorMessage)
        {
            root = null;
            errorMessage = string.Empty;

            if (!string.IsNullOrWhiteSpace(rawBody))
            {
                object parsed = SimpleJson.Parse(rawBody);
                if (parsed is Dictionary<string, object> dict)
                {
                    root = dict;
                }
                else if (parsed is List<object> array)
                {
                    root = new Dictionary<string, object>(StringComparer.Ordinal) { ["data"] = array };
                }
            }

            if (statusCode == 401)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
                AuthManager.Instance?.HandleUnauthorizedResponse(401, errorMessage);
                return false;
            }

            if (statusCode == 429)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, "Thao tác quá nhanh. Vui lòng đợi vài giây.");
                return false;
            }

            if (statusCode == 403)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, "Bạn không có quyền thực hiện thao tác này.");
                return false;
            }

            if (statusCode == 409)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, "Yêu cầu bị trùng hoặc đã tồn tại.");
                return false;
            }

            if (statusCode < 200 || statusCode >= 300)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, $"{defaultError} (HTTP {statusCode})");
                return false;
            }

            if (root != null && SimpleJson.TryGetBool(root, out bool successFlag, "success") && !successFlag)
            {
                errorMessage = SimpleJson.ExtractErrorMessage(root, defaultError);
                return false;
            }

            return true;
        }

        private static List<object> ExtractArray(Dictionary<string, object> root, params string[] nestedKeys)
        {
            if (root == null)
            {
                return null;
            }

            List<object> directData = SimpleJson.GetArray(root, "data");
            if (directData != null)
            {
                return directData;
            }

            Dictionary<string, object> dataObj = SimpleJson.GetObject(root, "data");
            if (dataObj != null)
            {
                List<object> nested = SimpleJson.GetArray(dataObj, nestedKeys);
                if (nested != null)
                {
                    return nested;
                }
            }

            return SimpleJson.GetArray(root, nestedKeys);
        }

        private static bool ReadBool(Dictionary<string, object> primary, Dictionary<string, object> fallback, params string[] keys)
        {
            if (primary != null && SimpleJson.TryGetBool(primary, out bool v1, keys))
            {
                return v1;
            }

            if (fallback != null && SimpleJson.TryGetBool(fallback, out bool v2, keys))
            {
                return v2;
            }

            return false;
        }

        private static string ReadString(Dictionary<string, object> primary, Dictionary<string, object> fallback, params string[] keys)
        {
            string s1 = SimpleJson.GetString(primary, keys);
            if (!string.IsNullOrWhiteSpace(s1))
            {
                return s1;
            }

            return SimpleJson.GetString(fallback, keys);
        }

        private static long? ReadNullableLong(Dictionary<string, object> primary, Dictionary<string, object> fallback, params string[] keys)
        {
            if (primary != null && SimpleJson.TryGetLong(primary, out long v1, keys))
            {
                return v1;
            }

            if (fallback != null && SimpleJson.TryGetLong(fallback, out long v2, keys))
            {
                return v2;
            }

            return null;
        }

        private static FriendRelationStatus ParseRelationStatus(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return FriendRelationStatus.None;
            }

            string normalized = raw.Trim().ToUpperInvariant();
            switch (normalized)
            {
                case "FRIEND":
                case "FRIENDS":
                case "ACCEPTED":
                    return FriendRelationStatus.Friend;

                case "PENDING_SENT":
                case "REQUEST_SENT":
                case "SENT":
                case "OUTGOING":
                case "OUTGOING_PENDING":
                    return FriendRelationStatus.PendingSent;

                case "PENDING_RECEIVED":
                case "REQUEST_RECEIVED":
                case "RECEIVED":
                case "INCOMING":
                case "INCOMING_PENDING":
                    return FriendRelationStatus.PendingReceived;

                default:
                    return FriendRelationStatus.None;
            }
        }

        private static string ExtractErrorCode(Dictionary<string, object> root)
        {
            if (root == null)
            {
                return string.Empty;
            }

            string code = SimpleJson.GetString(root, "errorCode", "code");
            if (!string.IsNullOrWhiteSpace(code))
            {
                return code;
            }

            Dictionary<string, object> data = SimpleJson.GetObject(root, "data");
            return data != null ? SimpleJson.GetString(data, "errorCode", "code") : string.Empty;
        }

        private static string MapNetworkError(string rawError)
        {
            if (!string.IsNullOrWhiteSpace(rawError) &&
                rawError.IndexOf("Offline", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Không có kết nối mạng. Vui lòng kiểm tra Wi-Fi.";
            }

            return "Không thể kết nối máy chủ. Vui lòng thử lại.";
        }
    }
}

