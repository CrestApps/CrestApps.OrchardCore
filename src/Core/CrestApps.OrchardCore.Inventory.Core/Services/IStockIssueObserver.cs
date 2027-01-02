using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Hears about units issued, in the issue's unit of work; an observer can set <see cref="TrackedUnit.AssetId"/>.
/// </summary>
public interface IStockIssueObserver
{
    /// <summary>
    /// Units were issued.
    /// </summary>
    /// <param name="context">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default);
}
