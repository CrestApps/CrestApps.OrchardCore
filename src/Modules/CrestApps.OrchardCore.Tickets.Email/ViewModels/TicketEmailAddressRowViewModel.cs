using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tickets.Email.ViewModels;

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
