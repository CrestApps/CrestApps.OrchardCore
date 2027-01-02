using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Moves the debits the bank has along with the calendar, and stops those that may no longer be made.
/// </summary>
internal sealed class BankDebitClearingJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "BankDebitClearing";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<BankDebitClearingJob>("Bank debit clearing");
        job.Description = LocalizationSource.Create<BankDebitClearingJob>("Counts a bank debit as paid once its clearing time is over without a return, and stops debits whose account or authorization ended.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var result = await serviceProvider.GetRequiredService<IBankDebitService>().AdvanceAsync(cancellationToken);

        run.AddItems(result.Settling, "settling");
        run.AddItems(result.Cleared, "cleared");
        run.AddItems(result.Stopped, "stopped");

        if (result.Settling + result.Cleared + result.Stopped == 0)
        {
            run.Skip();
        }
    }
}
