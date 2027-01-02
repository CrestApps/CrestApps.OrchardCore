using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Issues units from stock. Everything is checked before anything changes, in the caller's unit of work; stock items
/// and tracked units are concurrency-checked, so a second issue racing the first fails when it is committed.
/// </summary>
public interface IStockIssueService
{
    /// <summary>
    /// Checks an issue without changing anything.
    /// </summary>
    /// <param name="issue">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateAsync(StockIssue issue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues units: they leave stock with a <see cref="StockMovementKind.Consumed"/> movement naming the record they
    /// are for, their serial numbers or lots are marked issued, and the issue observers hear about it.
    /// </summary>
    /// <param name="issue">The issue.</param>
    /// <param name="actor">Who issues them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was issued, or why it was refused.</returns>
    Task<StockIssueResult> IssueAsync(StockIssue issue, StockActor actor, CancellationToken cancellationToken = default);
}
