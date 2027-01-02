using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Subscriptions.Jobs;

/// <summary>
/// Keeps every open installment plan moving: starts a plan whose down payment arrived without the administrator's
/// page seeing it, charges or invoices the payments that fell due, retries failed charges, and finishes plans that
/// are paid in full.
/// </summary>
public sealed class InstallmentPlanJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "InstallmentPlan";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<InstallmentPlanJob>("Installment plans");
        job.Description = LocalizationSource.Create<InstallmentPlanJob>("Collects the payments of installment plans as they fall due.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var store = serviceProvider.GetRequiredService<IInstallmentPlanStore>();
        var planService = serviceProvider.GetRequiredService<IInstallmentPlanService>();
        var logger = serviceProvider.GetRequiredService<ILogger<InstallmentPlanJob>>();

        var plans = await store.GetOpenAsync(cancellationToken);

        foreach (var plan in plans)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            using var logScope = logger.BeginScope(new Dictionary<string, object> { ["InstallmentPlanId"] = plan.ItemId });

            try
            {
                var result = await planService.ProcessAsync(plan.ItemId, waitForLock: true, cancellationToken);

                run.AddItems(1, result.Succeeded ? "processed" : "not_processed");

                if (!result.Succeeded && logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug("Installment plan '{PlanId}' was not processed: {Errors}", plan.ItemId, string.Join(" ", result.Errors.Select(error => error.Value)));
                }
            }
            catch (Exception ex)
            {
                // One plan's problem must not stop the others from being collected.
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(ex, "Failed to process installment plan '{PlanId}'.", plan.ItemId);
                run.ReportError(ex);
            }
        }
    }
}
