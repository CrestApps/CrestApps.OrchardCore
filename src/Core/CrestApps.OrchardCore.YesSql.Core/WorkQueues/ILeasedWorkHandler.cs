using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// Does the work of one item of a leased work queue. The runner (<see cref="LeasedWorkRunner{T}"/>) resolves it in a
/// scope of its own for each item and saves that scope's session, so what one item writes, or fails to write, never
/// reaches another.
/// </summary>
/// <typeparam name="T">The work item type.</typeparam>
public interface ILeasedWorkHandler<T>
    where T : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Does the work. Throw when it failed and has to be tried again. A worker that stops half way is replaced by
    /// another, so the work must be safe to do twice.
    /// </summary>
    /// <param name="work">The claimed item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the work is done, waits for something, or can never succeed.</returns>
    Task<LeasedWorkOutcome> HandleAsync(T work, CancellationToken cancellationToken = default);
}
