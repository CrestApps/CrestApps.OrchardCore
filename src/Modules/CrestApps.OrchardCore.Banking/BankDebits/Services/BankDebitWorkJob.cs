using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Tells the observers of changes that could not be told at the time, so an invoice never keeps the wrong state.
/// </summary>
internal sealed class BankDebitWorkJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "BankDebitWork";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<BankDebitWorkJob>("Bank debit follow-ups");
        job.Description = LocalizationSource.Create<BankDebitWorkJob>("Tells the modules concerned that a bank debit changed, when that failed at the time.");

        // The first try is made at once, elsewhere. This only repeats what failed, and each run is stored.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "2-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<BankDebitWork>>().RunDueAsync(cancellationToken);

        run.AddItems(done, "done");
        run.AddItems(failed, "failed");

        if (done + failed == 0)
        {
            run.Skip();
        }
    }
}
