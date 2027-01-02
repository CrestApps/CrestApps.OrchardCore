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
