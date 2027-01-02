using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Webhooks.Jobs;

/// <summary>
/// Retries provider webhook inbox messages whose immediate persisted dispatch did not complete. Each due
/// message is isolated in its own fresh child scope so a poison delivery never blocks the rest of the batch.
/// </summary>
/// <remarks>
/// A pass only runs when every registered <see cref="IProviderWebhookInboxDispatchGate"/> admits it: Contact Center
/// holds it back while its Voice feature drains, as it did when the inbox was part of Contact Center.
/// </remarks>
public sealed class ProviderWebhookInboxJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProviderWebhookInbox";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProviderWebhookInboxJob>("Provider webhook inbox dispatch");
        job.Description = LocalizationSource.Create<ProviderWebhookInboxJob>("Processes durable provider webhook deliveries with bounded retries and dead-lettering.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var leases = new List<IDisposable>();

        try
        {
            foreach (var gate in serviceProvider.GetServices<IProviderWebhookInboxDispatchGate>())
            {
                var lease = gate.TryEnter();

                if (lease is null)
                {
                    // A feature holding the inbox back, such as Contact Center Voice while it drains.
                    run.SkipForLease();

                    return;
                }

                leases.Add(lease);
            }

            await DispatchAsync(serviceProvider, run, cancellationToken);
        }
        finally
        {
            foreach (var lease in leases)
            {
                lease.Dispose();
            }
        }
    }

    private static async Task DispatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var inbox = serviceProvider.GetRequiredService<IProviderWebhookInbox>();
        var logger = serviceProvider.GetRequiredService<ILogger<ProviderWebhookInboxJob>>();

        try
        {
            var processed = await inbox.DispatchDueAsync(cancellationToken);

            run.AddItems(processed);

            if (processed > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Processed {Count} provider webhook inbox message(s).", processed);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Swallowed so the next pass runs, but no longer invisible: the run is reported as failed.
            run.ReportError(exception);

            logger.LogError(
                exception,
                "An error occurred while dispatching the provider webhook inbox.");
        }
    }
}
