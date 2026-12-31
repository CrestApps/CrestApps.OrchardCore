using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Repairs the sites that preview builds of 3.0.0 created without recording them. It changes no table.
/// </summary>
internal sealed class UnrecordedSiteMigrations : DataMigration
{
    /// <summary>
    /// Queues the abandoned jobs whose subscription shows that they created their site, so the next sweep records it. A new
    /// store has none.
    /// </summary>
    /// <returns>The migration version.</returns>
    public static int Create()
    {
        ShellScope.AddDeferredTask(scope => UnrecordedSiteUpgrade.QueueAbandonedAsync(
            scope.ServiceProvider.GetRequiredService<ISession>(),
            scope.ServiceProvider.GetRequiredService<ITenantProvisioningJobStore>(),
            scope.ServiceProvider.GetRequiredService<TenantProvisioningFollowUp>()));

        return 1;
    }
}
