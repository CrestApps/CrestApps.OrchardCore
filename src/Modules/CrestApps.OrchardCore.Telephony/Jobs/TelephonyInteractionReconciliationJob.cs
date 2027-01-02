using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Telephony.Jobs;

/// <summary>
/// Periodically reconciles in-progress telephony interactions with provider-authoritative state.
/// </summary>
public sealed class TelephonyInteractionReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TelephonyInteractionReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TelephonyInteractionReconciliationJob>("Telephony interaction reconciliation");
        job.Description = LocalizationSource.Create<TelephonyInteractionReconciliationJob>("Reconciles in-progress soft-phone calls against the current provider state.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var synchronizationService = serviceProvider.GetRequiredService<ITelephonyInteractionSynchronizationService>();
        var logger = serviceProvider.GetRequiredService<ILogger<TelephonyInteractionReconciliationJob>>();

        try
        {
            var corrected = await synchronizationService.ReconcileActiveInteractionsAsync(cancellationToken);

            run.AddItems(corrected, "corrected");
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // The tenant is shutting down; stop quietly instead of logging the cancellation as a reconciliation failure.
            run.ReportError(ex);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while reconciling telephony interaction state.");
        }
    }
}
