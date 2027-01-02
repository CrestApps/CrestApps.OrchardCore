using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units issued.
/// </summary>
/// <param name="Issue">The issue.</param>
/// <param name="Item">The stock item.</param>
/// <param name="Units">The tracked units issued.</param>
/// <param name="Actor">Who issued them.</param>
public sealed record StockIssueContext(StockIssue Issue, StockItem Item, IReadOnlyList<TrackedUnit> Units, StockActor Actor);
