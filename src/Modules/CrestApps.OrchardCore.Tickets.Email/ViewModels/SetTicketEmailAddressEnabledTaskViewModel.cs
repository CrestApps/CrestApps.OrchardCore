namespace CrestApps.OrchardCore.Tickets.Email.ViewModels;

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
