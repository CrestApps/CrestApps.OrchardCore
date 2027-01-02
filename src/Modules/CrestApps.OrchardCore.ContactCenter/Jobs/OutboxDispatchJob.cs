using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Redelivers Contact Center domain events whose handler dispatch previously failed. It is the durable
/// retry mechanism behind <see cref="IContactCenterOutbox"/>, so a transient handler failure no longer
/// silently drops an event. Each due message is isolated in its own fresh child scope so a poison message
/// never blocks the rest of the batch.
/// </summary>
public sealed class OutboxDispatchJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "OutboxDispatch";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<OutboxDispatchJob>("Contact center event outbox dispatch");
        job.Description = LocalizationSource.Create<OutboxDispatchJob>("Retries contact center domain events whose handler dispatch failed, with exponential back-off and dead-lettering.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var workManager = serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>();
        using var workLease = workManager.TryEnter(ContactCenterConstants.Feature.Area);

        if (workLease is null)
        {
            run.SkipForLease();

            return;
        }

        var outbox = serviceProvider.GetRequiredService<IContactCenterOutbox>();
        var logger = serviceProvider.GetRequiredService<ILogger<OutboxDispatchJob>>();

        try
        {
            var redelivered = await outbox.DispatchDueAsync(cancellationToken);

            if (redelivered > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Redelivered {Count} Contact Center event(s) from the outbox.", redelivered);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Swallowed so the next pass runs, but no longer invisible: the run is reported as failed.
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while dispatching the Contact Center event outbox.");
        }
    }
}
