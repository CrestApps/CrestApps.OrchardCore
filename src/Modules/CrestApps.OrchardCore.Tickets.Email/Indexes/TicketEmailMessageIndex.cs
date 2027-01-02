using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Email.Indexes;

/// <summary>
/// Indexes the e-mails of tickets' threads by <c>Message-ID</c>.
/// </summary>
public sealed class TicketEmailMessageIndex : MapIndex
{
    /// <summary>
    /// The longest <c>Message-ID</c> kept in the index; a longer one is kept as its hash.
    /// </summary>
    public const int MessageIdLength = 255;

    /// <summary>
    /// Gets or sets the <c>Message-ID</c> as the index keeps it (<see cref="Services.TicketEmailThreads.Key"/>).
    /// </summary>
    public string MessageId { get; set; }

    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }
}
