using OrchardCore.ContentManagement;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Drivers;

/// <summary>
/// The Tickets card of an asset's page.
/// </summary>
public class AssetTicketsViewModel
{
    /// <summary>
    /// Gets or sets the tickets.
    /// </summary>
    public IReadOnlyList<ContentItem> Tickets { get; set; } = [];
}
