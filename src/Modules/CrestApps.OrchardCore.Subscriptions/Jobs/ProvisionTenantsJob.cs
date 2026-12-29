using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Jobs;

/// <summary>
/// Builds the sites customers have paid for, and keeps trying when an attempt fails.
/// </summary>
/// <remarks>
/// This is the half of tenant provisioning that makes it survivable. The checkout only writes down that a
/// site was bought; this sweep is what turns that record into a running site, and what keeps a slow recipe,
/// a brief database outage, or a deployment restart from leaving a paying customer with nothing.
///
/// It runs often because the customer is waiting. A job's own back-off, not the schedule, is what keeps a
/// persistently failing site from being retried in a tight loop.
/// </remarks>
public sealed class ProvisionTenantsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProvisionTenants";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    // One site at a time per sweep. Setup is heavy, and a burst of purchases must not saturate the host.
    private const int MaxJobsPerRun = 3;

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisionTenantsJob"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public ProvisionTenantsJob(ILogger<ProvisionTenantsJob> logger)
        => _logger = logger;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProvisionTenantsJob>("Tenant provisioning");
        job.Description = LocalizationSource.Create<ProvisionTenantsJob>("Creates the sites that have been paid for and retries the ones that failed.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var jobStore = serviceProvider.GetRequiredService<ITenantProvisioningJobStore>();
        var provisioningService = serviceProvider.GetRequiredService<ITenantProvisioningService>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        var due = await jobStore.GetDueAsync(clock.UtcNow, cancellationToken);

        if (due.Count == 0)
        {
            run.Skip();

            return;
        }

        if (due.Count > MaxJobsPerRun)
        {
            // The rest wait for the next run, a minute away.
            run.BudgetExceeded();
        }

        foreach (var job in due.Take(MaxJobsPerRun))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var status = await provisioningService.ProvisionAsync(job.ItemId, cancellationToken);

                run.AddItems(1, status switch
                {
                    TenantProvisioningStatus.Succeeded => "succeeded",
                    TenantProvisioningStatus.Abandoned => "abandoned",
                    TenantProvisioningStatus.Failed => "failed",
                    _ => "busy",
                });
            }
            catch (Exception exception)
            {
                // One bad job must not stop the sweep; its own back-off brings it round again.
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                _logger.LogError(exception, "The provisioning sweep failed on job '{JobId}'.", job.ItemId);
                run.ReportError(exception);
            }
        }
    }
}
