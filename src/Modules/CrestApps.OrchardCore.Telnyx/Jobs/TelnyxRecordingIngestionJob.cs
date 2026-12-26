using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Telnyx.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Telnyx.Jobs;

/// <summary>
/// Periodically ingests completed Telnyx recordings into the encrypted media store. It is the durable
/// failed-upload recovery mechanism behind recording governance: a recording whose bytes were not yet
/// downloadable when the saved webhook arrived, or whose first ingest attempt failed, is retried here with
/// back-off until it is stored or dead-lettered. The sweep is a no-op for tenants with no pending recording
/// ingest jobs.
/// </summary>
public sealed class TelnyxRecordingIngestionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TelnyxRecordingIngestion";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TelnyxRecordingIngestionJob>("Telnyx recording ingest");
        job.Description = LocalizationSource.Create<TelnyxRecordingIngestionJob>("Securely ingests completed Telnyx recordings into the encrypted media store with retry and dead-lettering.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var ingestService = serviceProvider.GetRequiredService<ITelnyxRecordingIngestService>();
        var logger = serviceProvider.GetRequiredService<ILogger<TelnyxRecordingIngestionJob>>();

        try
        {
            var ingested = await ingestService.ProcessDueAsync(cancellationToken);

            run.AddItems(ingested);

            if (ingested > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Ingested {Count} Telnyx recording(s) into the media store.", ingested);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while ingesting Telnyx recordings.");
        }
    }
}
