using CrestApps.OrchardCore.Tickets.Core.Indexes;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Sends a requester's e-mail another way than the site's e-mail service, such as from the mailbox the ticket came in
/// through with its threading headers (the Tickets E-mail feature). <see cref="TicketEmailOutbox"/> asks each route first;
/// one that does not take the e-mail may still change it (add a reference the reply threads by), and the e-mail then
/// goes the usual way. A route that takes it answers for it: an e-mail it refuses is not sent another way.
/// </summary>
public interface ITicketRequesterEmailRoute
{
    /// <summary>
    /// Sends a requester's e-mail, or leaves it to the usual way.
    /// </summary>
    /// <param name="item">The e-mail; a route may change its HTML before leaving it to the usual way.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of the e-mail.</returns>
    Task<TicketEmailRouteResult> TrySendAsync(TicketEmailOutboxItem item, CancellationToken cancellationToken = default);
}
