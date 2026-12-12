using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets.BackgroundTasks;

/// <summary>
/// Sends the warranty and software license expiry notices that are due, once for each end date.
/// </summary>
[BackgroundTask(
    Title = "Asset expiry notices",
    Schedule = "15 * * * *",
    Description = "Tells the people who manage assets, once for each end date, that a warranty or a software license ends soon.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class AssetExpiryBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var localNow = await serviceProvider.GetRequiredService<ILocalClock>().GetLocalNowAsync();

            run.AddItems(await serviceProvider.GetRequiredService<AssetExpiryNotices>().SendDueAsync(DateOnly.FromDateTime(localNow.DateTime), cancellationToken), "notices sent");
        });
}
