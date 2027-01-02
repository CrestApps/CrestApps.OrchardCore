using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Tells units of tracked items apart when they are issued: the Serial and Lot Tracking feature registers one.
/// </summary>
public interface IStockUnitTracker
{
    /// <summary>
    /// Checks the serial numbers or lots of an issue.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="issue">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateIssueAsync(StockItem item, StockIssue issue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the serial numbers or lots of an issue issued, and returns them; they are saved after the observers ran.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="issue">The issue.</param>
    /// <param name="actor">Who issues them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units issued.</returns>
    Task<IReadOnlyList<TrackedUnit>> IssueAsync(StockItem item, StockIssue issue, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the units issued, once the observers ran.
    /// </summary>
    /// <param name="units">The units.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(IReadOnlyList<TrackedUnit> units, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the serial numbers of a move between locations.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="transfer">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateTransferAsync(StockItem item, StockTransfer transfer, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Moves the serial numbers of a move between locations, recording the move on each.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="transfer">The move.</param>
    /// <param name="actor">Who moves them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task TransferAsync(StockItem item, StockTransfer transfer, StockActor actor, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
