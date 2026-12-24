using CrestApps.OrchardCore.Plaid.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// Every 30 minutes: reads Plaid's new transfer events, so a missed webhook only delays when a disbursement shows as
/// settled or returned.
/// </summary>
[BackgroundTask(
    Title = "Plaid transfer events",
    Schedule = "*/30 * * * *",
    Description = "Reads Plaid's transfer events and marks the disbursements Plaid Transfer sent as settled, returned or failed.",
    LockTimeout = 3_000,
    LockExpiration = 300_000)]
internal sealed class PlaidTransferEventSyncBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<PlaidTransferEventSync>().SyncAsync(cancellationToken);
}
