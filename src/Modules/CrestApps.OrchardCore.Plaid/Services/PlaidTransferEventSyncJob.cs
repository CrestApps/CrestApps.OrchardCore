using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Plaid.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// Every 30 minutes: reads Plaid's new transfer events, so a missed webhook only delays when a disbursement shows as
/// settled or returned.
/// </summary>
internal sealed class PlaidTransferEventSyncJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "PlaidTransferEventSync";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<PlaidTransferEventSyncJob>("Plaid transfer events");
        job.Description = LocalizationSource.Create<PlaidTransferEventSyncJob>("Reads Plaid's transfer events and marks the disbursements Plaid Transfer sent as settled, returned or failed.");
        job.Schedule = "*/30 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<PlaidTransferEventSync>().SyncAsync(cancellationToken);
}
