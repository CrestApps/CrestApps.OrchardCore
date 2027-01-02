namespace CrestApps.OrchardCore.Tickets.Email.Models;

/// <summary>
/// One e-mail of a ticket's thread, by <c>Message-ID</c>, so a reply that names it (<c>In-Reply-To</c>,
/// <c>References</c>) finds its ticket.
/// </summary>
public sealed class TicketEmailMessage
{
    /// <summary>
    /// Gets or sets the document identifier.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the <c>Message-ID</c>, without angle brackets.
    /// </summary>
    public string MessageId { get; set; }

    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site sent the e-mail. The id of one it received was chosen by its
    /// sender, so it leads to the ticket only for somebody the ticket knows.
    /// </summary>
    public bool IsOutbound { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
