using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Recovers activities stranded in an intermediate routing status (Reserved, Dialing, AwaitingAgentResponse,
/// AwaitingCustomerAnswer, or InProgress) whose reservation, interaction, and agent state were already released.
/// Such a record is no longer a waiting queue item and is not tied to any agent, so nothing re-offers it and
/// nothing surfaces it - it just inflates the campaign's "in progress" count and can never be worked. This job
/// returns those orphans to a workable state without ever re-dialing a customer who may already have been reached.
/// It participates in the Queues feature's work-admission drain so it stops admitting work while that feature is
/// quiescing, honours the cancellation token so it stops promptly on shutdown, and only recovers a record once it
/// has been stale for <see cref="GracePeriodMinutes"/> minutes - comfortably longer than any reservation ring
/// window or call-setup time - so it can never race a live call.
/// </summary>
public sealed class OrphanedActivityRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "OrphanedActivityRecovery";

    /// <summary>
    /// How long an intermediate-status record must have been stale before it is eligible for recovery. Kept well
    /// above any reservation ring window or call-setup time so a genuinely live (or slow) call is never touched.
    /// </summary>
    private const int GracePeriodMinutes = 10;

    /// <summary>
    /// The maximum number of orphaned activities recovered in a single run, so a large backlog is drained in
    /// bounded batches over successive ticks instead of in one unbounded pass.
    /// </summary>
    private const int MaxRecoveriesPerRun = 200;

    /// <summary>
    /// The distributed-lock expiration, in milliseconds. Set to twice the one-minute schedule so the lock is not
    /// released while a run is still in progress.
    /// </summary>
    private const int LockExpirationMilliseconds = 120_000;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMilliseconds(LockExpirationMilliseconds);

    /// <inheritdoc/>
    protected override string LockName => ContactCenterJobLocks.Routing;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => ContactCenterJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<OrphanedActivityRecoveryJob>("Contact center orphaned activity recovery");
        job.Description = LocalizationSource.Create<OrphanedActivityRecoveryJob>("Recovers activities stuck in an intermediate status after their reservation and call were released.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var workManager = serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>();
        using var workLease = workManager.TryEnter(ContactCenterConstants.Feature.Queues);

        if (workLease is null)
        {
            run.SkipForLease();

            return;
        }

        var recoveryService = serviceProvider.GetRequiredService<IOrphanedActivityRecoveryService>();
        var logger = serviceProvider.GetRequiredService<ILogger<OrphanedActivityRecoveryJob>>();

        var recovered = await recoveryService.RecoverAsync(
            TimeSpan.FromMinutes(GracePeriodMinutes),
            MaxRecoveriesPerRun,
            cancellationToken);

        // Any steady rate of orphans is a state-machine leak worth an alert.
        run.AddItems(recovered, "recovered");

        if (recovered >= MaxRecoveriesPerRun)
        {
            run.BudgetExceeded();
        }

        if (recovered > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Recovered {RecoveredCount} orphaned Contact Center activity(ies) stranded in an intermediate status.",
                recovered);
        }
    }
}
