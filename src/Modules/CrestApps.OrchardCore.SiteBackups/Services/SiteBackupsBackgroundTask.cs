using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Asks for the backups that are due, and has the ones that wait taken beside the other background work.
/// </summary>
[BackgroundTask(
    Title = "Site backups",
    Schedule = "*/5 * * * *",
    Description = "Backs up the child tenants that are due and removes the backups that are no longer kept.",
    LockTimeout = 1_000,
    LockExpiration = 300_000)]
internal sealed class SiteBackupsBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            if (!serviceProvider.GetRequiredService<ShellSettings>().IsParentTenant())
            {
                run.Skip();

                return;
            }

            // Also when nothing is due: a backup may wait for its next attempt, or for a server that was stopped.
            serviceProvider.GetRequiredService<SiteBackupWorker>().StartAfterScope();

            run.AddItems(await serviceProvider.GetRequiredService<ISiteBackupService>().RequestDueAsync(cancellationToken), "requested");

            if (await serviceProvider.GetRequiredService<ISiteRestoreService>().RequestDueDrillAsync(cancellationToken) is not null)
            {
                run.AddItems(1, "trial");
            }
        });
}
