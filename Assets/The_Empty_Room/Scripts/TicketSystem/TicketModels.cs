using System;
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
    /// </summary>
    public sealed class TicketClaimResult
    {
        public TicketClaimOutcome Outcome { get; }
        public string Code { get; }
        public string Message { get; }

        public bool HasCode => !string.IsNullOrWhiteSpace(Code);

        private TicketClaimResult(TicketClaimOutcome outcome, string code, string message)
        {
            Outcome = outcome;
            Code = code ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public static TicketClaimResult Succeeded(string code, string message = null)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.Claimed,
                code,
                string.IsNullOrWhiteSpace(message) ? "Nhận mã quà tặng thành công." : message);
        }

        public static TicketClaimResult AlreadyHolding(string existingCode = null, string message = null)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.AlreadyHoldingUnusedKey,
                existingCode,
                string.IsNullOrWhiteSpace(message)
                    ? "Bạn đang có một mã quà tặng chưa sử dụng. Hãy đổi trên Web Store trước khi nhận mã mới."
                    : message);
        }

        public static TicketClaimResult OutOfStock(string message = null)
        {
            return new TicketClaimResult(
                TicketClaimOutcome.OutOfStock,
                string.Empty,
                string.IsNullOrWhiteSpace(message)
                    ? "Hiện đã hết mã quà tặng trong kho. Bạn nhận được phần quà tiếp tế thay thế!"
                    : message);
        }

        public static TicketClaimResult Failed(TicketClaimOutcome outcome, string message)
        {
            return new TicketClaimResult(outcome, string.Empty, message);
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
        public string Message { get; }

        private ActiveTicketStatus(bool requestSucceeded, bool hasUnusedKey, string code, string message)
        {
            RequestSucceeded = requestSucceeded;
            HasUnusedKey = hasUnusedKey;
            Code = code ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public static ActiveTicketStatus Active(string code)
        {
            return new ActiveTicketStatus(true, true, code, "Đã tìm thấy mã quà tặng chưa sử dụng.");
        }

        public static ActiveTicketStatus None()
        {
            return new ActiveTicketStatus(true, false, string.Empty, "Bạn hiện chưa có mã quà tặng nào chưa sử dụng.");
        }

        public static ActiveTicketStatus Failed(string message)
        {
            return new ActiveTicketStatus(false, false, string.Empty, message);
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
    /// Flexible response DTO supporting both flat ({ status, code, message })
    /// and envelope ({ success, status, message, data: { status, code, key } }) JSON payloads.
    /// </summary>
    [Serializable]
    internal sealed class TicketApiResponseDto
    {
        public bool success;
        public string status;
        public string code;
        public string key;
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
    }

    [Serializable]
    internal sealed class TicketApiDataDto
    {
        public string status;
        public string code;
        public string key;
        public string message;
        public bool hasKey;
        public bool hasUnusedKey;
        public string claimedAt;
        public string targetItemKey;
    }
}
