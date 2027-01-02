namespace CrestApps.OrchardCore.Tickets.Email.Models;

/// <summary>
/// The e-mail thread of a ticket that came in by e-mail: the address it came to, so the answers leave from it, and the
/// messages its answers thread under.
/// </summary>
public sealed class TicketEmailThread
{
    /// <summary>
    /// Gets or sets the document identifier.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the ticket's content item identifier.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the Omnichannel address the ticket's mail came to.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the <c>Message-ID</c> of the latest e-mail of the thread, which the next answer replies to.
    /// </summary>
    public string LastMessageId { get; set; }

    /// <summary>
    /// Gets or sets the thread's <c>Message-ID</c>s, oldest first, at most 20, for the <c>References</c> header.
    /// </summary>
    public List<string> References { get; set; } = [];

    /// <summary>
    /// Gets or sets the subject of the first e-mail, which the answers reply to.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets when the thread started.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
