using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What an issue did.
/// </summary>
/// <param name="Item">The stock item.</param>
/// <param name="Units">The tracked units issued, when the item is tracked.</param>
/// <param name="Errors">Why the issue was refused; nothing was changed when there is a reason.</param>
public sealed record StockIssueResult(StockItem Item, IReadOnlyList<TrackedUnit> Units, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the units were issued.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
