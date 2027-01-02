using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a page of tracked units is narrowed to.
/// </summary>
public sealed class TrackedUnitQuery
{
    /// <summary>
    /// Gets or sets the start of a serial or lot number to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show, or <see langword="null"/> for every one.
    /// </summary>
    public TrackedUnitStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the stock item to show the units of, or <see langword="null"/>.
    /// </summary>
    public string StockItemId { get; set; }
}
