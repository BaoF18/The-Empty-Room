using System;
using System.Collections;

namespace TER.TicketSystem
{
    /// <summary>
    /// Abstraction over the backend gift-ticket service so UI and gameplay code remain
    /// decoupled from HTTP transport details and can be tested with a mock implementation.
    /// </summary>
    public interface ITicketGateway
    {
        /// <summary>
        /// Attempts to claim a single unused gift key for the authenticated player.
        /// </summary>
        IEnumerator ClaimTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<TicketClaimResult> onCompleted);

        /// <summary>
        /// Queries whether the authenticated player currently holds an unused gift key.
        /// </summary>
        IEnumerator FetchActiveTicketKey(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<ActiveTicketStatus> onCompleted);

        /// <summary>
        /// Queries the authenticated player's available ticket count and non-sensitive ticket list
        /// via GET /api/tickets/my-tickets (with legacy fallback to /api/tickets/my-key).
        /// </summary>
        IEnumerator FetchMyTickets(
            string bearerToken,
            TicketRequestHandle requestHandle,
            Action<MyTicketsStatus> onCompleted);

        /// <summary>
        /// Transfers one available gift ticket to an accepted friend via POST /api/tickets/send-to-friend.
        /// </summary>
        IEnumerator SendTicketToFriend(
            string bearerToken,
            string friendUserId,
            TicketRequestHandle requestHandle,
            Action<SendTicketResult> onCompleted);
    }
}
