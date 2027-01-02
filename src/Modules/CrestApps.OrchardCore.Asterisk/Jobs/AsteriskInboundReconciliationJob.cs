using CrestApps.OrchardCore.Asterisk.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Asterisk.Jobs;

/// <summary>
/// Periodically reconciles this tenant's durable Asterisk channel bindings against live ARI state so a stranded
/// resource is recovered even when the real-time listener's WebSocket never dropped. Listener-triggered
/// reconciliation only runs on reconnect, so a transient ARI REST failure — or a connect that crashed mid-flight —
/// could otherwise leave a <see cref="Models.AsteriskChannelBindingState.Terminating"/> record, a channel whose
/// terminal event was missed, or an orphaned <see cref="Models.AsteriskChannelBindingState.Pending"/> agent leg
/// unresolved indefinitely while the socket stayed healthy. The sweep resolves the tenant-scoped reconcilers and is
/// a no-op for tenants with no Asterisk bindings, so an idle or unconfigured tenant pays only one indexed lookup.
/// </summary>
public sealed class AsteriskInboundReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AsteriskInboundReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AsteriskInboundReconciliationJob>("Asterisk channel binding reconciliation");
        job.Description = LocalizationSource.Create<AsteriskInboundReconciliationJob>("Reconciles durable Asterisk channel bindings against live ARI state to recover stranded call resources.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        // The service provider is the tenant's scoped container (Orchard Core runs jobs per tenant), so the
        // resolved reconcilers, binding store, and ARI client are all scoped to this tenant — the sweep can never
        // read or act on another tenant's channels. Every configured tenant listener reconciles under the canonical
        // voice provider technical name, and both inbound and agent-leg bindings are stamped with it, so the sweep
        // uses the same name to match this tenant's Asterisk bindings.
        var reconcilers = serviceProvider.GetServices<IAsteriskProviderStateReconciler>();
        var logger = serviceProvider.GetRequiredService<ILogger<AsteriskInboundReconciliationJob>>();

        foreach (var reconciler in reconcilers)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await reconciler.ReconcileAsync(AsteriskConstants.ProviderTechnicalName, cancellationToken);
            }
            catch (Exception ex)
            {
                run.ReportError(ex);
                logger.LogError(
                    ex,
                    "The periodic Asterisk channel binding reconciliation sweep failed for provider {ProviderName}.",
                    AsteriskConstants.ProviderTechnicalName);
            }
        }
    }
}
