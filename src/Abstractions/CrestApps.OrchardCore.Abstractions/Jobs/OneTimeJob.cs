using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Jobs;

/// <summary>
/// The base class of the jobs that upgrade existing data a batch at a time, once. When the last batch is done the job
/// turns its own schedule off, because each run is stored and it has nothing to do anymore.
/// </summary>
/// <remarks>
/// The work must keep how far it got in a document, and answer that it is done when it is run again afterwards.
/// </remarks>
public abstract class OneTimeJob : ExclusiveJob
{
    /// <summary>
    /// Gets the name the job is registered with, which its schedule has too.
    /// </summary>
    protected abstract string JobName { get; }

    /// <summary>
    /// Does the next batch.
    /// </summary>
    /// <param name="serviceProvider">The services of the scope the work executes in.</param>
    /// <param name="run">Where the work reports the items it processed.</param>
    /// <param name="cancellationToken">A token that is canceled when the run is canceled, or its server stops.</param>
    /// <returns><see langword="true"/> when nothing is left to do.</returns>
    protected abstract Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken);

    /// <inheritdoc/>
    protected sealed override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        if (!await ExecuteBatchAsync(serviceProvider, run, cancellationToken))
        {
            return;
        }

        // Saved with the work of the batch: a batch that can't be saved leaves the schedule on, and is done again.
        if (serviceProvider.GetService<IJobScheduleManager>() is { } schedules)
        {
            await schedules.SetEnabledAsync(JobName, enabled: false);
        }
    }
}
