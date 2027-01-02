using CrestApps.OrchardCore.Tickets.Email.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// The e-mail threads of tickets: which ticket an e-mail's <c>Message-ID</c> belongs to, and the address and headers a
/// ticket's answers thread under.
/// </summary>
public interface ITicketEmailThreads
{
    /// <summary>
    /// Finds the e-mails of tickets' threads that have one of some <c>Message-ID</c>s. A sender chooses the id of their
    /// e-mail, so several tickets may have one with the same id, and one the site did not send proves nothing by itself.
    /// </summary>
    /// <param name="messageIds">The <c>Message-ID</c>s, the most relevant first.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The e-mails in the order of the ids, those the site sent before the others with the same id. Each id is
    /// looked up only when the e-mails before it were read, so a caller who stops early asks for no more.</returns>
    IAsyncEnumerable<TicketEmailMessage> FindMessagesAsync(IEnumerable<string> messageIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the e-mail thread of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread, or <see langword="null"/> when the ticket did not come by e-mail.</returns>
    Task<TicketEmailThread> GetThreadAsync(string ticketId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an e-mail of a ticket's thread.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="addressId">The address the thread's mail goes through, recorded when the thread starts.</param>
    /// <param name="messageId">The e-mail's <c>Message-ID</c>.</param>
    /// <param name="subject">The e-mail's subject, recorded when the thread starts.</param>
    /// <param name="outbound">Whether the site sent it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread.</returns>
    Task<TicketEmailThread> RecordAsync(string ticketId, string addressId, string messageId, string subject, bool outbound, CancellationToken cancellationToken = default);
}
