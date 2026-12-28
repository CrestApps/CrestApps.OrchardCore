using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// A work handler that also acts once an item is settled for good, such as to tell the observers of the work. Use it
/// for what must only follow a settlement that was saved; the work itself belongs in
/// <see cref="ILeasedWorkHandler{T}.HandleAsync"/>.
/// </summary>
/// <typeparam name="T">The work item type.</typeparam>
public interface ILeasedWorkSettledHandler<T> : ILeasedWorkHandler<T>
    where T : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Called after an item was completed, given up, or failed for the last time, in a scope of its own whose session is
    /// saved afterwards. It is not called for an attempt that is tried again, nor by a worker that lost its claim. It is
    /// called at most once per settlement: a failure is logged and the item stays settled.
    /// </summary>
    /// <param name="work">
    /// The item, as <see cref="ILeasedWorkHandler{T}.HandleAsync"/> left it. Its <see cref="ILeasedWorkItem.Status"/> is
    /// <see cref="LeasedWorkItemStatus.Completed"/> or <see cref="LeasedWorkItemStatus.DeadLettered"/>, and its
    /// <see cref="ILeasedWorkItem.LastError"/> says why it was given up.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SettledAsync(T work, CancellationToken cancellationToken = default);
}
