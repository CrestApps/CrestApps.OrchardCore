using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Tasks;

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
[BackgroundTask(
    Title = "Tenant provisioning",
    Schedule = "* * * * *",
    Description = "Creates the sites that have been paid for and retries the ones that failed.",
    LockTimeout = 10_000,
    LockExpiration = 900_000)]
public sealed class TenantProvisioningBackgroundTask : IBackgroundTask
{
    // One site at a time per sweep. Setup is heavy, and a burst of purchases must not saturate the host.
    private const int MaxJobsPerRun = 3;

    // Finished jobs whose workflow event is still to be raised, or whose suspended site is looked at again.
    private const int MaxFinishedJobsPerRun = 50;

    // How often the abandoned jobs are looked through for sites that exist.
    private static readonly TimeSpan _unrecordedSitesInterval = TimeSpan.FromHours(1);

    private readonly ILogger _logger;

    private DateTime _nextLookForUnrecordedSitesUtc;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningBackgroundTask"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public TenantProvisioningBackgroundTask(ILogger<TenantProvisioningBackgroundTask> logger)
        => _logger = logger;

    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(run => ProvisionDueAsync(serviceProvider, run, cancellationToken));

    private async Task ProvisionDueAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var jobStore = serviceProvider.GetRequiredService<ITenantProvisioningJobStore>();
        var provisioningService = serviceProvider.GetRequiredService<ITenantProvisioningService>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        await QueueUnrecordedSitesAsync(clock.UtcNow, cancellationToken);

        var due = await jobStore.GetDueAsync(clock.UtcNow, cancellationToken);

        if (due.Count == 0)
        {
            run.Skip();

            return;
        }

        // The sites to build come first. A finished job is due only for its workflow event, which takes no setup.
        var toBuild = due.Where(job => !job.IsTerminal).ToArray();
        var finished = due.Where(job => job.IsTerminal);

        if (toBuild.Length > MaxJobsPerRun)
        {
            // The rest wait for the next run, a minute away.
            run.BudgetExceeded();
        }

        foreach (var job in toBuild.Take(MaxJobsPerRun).Concat(finished.Take(MaxFinishedJobsPerRun)))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var status = await provisioningService.ProvisionAsync(job.ItemId, cancellationToken);

                run.AddItems(1, job.IsTerminal ? "finished" : status switch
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
            }
        }
    }

    // An abandoned job whose site exists is queued, so this run records it. It works in a scope of its own: a failure is
    // tried again on the next run and never stops the sites that are waiting.
    private async Task QueueUnrecordedSitesAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (utcNow < _nextLookForUnrecordedSitesUtc)
        {
            return;
        }

        try
        {
            await ShellScope.UsingChildScopeAsync(scope => UnrecordedSites.QueueAbandonedAsync(
                scope.ServiceProvider.GetRequiredService<ISession>(),
                scope.ServiceProvider.GetRequiredService<ITenantProvisioningJobStore>(),
                scope.ServiceProvider.GetRequiredService<TenantProvisioningFollowUp>(),
                cancellationToken));

            _nextLookForUnrecordedSitesUtc = utcNow + _unrecordedSitesInterval;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The abandoned provisioning jobs could not be checked for sites that exist. They are checked again on the next run.");
        }
    }
}
