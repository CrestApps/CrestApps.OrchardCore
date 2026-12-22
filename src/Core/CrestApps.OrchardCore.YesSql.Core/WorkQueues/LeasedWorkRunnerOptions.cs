using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// How a <see cref="LeasedWorkRunner{T}"/> drains its queue.
/// </summary>
/// <typeparam name="T">The work item type.</typeparam>
public sealed class LeasedWorkRunnerOptions<T>
    where T : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets how many items are claimed at a time.
    /// </summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many batches one run takes, so a long backlog never holds the background task.
    /// </summary>
    public int MaxBatches { get; set; } = 10;

    /// <summary>
    /// Gets or sets how long a claim lasts. Longer than the work ever takes.
    /// </summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets the wait before the next attempt after a failure.
    /// </summary>
    public Func<int, TimeSpan> Backoff { get; set; } = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));

    /// <summary>
    /// Gets or sets the wait before work that couldn't start is tried again.
    /// </summary>
    public TimeSpan WaitDelay { get; set; } = TimeSpan.FromHours(1);
}
