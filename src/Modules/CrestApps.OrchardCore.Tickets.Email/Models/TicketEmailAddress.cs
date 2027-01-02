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
