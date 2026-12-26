using System;
using System.Collections.Generic;
using TER.Items;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Represents all possible outcomes when attempting to claim a gift ticket key from the backend.
    /// </summary>
    public enum TicketClaimOutcome
    {
        Claimed,
        AlreadyHoldingUnusedKey,
        OutOfStock,
        NotLoggedIn,
        Unauthorized,
        NetworkOffline,
        RequestTimedOut,
        Cancelled,
        ServerError
    }

    /// <summary>
    /// Scenarios supported by <see cref="MockTicketGateway"/> for offline testing in the Unity Editor.
    /// </summary>
    public enum MockTicketScenario
    {
        ClaimNewKey,
        AlreadyHoldingUnusedKey,
        OutOfStock,
        NetworkOffline,
        RequestTimedOut,
        ServerError
    }

    /// <summary>
    /// Immutable result returned by <see cref="ITicketGateway.ClaimTicketKey"/>.
    /// Supports both code-less ticketId responses (current backend) and legacy code responses.
    /// </summary>
    public sealed class TicketClaimResult
    {
        public TicketClaimOutcome Outcome { get; }
        public string Code { get; }
        public string TicketId { get; }
        public int TotalOwnedTickets { get; }
        public string Message { get; }

        public bool HasCode => !string.IsNullOrWhiteSpace(Code);
        public bool HasTicketId => !string.IsNullOrWhiteSpace(TicketId);

        private TicketClaimResult(
            TicketClaimOutcome outcome,
            string code,
            string ticketId,
            int totalOwnedTickets,
            string message)
        {
            Outcome = outcome;
            Code = code ?? string.Empty;
            TicketId = ticketId ?? string.Empty;
            TotalOwnedTickets = Mathf.Max(0, totalOwnedTickets);
            Message = message ?? string.Empty;
        }

        /// <summary>
        /// Returns a non-empty local storage marker (preferring the non-secret TicketId) for offline cache fallback.
        /// </summary>
        public string ResolveCacheMarker()
        {
            if (!string.IsNullOrWhiteSpace(TicketId)) return TicketId;
            if (!string.IsNullOrWhiteSpace(Code)) return Code;
            return "CLAIMED_TICKET";
        }

        public static TicketClaimResult Succeeded(
            string code,
            string message = null,
            string ticketId = null,
            int totalOwnedTickets = 1)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.Claimed,
                code,
                ticketId,
                Mathf.Max(1, totalOwnedTickets),
                string.IsNullOrWhiteSpace(message) ? "Nhận mã quà tặng thành công." : message);
        }

        public static TicketClaimResult AlreadyHolding(
            string existingCode = null,
            string message = null,
            string ticketId = null,
            int totalOwnedTickets = 1)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.AlreadyHoldingUnusedKey,
                existingCode,
                ticketId,
                Mathf.Max(1, totalOwnedTickets),
                string.IsNullOrWhiteSpace(message)
                    ? "Bạn đang có một mã quà tặng chưa sử dụng. Hãy đổi trên Web Store trước khi nhận mã mới."
                    : message);
        }

        public static TicketClaimResult OutOfStock(string message = null)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.OutOfStock,
                string.Empty,
                string.Empty,
                0,
                string.IsNullOrWhiteSpace(message)
                    ? "Hiện đã hết mã quà tặng trong kho. Bạn nhận được phần quà tiếp tế thay thế!"
                    : message);
        }

        public static TicketClaimResult Failed(TicketClaimOutcome outcome, string message)
        {
            return new TicketClaimResult(outcome, string.Empty, string.Empty, 0, message);
        }
    }

    /// <summary>
    /// Immutable status returned by <see cref="ITicketGateway.FetchActiveTicketKey"/>.
    /// </summary>
    public sealed class ActiveTicketStatus
    {
        public bool RequestSucceeded { get; }
        public bool HasUnusedKey { get; }
        public string Code { get; }
        public string TicketId { get; }
        public int AvailableCount { get; }
        public string Message { get; }

        private ActiveTicketStatus(
            bool requestSucceeded,
            bool hasUnusedKey,
            string code,
            string ticketId,
            int availableCount,
            string message)
        {
            RequestSucceeded = requestSucceeded;
            HasUnusedKey = hasUnusedKey;
            Code = code ?? string.Empty;
            TicketId = ticketId ?? string.Empty;
            AvailableCount = Mathf.Max(0, availableCount);
            Message = message ?? string.Empty;
        }

        public static ActiveTicketStatus Active(string code, string ticketId = null, int availableCount = 1)
        {
            return new ActiveTicketStatus(
                true,
                true,
                code,
                ticketId,
                Mathf.Max(1, availableCount),
                "Đã tìm thấy mã quà tặng chưa sử dụng.");
        }

        public static ActiveTicketStatus None()
        {
            return new ActiveTicketStatus(
                true,
                false,
                string.Empty,
                string.Empty,
                0,
                "Bạn hiện chưa có mã quà tặng nào chưa sử dụng.");
        }

        public static ActiveTicketStatus Failed(string message)
        {
            return new ActiveTicketStatus(false, false, string.Empty, string.Empty, 0, message);
        }
    }

    /// <summary>
    /// Non-sensitive ticket summary returned by GET /api/tickets/my-tickets.
    /// Intentionally excludes the secret redeem code.
    /// </summary>
    public sealed class TicketSummaryItem
    {
        public string Id { get; }
        public string Source { get; }
        public string SenderUsername { get; }
        public string Status { get; }
        public string CreatedAt { get; }

        public TicketSummaryItem(string id, string source, string senderUsername, string status, string createdAt)
        {
            Id = id ?? string.Empty;
            Source = source ?? string.Empty;
            SenderUsername = senderUsername ?? string.Empty;
            Status = status ?? string.Empty;
            CreatedAt = createdAt ?? string.Empty;
        }
    }

    /// <summary>
    /// Immutable status returned by <see cref="ITicketGateway.FetchMyTickets"/>.
    /// Never exposes raw ticket codes.
    /// </summary>
    public sealed class MyTicketsStatus
    {
        public bool RequestSucceeded { get; }
        public int AvailableCount { get; }
        public IReadOnlyList<TicketSummaryItem> Tickets { get; }
        public string Message { get; }
        public long StatusCode { get; }
        public bool IsUnauthorized => StatusCode == 401;

        private MyTicketsStatus(
            bool requestSucceeded,
            int availableCount,
            IReadOnlyList<TicketSummaryItem> tickets,
            string message,
            long statusCode)
        {
            RequestSucceeded = requestSucceeded;
            AvailableCount = Mathf.Max(0, availableCount);
            Tickets = tickets ?? Array.Empty<TicketSummaryItem>();
            Message = message ?? string.Empty;
            StatusCode = statusCode;
        }

        public static MyTicketsStatus Succeeded(
            int availableCount,
            IReadOnlyList<TicketSummaryItem> tickets = null,
            string message = null,
            long statusCode = 200)
        {
            return new MyTicketsStatus(true, availableCount, tickets, message, statusCode);
        }

        public static MyTicketsStatus Failed(string message, long statusCode = 0)
        {
            return new MyTicketsStatus(false, 0, Array.Empty<TicketSummaryItem>(), message, statusCode);
        }
    }

    /// <summary>
    /// Immutable result returned by <see cref="ITicketGateway.SendTicketToFriend"/>.
    /// </summary>
    public sealed class SendTicketResult
    {
        public bool Success { get; }
        public int RemainingCount { get; }
        public bool HasRemainingCount { get; }
        public string Message { get; }
        public long StatusCode { get; }
        public bool IsUnauthorized => StatusCode == 401;

        private SendTicketResult(
            bool success,
            int remainingCount,
            bool hasRemainingCount,
            string message,
            long statusCode)
        {
            Success = success;
            RemainingCount = Mathf.Max(0, remainingCount);
            HasRemainingCount = hasRemainingCount;
            Message = message ?? string.Empty;
            StatusCode = statusCode;
        }

        public static SendTicketResult Succeeded(
            string message = null,
            int remainingCount = -1,
            long statusCode = 200)
        {
            return new SendTicketResult(
                true,
                remainingCount >= 0 ? remainingCount : 0,
                remainingCount >= 0,
                string.IsNullOrWhiteSpace(message) ? "Đã tặng 1 thẻ quà tặng thành công!" : message,
                statusCode);
        }

        public static SendTicketResult Failed(string message, long statusCode = 0)
        {
            return new SendTicketResult(false, 0, false, message, statusCode);
        }
    }

    /// <summary>
    /// Cancellation token handle allowing callers to abort an in-flight ticket request safely.
    /// </summary>
    public sealed class TicketRequestHandle
    {
        private Action _cancelAction;

        public bool IsCancelled { get; private set; }

        internal void RegisterCancelAction(Action cancelAction)
        {
            _cancelAction = cancelAction;
            if (IsCancelled)
            {
                InvokeCancelActionOnce();
            }
        }

        public void Cancel()
        {
            if (IsCancelled)
                return;

            IsCancelled = true;
            InvokeCancelActionOnce();
        }

        private void InvokeCancelActionOnce()
        {
            Action action = _cancelAction;
            _cancelAction = null;
            action?.Invoke();
        }
    }

    /// <summary>
    /// Result returned by <see cref="TicketFallbackRewardGranter"/> when granting an out-of-stock reward.
    /// </summary>
    public readonly struct FallbackRewardGrantResult
    {
        public bool WasGranted { get; }
        public bool WasAddedToInventory { get; }
        public bool WasDroppedInWorld { get; }
        public ItemDefinition RewardItem { get; }
        public string DisplayName { get; }

        public FallbackRewardGrantResult(
            bool wasGranted,
            bool wasAddedToInventory,
            bool wasDroppedInWorld,
            ItemDefinition rewardItem,
            string displayName)
        {
            WasGranted = wasGranted;
            WasAddedToInventory = wasAddedToInventory;
            WasDroppedInWorld = wasDroppedInWorld;
            RewardItem = rewardItem;
            DisplayName = displayName ?? string.Empty;
        }

        public static FallbackRewardGrantResult None => new FallbackRewardGrantResult(false, false, false, null, string.Empty);
    }

    /// <summary>
    /// Weighted reward entry used when the backend gift key pool is exhausted.
    /// </summary>
    [Serializable]
    public struct FallbackRewardEntry
    {
        [Tooltip("ItemDefinition granted directly to inventory if a slot is free (e.g., Spear or Bomb data asset).")]
        public ItemDefinition itemDefinition;

        [Tooltip("World pickup prefab used for held-visual registration and floor drop when the 6-slot inventory is full.")]
        public GameObject worldPickupPrefab;

        [Min(1)]
        [Tooltip("Relative selection weight for random reward picking.")]
        public int weight;

        public bool IsValid => itemDefinition != null || worldPickupPrefab != null;
    }

    /// <summary>
    /// Flexible response DTO supporting both code-less ticketId responses
    /// ({ success, message, data: { status, ticketId, hasKey, hasTicket, availableCount, totalOwnedTickets } })
    /// and legacy code responses ({ status, code, key }).
    /// </summary>
    [Serializable]
    internal sealed class TicketApiResponseDto
    {
        public bool success;
        public string status;
        public string code;
        public string key;
        public string ticketId;
        public bool hasKey;
        public bool hasTicket;
        public bool hasUnusedKey;
        public int availableCount;
        public int totalOwnedTickets;
        public string message;
        public string error;
        public TicketApiDataDto data;

        public string ResolveCode()
        {
            if (!string.IsNullOrWhiteSpace(code)) return code.Trim();
            if (!string.IsNullOrWhiteSpace(key)) return key.Trim();
            if (data != null && !string.IsNullOrWhiteSpace(data.code)) return data.code.Trim();
            if (data != null && !string.IsNullOrWhiteSpace(data.key)) return data.key.Trim();
            return string.Empty;
        }

        public string ResolveTicketId()
        {
            if (!string.IsNullOrWhiteSpace(ticketId)) return ticketId.Trim();
            if (data != null && !string.IsNullOrWhiteSpace(data.ticketId)) return data.ticketId.Trim();
            return string.Empty;
        }

        public string ResolveStatus()
        {
            if (!string.IsNullOrWhiteSpace(status)) return status.Trim();
            if (data != null && !string.IsNullOrWhiteSpace(data.status)) return data.status.Trim();
            return string.Empty;
        }

        public string ResolveMessage()
        {
            if (!string.IsNullOrWhiteSpace(message)) return message.Trim();
            if (!string.IsNullOrWhiteSpace(error)) return error.Trim();
            if (data != null && !string.IsNullOrWhiteSpace(data.message)) return data.message.Trim();
            return string.Empty;
        }

        public bool ResolveHasActiveTicket()
        {
            if (hasKey || hasTicket || hasUnusedKey || availableCount > 0 || totalOwnedTickets > 0)
                return true;

            return data != null &&
                   (data.hasKey || data.hasTicket || data.hasUnusedKey || data.availableCount > 0 || data.totalOwnedTickets > 0);
        }

        public int ResolveAvailableCount()
        {
            if (data != null && data.availableCount > 0) return data.availableCount;
            if (availableCount > 0) return availableCount;
            if (data != null && data.totalOwnedTickets > 0) return data.totalOwnedTickets;
            if (totalOwnedTickets > 0) return totalOwnedTickets;
            return ResolveHasActiveTicket() ? 1 : 0;
        }
    }

    [Serializable]
    internal sealed class TicketApiDataDto
    {
        public string status;
        public string code;
        public string key;
        public string ticketId;
        public string message;
        public bool hasKey;
        public bool hasTicket;
        public bool hasUnusedKey;
        public int availableCount;
        public int totalOwnedTickets;
        public string claimedAt;
        public string targetItemKey;
    }
}
