using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.MailingLists.Jobs;

/// <summary>
/// Sends the member changes of the provider outbox that are due to the lists' providers, a batch at a time through the
/// background work pacer.
/// </summary>
public sealed class MailingListSyncJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MailingListSync";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// The most batches one run sends.
    /// </summary>
    public const int MaxBatchesPerRun = 10;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MailingListSyncJob>("Send mailing list changes to providers");
        job.Description = LocalizationSource.Create<MailingListSyncJob>("Sends member changes to the lists' outside providers, tries again the ones a provider did not take, marks members not synced after the last attempt, and keeps the changes of a provider that is off or not set up until it is back.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var processor = serviceProvider.GetRequiredService<MailingListSyncProcessor>();
        var pacing = serviceProvider.GetService<IOptions<BackgroundWorkPacingOptions>>()?.Value;
        var claimed = 0;

        for (var batch = 0; batch < MaxBatchesPerRun; batch++)
        {
            var result = await BackgroundWorkPacer.RunBatchAsync(processor.RunBatchAsync, pacing, cancellationToken);

            claimed += result.Claimed;
            run.AddItems(result.Sent, "sent");
            run.AddItems(result.Retried, "retried");
            run.AddItems(result.Abandoned, "abandoned");
            run.AddItems(result.Waiting, "waiting");

            if (result.Claimed < processor.BatchSize)
            {
                break;
            }
        }

        if (claimed == 0)
        {
            run.Skip();
        }
    }
}
