using CrestApps.OrchardCore.Asterisk.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Asterisk.Jobs;

/// <summary>
/// Periodically ingests completed conversation recordings from Asterisk into the encrypted media store. It is
/// the durable failed-upload recovery mechanism behind recording governance: a recording whose bytes were not
/// yet readable when it was stopped, or whose first ingest attempt failed, is retried here with back-off until
/// it is stored or dead-lettered. The sweep is a no-op for tenants with no pending recording ingest jobs.
/// </summary>
public sealed class AsteriskRecordingIngestionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AsteriskRecordingIngestion";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AsteriskRecordingIngestionJob>("Asterisk recording ingest");
        job.Description = LocalizationSource.Create<AsteriskRecordingIngestionJob>("Securely ingests completed Asterisk recordings into the encrypted media store with retry and dead-lettering.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var ingestService = serviceProvider.GetRequiredService<IAsteriskRecordingIngestService>();
        var logger = serviceProvider.GetRequiredService<ILogger<AsteriskRecordingIngestionJob>>();

        try
        {
            var ingested = await ingestService.ProcessDueAsync(cancellationToken);

            run.AddItems(ingested);

            if (ingested > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Ingested {Count} Asterisk recording(s) into the media store.", ingested);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while ingesting Asterisk recordings.");
        }
    }
}
