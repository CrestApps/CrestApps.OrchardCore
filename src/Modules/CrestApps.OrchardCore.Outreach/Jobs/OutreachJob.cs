using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Outreach.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Outreach.Jobs;

/// <summary>
/// Every minute, sends the outreach batches that are due, each in its own scope. Several nodes may run it at once: the
/// leased work queue gives every batch to one of them.
/// </summary>
public sealed class OutreachJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Outreach";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    // Batches a run of the job sends, so one big run doesn't hold the job.
    private const int BatchesPerRun = 100;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<OutreachJob>("Outreach");
        job.Description = LocalizationSource.Create<OutreachJob>("Sends due outreach batches: broadcasts and campaigns, one page of recipients at a time.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var batches = await serviceProvider.GetRequiredService<OutreachBatchProcessor>().ProcessDueAsync(BatchesPerRun, cancellationToken);

        run.AddItems(batches, "batches");

        if (batches >= BatchesPerRun)
        {
            // More may be due; the next run, a minute away, takes them.
            run.BudgetExceeded();
        }
    }
}
