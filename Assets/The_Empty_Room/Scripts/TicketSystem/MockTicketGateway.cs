using System;
using System.Collections;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Offline mock implementation of <see cref="ITicketGateway"/> so the full Ticket UX,
    /// reward fallback, Settings 'My Ticket' sync, and cancellation flows can be tested before live APIs exist.
    /// </summary>
    public sealed class MockTicketGateway : ITicketGateway
    {
        private readonly MockTicketScenario _scenario;
        private readonly string _mockCode;
        private readonly float _simulatedDelaySeconds;
        private readonly string _currentUserId;

        public MockTicketGateway(
            MockTicketScenario scenario = MockTicketScenario.ClaimNewKey,
            string mockCode = "TER-GOLD-2026",
            float simulatedDelaySeconds = 0.6f,
            string currentUserId = null)
        {
            _scenario = scenario;
            _mockCode = string.IsNullOrWhiteSpace(mockCode) ? "TER-GOLD-2026" : mockCode.Trim();
            _simulatedDelaySeconds = Mathf.Clamp(simulatedDelaySeconds, 0f, 5f);
            _currentUserId = currentUserId ?? string.Empty;
        }

        public IEnumerator ClaimTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<TicketClaimResult> onCompleted)
        {
            if (_scenario == MockTicketScenario.NetworkOffline)
            {
                onCompleted?.Invoke(TicketClaimResult.Failed(
                    TicketClaimOutcome.NetworkOffline,
                    "[Mock] Không có kết nối mạng. Hãy kiểm tra Wi-Fi rồi thử lại."));
                yield break;
            }

            yield return WaitForSimulatedLatency(requestHandle, _simulatedDelaySeconds);

            if (IsCancelled(requestHandle))
            {
                onCompleted?.Invoke(TicketClaimResult.Failed(TicketClaimOutcome.Cancelled, "Đã hủy yêu cầu."));
                yield break;
            }

            onCompleted?.Invoke(BuildSimulatedClaimResult());
        }

        public IEnumerator FetchActiveTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<ActiveTicketStatus> onCompleted)
        {
            if (_scenario == MockTicketScenario.NetworkOffline)
            {
                onCompleted?.Invoke(ActiveTicketStatus.Failed("[Mock] Thiết bị đang ngoại tuyến."));
                yield break;
            }

            yield return WaitForSimulatedLatency(requestHandle, Mathf.Min(_simulatedDelaySeconds, 0.35f));

            if (IsCancelled(requestHandle))
            {
                onCompleted?.Invoke(ActiveTicketStatus.Failed("Đã hủy yêu cầu."));
                yield break;
            }

            onCompleted?.Invoke(BuildSimulatedActiveStatus());
        }

        public IEnumerator FetchMyTickets(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<MyTicketsStatus> onCompleted)
        {
            if (_scenario == MockTicketScenario.NetworkOffline)
            {
                onCompleted?.Invoke(MyTicketsStatus.Failed("[Mock] Thiết bị đang ngoại tuyến."));
                yield break;
            }

            yield return WaitForSimulatedLatency(requestHandle, Mathf.Min(_simulatedDelaySeconds, 0.35f));

            if (IsCancelled(requestHandle))
            {
                onCompleted?.Invoke(MyTicketsStatus.Failed("Đã hủy yêu cầu."));
                yield break;
            }

            ActiveTicketStatus legacy = BuildSimulatedActiveStatus();
            if (!legacy.RequestSucceeded)
            {
                onCompleted?.Invoke(MyTicketsStatus.Failed(legacy.Message));
                yield break;
            }

            onCompleted?.Invoke(MyTicketsStatus.Succeeded(legacy.HasUnusedKey ? 1 : 0));
        }

        public IEnumerator SendTicketToFriend(
            string bearerToken,
            string friendUserId,
            TicketRequestHandle requestHandle,
            Action<SendTicketResult> onCompleted)
        {
            if (_scenario == MockTicketScenario.NetworkOffline)
            {
                onCompleted?.Invoke(SendTicketResult.Failed("[Mock] Thiết bị đang ngoại tuyến."));
                yield break;
            }

            yield return WaitForSimulatedLatency(requestHandle, Mathf.Min(_simulatedDelaySeconds, 0.35f));

            if (IsCancelled(requestHandle))
            {
                onCompleted?.Invoke(SendTicketResult.Failed("Đã hủy yêu cầu."));
                yield break;
            }

            onCompleted?.Invoke(SendTicketResult.Succeeded("[Mock] Đã tặng 1 thẻ quà tặng.", 0));
        }

        private TicketClaimResult BuildSimulatedClaimResult()
        {
            switch (_scenario)
            {
                case MockTicketScenario.ClaimNewKey:
                    return TicketClaimResult.Succeeded(_mockCode);

                case MockTicketScenario.AlreadyHoldingUnusedKey:
                    return TicketClaimResult.AlreadyHolding(_mockCode);

                case MockTicketScenario.OutOfStock:
                    return TicketClaimResult.OutOfStock();

                case MockTicketScenario.RequestTimedOut:
                    return TicketClaimResult.Failed(
                        TicketClaimOutcome.RequestTimedOut,
                        "[Mock] Máy chủ phản hồi quá lâu. Tờ vé vẫn còn nguyên — hãy thử lại nhé.");

                case MockTicketScenario.ServerError:
                default:
                    return TicketClaimResult.Failed(
                        TicketClaimOutcome.ServerError,
                        "[Mock] Lỗi máy chủ bất ngờ (HTTP 500). Vui lòng thử lại sau.");
            }
        }

        private ActiveTicketStatus BuildSimulatedActiveStatus()
        {
            if (_scenario == MockTicketScenario.AlreadyHoldingUnusedKey)
            {
                return ActiveTicketStatus.Active(_mockCode);
            }

            if (_scenario == MockTicketScenario.ClaimNewKey &&
                TicketStorage.TryLoadSavedCodeForUser(_currentUserId, out string locallyClaimedCode))
            {
                return ActiveTicketStatus.Active(locallyClaimedCode);
            }

            if (_scenario == MockTicketScenario.RequestTimedOut || _scenario == MockTicketScenario.ServerError)
            {
                return ActiveTicketStatus.Failed("[Mock] Không thể kết nối máy chủ để kiểm tra trạng thái vé.");
            }

            return ActiveTicketStatus.None();
        }

        private static IEnumerator WaitForSimulatedLatency(TicketRequestHandle requestHandle, float durationSeconds)
        {
            float elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                if (IsCancelled(requestHandle))
                    yield break;

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private static bool IsCancelled(TicketRequestHandle requestHandle)
        {
            return requestHandle != null && requestHandle.IsCancelled;
        }
    }
}
