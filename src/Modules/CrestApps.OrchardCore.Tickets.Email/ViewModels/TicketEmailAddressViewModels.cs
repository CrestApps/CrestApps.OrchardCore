using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Tickets.Email.ViewModels;

/// <summary>
/// Where the mail of an e-mail address mapping goes.
/// </summary>
public class TicketEmailAddressViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the Omnichannel e-mail address.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the desk.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the ticket type.
    /// </summary>
    public string TicketType { get; set; }

    /// <summary>
    /// Gets or sets the e-mail addresses to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Addresses { get; set; } = [];

    /// <summary>
    /// Gets or sets the desks to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Desks { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TicketTypes { get; set; } = [];
}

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

/// <summary>
/// The settings of the Set Ticket E-mail Address On or Off task.
/// </summary>
public class SetTicketEmailAddressEnabledTaskViewModel
{
    /// <summary>
    /// Gets or sets the mapping, by id or name (Liquid).
    /// </summary>
    public string Mapping { get; set; }

    /// <summary>
    /// Gets or sets whether it is to be on (Liquid).
    /// </summary>
    public string Enabled { get; set; }
}

/// <summary>
/// The route column of an e-mail address mapping's row.
/// </summary>
public class TicketEmailAddressRowViewModel
{
    /// <summary>
    /// Gets or sets the mapping.
    /// </summary>
    [BindNever]
    public TicketEmailAddress Mapping { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address.
    /// </summary>
    [BindNever]
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the desk's name.
    /// </summary>
    [BindNever]
    public string Desk { get; set; }
}
