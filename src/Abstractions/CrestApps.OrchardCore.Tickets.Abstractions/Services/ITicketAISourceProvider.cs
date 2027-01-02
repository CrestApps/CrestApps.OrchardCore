namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Finds what an AI suggestion for a ticket may read and cite (knowledge articles, solved tickets of the same account),
/// as the user who asks: only records that user may see, and, for a reply to the customer, only what the customer may
/// see too. Tickets brings the solved tickets; the Knowledge Base adds its articles.
/// </summary>
public interface ITicketAISourceProvider
{
    /// <summary>
    /// Finds sources for a ticket.
    /// </summary>
    /// <param name="query">The ticket, the user and what is asked.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The sources, best first.</returns>
    Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default);
}
