using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Telnyx.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Telnyx.Jobs;

/// <summary>
/// Asks the provider what calls it actually has up, and acts on the ones this platform has no record of.
/// </summary>
/// <remarks>
/// The interaction reconciliation task walks the platform's own records, so it can only repair calls there is a
/// record of. This is the other direction, and it is the only way to see a call that was placed immediately
/// before a restart: no interaction was written, so no local sweep will ever reach it, and the person on it is
/// connected to a platform that does not know they are there.
/// </remarks>
public sealed class TelnyxOrphanedCallReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TelnyxOrphanedCallReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TelnyxOrphanedCallReconciliationJob>("Telnyx orphaned call reconciliation");
        job.Description = LocalizationSource.Create<TelnyxOrphanedCallReconciliationJob>("Finds calls the Telnyx connection has up that this platform has no interaction for.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => ReconcileAsync(serviceProvider, run, cancellationToken);

    private static async Task ReconcileAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var reconciler = serviceProvider.GetRequiredService<TelnyxOrphanedCallReconciler>();
        var logger = serviceProvider.GetRequiredService<ILogger<TelnyxOrphanedCallReconciliationJob>>();

        try
        {
            var result = await reconciler.ReconcileAsync(cancellationToken);

            // Not configured yet, or the listing was refused: nothing was reconciled this pass.
            if (!result.Succeeded)
            {
                run.Skip();
            }

            run.AddItems(result.OrphansEnded, "ended");
            run.AddItems(result.OrphansFound - result.OrphansEnded, "left_up");

            if (result.OrphansFound > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Orphaned-call reconciliation found {Found} live Telnyx calls with no interaction and ended {Ended}.",
                    result.OrphansFound,
                    result.OrphansEnded);
            }
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // The tenant is shutting down; stop quietly rather than logging the cancellation as a failure.
            run.ReportError(ex);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while reconciling orphaned Telnyx calls.");
        }
    }
}
