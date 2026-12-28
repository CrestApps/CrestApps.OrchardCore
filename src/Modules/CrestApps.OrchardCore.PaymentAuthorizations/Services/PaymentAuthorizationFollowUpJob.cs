using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Every five minutes: tells the observers that could not be told of a change when it was saved.
/// </summary>
internal sealed class PaymentAuthorizationFollowUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "PaymentAuthorizationFollowUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<PaymentAuthorizationFollowUpJob>("Payment authorization follow-ups");
        job.Description = LocalizationSource.Create<PaymentAuthorizationFollowUpJob>("Sends copies and tells the modules concerned that an authorization was granted, revoked or ended, when that failed at the time.");

        // The first try is made at once, elsewhere. This only repeats what failed, and each run is stored.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "3-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<PaymentAuthorizationWork>>().RunDueAsync(cancellationToken);

        run.AddItems(done, "done");
        run.AddItems(failed, "failed");

        if (done + failed == 0)
        {
            run.Skip();
        }
    }
}
