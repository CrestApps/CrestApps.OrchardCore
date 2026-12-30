using System.Diagnostics;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContentTransfer.Jobs;

// Runs an import under the watchdog, and remembers the row a run got stuck on.
public sealed partial class ImportFilesJob
{
    /// <summary>
    /// Runs one import run under the watchdog, measured as the <c>crestapps.contenttransfer.import.run</c> span linked
    /// to the request that queued the import, with the entry in the scope of every log line the run writes.
    /// </summary>
    private static async Task<SupervisedImportRun<ImportEntryRunOutcome>> SuperviseRunAsync(
        IServiceProvider serviceProvider,
        ContentTransferEntry entry,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var tags = new TagList
        {
            { ContentTransferDiagnostics.ContentTypeTag, entry.ContentType },
            { CrestAppsOrchardCoreTelemetry.FormatTag, ContentTransferDiagnostics.GetFormat(entry.StoredFileName) },
        };

        using var telemetry = TelemetryScope.StartLinked(
            ContentTransferDiagnostics.ActivitySource,
            "crestapps.contenttransfer.import.run",
            ContentTransferDiagnostics.ImportDuration,
            ContentTransferDiagnostics.GetTraceParent(entry),
            tags);

        telemetry.SetSpanTag(ContentTransferDiagnostics.EntryIdSpanTag, entry.EntryId);

        using var logScope = logger.BeginScope(new Dictionary<string, object>
        {
            ["EntryId"] = entry.EntryId,
            ["ContentType"] = entry.ContentType,
            ["Direction"] = entry.Direction.ToString(),
        });

        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportActive, 1);

        try
        {
            var run = await ImportRunSupervisor.RunAsync(
                (monitor, token) => ProcessEntryInScopeAsync(serviceProvider, entry.EntryId, monitor, token),
                RunLimits,
                logger,
                entry.EntryId,
                cancellationToken);

            var outcome = GetRunOutcome(run);

            telemetry.SetOutcome(outcome);

            if (outcome is ContentTransferDiagnostics.OutcomeFailed or ContentTransferDiagnostics.OutcomeRetry or ContentTransferDiagnostics.OutcomeAbandoned)
            {
                telemetry.Activity?.SetStatus(ActivityStatusCode.Error, run.AbandonReason ?? outcome);
            }

            return run;
        }
        catch (Exception ex)
        {
            telemetry.Fail(ex);

            var outcome = ex is OperationCanceledException
                ? ContentTransferDiagnostics.OutcomeStopped
                : ContentTransferDiagnostics.OutcomeFailed;

            telemetry.SetOutcome(outcome);

            throw;
        }
        finally
        {
            ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportActive, -1);
        }
    }

    internal static string GetRunOutcome(SupervisedImportRun<ImportEntryRunOutcome> run)
    {
        if (run.Abandoned)
        {
            return ContentTransferDiagnostics.OutcomeAbandoned;
        }

        return run.Result switch
        {
            ImportEntryRunOutcome.Completed => ContentTransferDiagnostics.OutcomeCompleted,
            ImportEntryRunOutcome.Continue => ContentTransferDiagnostics.OutcomeContinued,
            ImportEntryRunOutcome.RetryAfterFailure => ContentTransferDiagnostics.OutcomeRetry,
            ImportEntryRunOutcome.Failed => ContentTransferDiagnostics.OutcomeFailed,
            _ => ContentTransferDiagnostics.OutcomeStopped,
        };
    }

    private static async Task<ImportEntryRunOutcome> ProcessEntryInScopeAsync(IServiceProvider serviceProvider, string entryId, ImportRunMonitor monitor, CancellationToken cancellationToken)
    {
        await using var scope = serviceProvider.CreateAsyncScope();

        return await ProcessEntryAsync(scope.ServiceProvider, entryId, monitor, cancellationToken);
    }

    /// <summary>
    /// Reports an import whose lock another run holds. Finding the lock taken is normal while a run works through a
    /// large file; it is reported as a warning only once the import has gone a while without saving progress, which
    /// used to be the only sign of a run stuck on a row, and nothing was logged at all.
    /// </summary>
    private static void LogLockTaken(ILogger logger, IClock clock, ContentTransferEntry entry)
    {
        var lastSavedUtc = entry.ProcessSaveUtc ?? entry.CreatedUtc;

        if (clock.UtcNow - lastSavedUtc >= _stalledProgressThreshold)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "The import of entry '{EntryId}' has not saved progress since {LastSavedUtc:u}, and another run still holds its lock. That run is stopped once a row runs longer than {RowTimeout} or the run passes {RunTimeout}; the import then resumes from its last saved row.",
                    entry.EntryId,
                    lastSavedUtc,
                    RunLimits.RowTimeout,
                    RunLimits.RunTimeout);
            }

            return;
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("The import of entry '{EntryId}' is already being processed by another run.", entry.EntryId);
        }
    }

    /// <summary>
    /// Remembers the row an abandoned run was stuck on, so a row that stops run after run is skipped instead of holding
    /// the import at the same place forever. The entry is saved with a concurrency check: if the abandoned run managed
    /// to save a batch after all, its progress stands and the row is not recorded.
    /// </summary>
    private static async Task RecordStalledRowAsync(IServiceProvider serviceProvider, string entryId, int rowIndex, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<ISession>();
            var entry = await session.Query<ContentTransferEntry, ContentTransferEntryIndex>(x => x.EntryId == entryId).FirstOrDefaultAsync(cancellationToken);

            if (entry == null || entry.Status.ShouldStopImport())
            {
                return;
            }

            var progressPart = entry.GetOrCreate<ImportFileProcessStatsPart>();
            RecordStalledRow(progressPart, rowIndex);
            entry.Put(progressPart);

            await session.SaveAsync(entry, true, collection: null, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportStalledRows, 1, CrestAppsOrchardCoreTelemetry.ResultTag, "recorded");

            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "Row {RowIndex} of the import of entry '{EntryId}' has now stopped {Attempts} of the {MaxAttempts} runs allowed before it is skipped.",
                    rowIndex,
                    entryId,
                    progressPart.StalledRowAttempts,
                    MaxStalledRowAttempts);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportStalledRows, 1, CrestAppsOrchardCoreTelemetry.ResultTag, "unrecorded");

            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Could not record that the import of entry '{EntryId}' stopped on row {RowIndex}.", entryId, rowIndex);
            }
        }
    }

    internal static void RecordStalledRow(ImportFileProcessStatsPart progressPart, int rowIndex)
    {
        if (progressPart.StalledRow == rowIndex)
        {
            progressPart.StalledRowAttempts++;

            return;
        }

        progressPart.StalledRow = rowIndex;
        progressPart.StalledRowAttempts = 1;
    }

    internal static bool ShouldSkipStalledRow(ImportFileProcessStatsPart progressPart, int rowIndex)
        => progressPart.StalledRow == rowIndex
            && progressPart.StalledRowAttempts >= MaxStalledRowAttempts;
}
