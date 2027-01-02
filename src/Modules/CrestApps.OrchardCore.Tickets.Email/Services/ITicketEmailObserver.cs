using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Hears when an e-mail is added to a ticket; workflows start from it.
/// </summary>
public interface ITicketEmailObserver
{
    /// <summary>
    /// An e-mail opened a ticket or was added to one.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="addressId">The address the e-mail was sent to.</param>
    /// <param name="sender">The sender.</param>
    /// <param name="kind">What the e-mail did.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task ReceivedAsync(ContentItem ticket, string addressId, string sender, TicketEmailKind kind, CancellationToken cancellationToken = default);
}
