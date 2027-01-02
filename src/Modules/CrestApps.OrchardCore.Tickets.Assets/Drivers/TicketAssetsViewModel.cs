using CrestApps.OrchardCore.Tickets.Assets.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Drivers;

/// <summary>
/// The Assets panel of the ticket page.
/// </summary>
public class TicketAssetsViewModel
{
    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the assets the ticket affects.
    /// </summary>
    public IReadOnlyList<TicketAssetItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the person may change the ticket's links.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket has an account, whose assets it can link.
    /// </summary>
    public bool HasAccount { get; set; }


    /// <summary>
    /// Gets or sets today, in the site's time zone, for the warranty.
    /// </summary>
    public DateOnly Today { get; set; }
}
