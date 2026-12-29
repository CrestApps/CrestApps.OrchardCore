using CrestApps.Core.Models;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Models;

/// <summary>
/// One of the business's e-mail addresses (an Omnichannel address with the e-mail capability) mapped to a desk and a
/// ticket type: mail sent to it opens and continues tickets there instead of conversations in the messaging workspace.
/// </summary>
public sealed class TicketEmailAddress : CatalogItem, ITicketSettingsRecord
{
    /// <summary>
    /// Gets or sets the name shown in lists, such as <c>IT support</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the Omnichannel address.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the desk new tickets are filed under.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the ticket type (content type) of new tickets; empty for the default ticket type.
    /// </summary>
    public string TicketType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a sender who is neither a user nor a contact becomes a new contact. When
    /// off, their ticket keeps their name and address only and is marked as from an unverified requester.
    /// </summary>
    public bool CreateContacts { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the mapping is on. Mail to an address whose mapping is off reaches the
    /// messaging workspace as before.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when the mapping was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the mapping last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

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
