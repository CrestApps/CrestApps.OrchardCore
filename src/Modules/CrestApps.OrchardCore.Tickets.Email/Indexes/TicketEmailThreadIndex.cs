using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Email.Indexes;

/// <summary>
/// Indexes a ticket's e-mail thread by ticket.
/// </summary>
public sealed class TicketEmailThreadIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }
}
