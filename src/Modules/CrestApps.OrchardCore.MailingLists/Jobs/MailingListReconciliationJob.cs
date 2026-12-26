using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.MailingLists.Jobs;

/// <summary>
/// Reads, once a day, the changes of each list whose provider reports them, so a change a dropped webhook missed still
/// reaches the site.
/// </summary>
public sealed class MailingListReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MailingListReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MailingListReconciliationJob>("Reconcile mailing lists with providers");
        job.Description = LocalizationSource.Create<MailingListReconciliationJob>("Reads the member changes of each list kept at an outside provider since the last run, and applies them.");
        job.Schedule = "40 3 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<MailingListReconciliation>().RunAsync(cancellationToken), "applied");
    }
}
