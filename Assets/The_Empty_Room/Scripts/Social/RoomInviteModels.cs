using System;
using UnityEngine;

namespace TER.Social
{
    /// <summary>
    /// Immutable payload representing a real-time room invitation pushed from the backend WebSocket hub.
    /// Carries Unity Lobby/Relay join details so accepting joins directly via SessionManager.
    /// </summary>
    public sealed class RoomInviteDto
    {
        public string InviteId { get; }
        public string InviterUserId { get; }
        public string InviterUsername { get; }
        public string TargetUserId { get; }
        public string RoomName { get; }
        public string LobbyCode { get; }
        public string SessionId { get; }
        public string RoomPassword { get; }
        public DateTime CreatedAtUtc { get; }
        public DateTime ExpiresAtUtc { get; }
        public float ReceivedRealtime { get; private set; }
        public float TtlSeconds { get; }

        public RoomInviteDto(
            string inviteId,
            string inviterUserId,
            string inviterUsername,
            string targetUserId,
            string roomName,
            string lobbyCode,
            string sessionId,
            string roomPassword,
            DateTime createdAtUtc,
            DateTime expiresAtUtc,
            float receivedRealtime)
        {
            InviteId = inviteId ?? string.Empty;
            InviterUserId = inviterUserId ?? string.Empty;
            InviterUsername = string.IsNullOrWhiteSpace(inviterUsername) ? "Người chơi" : inviterUsername.Trim();
            TargetUserId = targetUserId ?? string.Empty;
            RoomName = string.IsNullOrWhiteSpace(roomName) ? "Phòng chơi" : roomName.Trim();
            LobbyCode = lobbyCode ?? string.Empty;
            SessionId = sessionId ?? string.Empty;
            RoomPassword = roomPassword ?? string.Empty;
            CreatedAtUtc = createdAtUtc;
            ExpiresAtUtc = expiresAtUtc;
            ReceivedRealtime = receivedRealtime;

            // Derive TTL from server timestamps to remain immune to client clock skew.
            double serverTtl = (expiresAtUtc - createdAtUtc).TotalSeconds;
            if (serverTtl < 5d || serverTtl > 300d)
            {
                serverTtl = 60d;
            }

            TtlSeconds = (float)serverTtl;
        }

        public void StampReceivedRealtime(float realtimeSinceStartup)
        {
            if (ReceivedRealtime < 0f)
            {
                ReceivedRealtime = realtimeSinceStartup;
            }
        }

        public float RemainingSeconds => ReceivedRealtime < 0f
            ? TtlSeconds
            : Mathf.Max(0f, (ReceivedRealtime + TtlSeconds) - Time.realtimeSinceStartup);

        public bool IsExpired => RemainingSeconds <= 0f;

        public float NormalizedRemaining => TtlSeconds > 0.01f ? Mathf.Clamp01(RemainingSeconds / TtlSeconds) : 0f;

        public bool HasJoinTarget => !string.IsNullOrWhiteSpace(LobbyCode) || !string.IsNullOrWhiteSpace(SessionId);
    }

    public sealed class SendRoomInviteResult
    {
        public bool Success { get; }
        public bool DeliveredRealtime { get; }
        public string InviteId { get; }
        public int CooldownSeconds { get; }
        public string Message { get; }
        public string ErrorCode { get; }
        public long StatusCode { get; }

        public SendRoomInviteResult(
            bool success,
            bool deliveredRealtime,
            string inviteId,
            int cooldownSeconds,
            string message,
            long statusCode,
            string errorCode = null)
        {
            Success = success;
            DeliveredRealtime = deliveredRealtime;
            InviteId = inviteId ?? string.Empty;
            CooldownSeconds = cooldownSeconds;
            Message = message ?? string.Empty;
            StatusCode = statusCode;
            ErrorCode = errorCode ?? string.Empty;
        }
    }
}
