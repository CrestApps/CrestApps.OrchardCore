using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;

/// <summary>
/// Announces conversations that have missed their first-response target. Cron cannot express a cadence shorter than
/// a minute, and a customer waiting on a five-minute target should not learn about it up to a minute late, so each
/// run makes one pass and holds an in-process deadline for the next — the soonest target still ahead, and never more
/// than thirty seconds out — instead of looping inside its run and holding the tenant's background loop.
/// </summary>
public sealed class MessagingFirstResponseSlaJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MessagingFirstResponseSla";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <inheritdoc/>
    protected override string LockName => MessagingJobLocks.Conversations;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => MessagingJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MessagingFirstResponseSlaJob>("Messaging first response SLA");
        job.Description = LocalizationSource.Create<MessagingFirstResponseSlaJob>("Escalates conversations that missed their first-response target.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sweep = serviceProvider.GetRequiredService<MessagingFirstResponseSlaSweep>();
        var logger = serviceProvider.GetRequiredService<ILogger<MessagingFirstResponseSlaJob>>();

        try
        {
            await sweep.RunAndArmAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The next run tries again; a failed pass must not take the background loop down with it.
            logger.LogError(ex, "An first-response escalation pass failed.");
            run.ReportError(ex);
        }
    }
}
