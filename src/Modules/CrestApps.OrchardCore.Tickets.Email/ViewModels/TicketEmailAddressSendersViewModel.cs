namespace CrestApps.OrchardCore.Tickets.Email.ViewModels;

/// <summary>
/// Who the senders of an e-mail address mapping become, and whether it is on.
/// </summary>
public class TicketEmailAddressSendersViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether an unknown sender becomes a contact.
    /// </summary>
    public bool CreateContacts { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the mapping is on.
    /// </summary>
    public bool Enabled { get; set; }
}
