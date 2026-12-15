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
    }
}
