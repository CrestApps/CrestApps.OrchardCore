using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.Jobs;

/// <summary>
/// Removes the child tenants whose removal grace period ended, and ends the setups and removals that were interrupted.
/// </summary>
public sealed class ChildTenantMaintenanceJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ChildTenantMaintenance";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ChildTenantMaintenanceJob>("Tenant hierarchy maintenance");
        job.Description = LocalizationSource.Create<ChildTenantMaintenanceJob>("Removes child tenants whose grace period ended, and ends setups and removals that were interrupted.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        if (!serviceProvider.GetRequiredService<ShellSettings>().IsParentTenant())
        {
            run.Skip();

            return;
        }

        var logger = serviceProvider.GetRequiredService<ILogger<ChildTenantMaintenanceJob>>();

        // Each step has its own try, so removals that cannot be read do not keep interrupted setups from being ended.
        try
        {
            // Expired delegated sign-in codes are removed by the platform retention job (DelegatedAccessCodeRetentionPolicy).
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
    }
}
