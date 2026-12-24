using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.BackgroundTasks;

/// <summary>
/// Removes the child tenants whose removal grace period ended, and ends the setups and removals that were interrupted.
/// </summary>
[BackgroundTask(
    Title = "Tenant hierarchy maintenance",
    Schedule = "*/5 * * * *",
    Description = "Removes child tenants whose grace period ended, and ends setups and removals that were interrupted.",
    LockTimeout = 5_000,
    LockExpiration = 900_000)]
public sealed class ChildTenantMaintenanceBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run =>
        {
            if (!serviceProvider.GetRequiredService<ShellSettings>().IsParentTenant())
            {
                run.Skip();

                return;
            }

            var logger = serviceProvider.GetRequiredService<ILogger<ChildTenantMaintenanceBackgroundTask>>();

            // Each step has its own try, so removals that cannot be read do not keep interrupted setups from being ended.
            try
            {
                // Expired delegated sign-in codes are removed by the platform retention task (DelegatedAccessCodeRetentionPolicy).
                var removed = await serviceProvider.GetRequiredService<ChildTenantManager>().RemoveDueAsync();

                run.AddItems(removed, "removed");

                if (removed > 0 && logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Removed {Count} child tenants whose removal grace period ended.", removed);
                }
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                ReportError(ex);
            }

            try
            {
                var continued = await serviceProvider.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync();

                run.AddItems(continued, "continued");

                if (continued > 0 && logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Ended {Count} interrupted setups and removals of child tenants.", continued);
                }
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                ReportError(ex);
            }

            void ReportError(Exception ex)
            {
                run.ReportError(ex);
                logger.LogError("The tenant hierarchy maintenance failed: {Error}", SecretRedactor.Describe(ex, null));
            }
        });
    }
}
