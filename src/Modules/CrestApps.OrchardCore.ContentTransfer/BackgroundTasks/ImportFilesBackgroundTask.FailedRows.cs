using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using YesSql;

namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

public sealed partial class ImportFilesBackgroundTask
{
    /// <summary>
    /// Skips a row that stopped one run after another, or whose save failed part way in an earlier run, and records it
    /// with its error. Returns whether the row was skipped.
    /// </summary>
    private static bool SkipRow(
        ImportFileProcessStatsPart progressPart,
        int rowIndex,
        string entryId,
        ILogger logger,
        IStringLocalizer localizer,
        ImportRunTelemetry runTelemetry)
    {
        // A row that stopped one run after another would otherwise hold the import at the same place forever.
        if (ShouldSkipStalledRow(progressPart, rowIndex))
        {
            AddRowError(
                progressPart,
                rowIndex,
                localizer["Importing this row stopped responding {0} times, so it was skipped.", progressPart.StalledRowAttempts],
                localizer["Stopped responding"]);

            runTelemetry.AddRow(ContentTransferDiagnostics.ResultSkippedStalled);

            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "Row {RowIndex} of the import of entry '{EntryId}' was skipped because importing it stopped responding {Attempts} times.",
                    rowIndex,
                    entryId,
                    progressPart.StalledRowAttempts);
            }

            return true;
        }

        // A row whose save failed part way rolled its batch back; the batch runs again without it.
        if (TakeFailedWriteRow(progressPart, rowIndex, out var failedWriteError))
        {
            AddRowError(progressPart, rowIndex, failedWriteError, localizer["Could not be imported"]);
            runTelemetry.AddError(ContentTransferDiagnostics.ReasonHandlerException);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Remembers a row whose save failed after it began to change its item, so the batch, rolled back, runs again
    /// without it and the row is recorded with its error.
    /// </summary>
    internal static void RecordFailedWriteRow(ImportFileProcessStatsPart progressPart, int rowIndex, string errorMessage)
    {
        progressPart.FailedWriteRows ??= [];
        progressPart.FailedWriteRows[rowIndex] = string.IsNullOrWhiteSpace(errorMessage)
            ? "The row failed to import."
            : errorMessage;
    }

    /// <summary>
    /// Returns whether a row is one whose save failed part way, with its error, and forgets it: the error goes into the
    /// row errors that are saved with the batch.
    /// </summary>
    internal static bool TakeFailedWriteRow(ImportFileProcessStatsPart progressPart, int rowIndex, out string errorMessage)
    {
        errorMessage = null;

        return progressPart.FailedWriteRows is { } rows && rows.Remove(rowIndex, out errorMessage);
    }

    /// <summary>
    /// Handles a run that threw. The run's session is cancelled first: YesSql commits the open transaction of a session
    /// that has saved once when the session is disposed, so the failed batch would otherwise be committed without its
    /// progress and run again (review 4). A stopping host or an abandoned run then records nothing; a row whose save
    /// failed part way is skipped when the batch runs again; any other failure is recorded as before.
    /// </summary>
    private static async Task<ImportEntryRunOutcome> HandleFailedRunAsync(
        IServiceProvider serviceProvider,
        ISession session,
        string entryId,
        Exception exception,
        IStringLocalizer localizer,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        await CancelSessionAsync(session, logger);

        // The host is stopping, or the watchdog gave up on this run and another may already have taken over. This run
        // records nothing; the entry stays in Processing and the next run resumes it from its saved row.
        if (cancellationToken.IsCancellationRequested)
        {
            return ImportEntryRunOutcome.Stop;
        }

        if (exception is ImportRowWriteException rowWriteException)
        {
            return await RecordFailedWriteRowAsync(serviceProvider, entryId, rowWriteException, logger, cancellationToken);
        }

        // The session that ran the import is unusable after a failed save, and saving the failure through it fails
        // too, which left the entry in Processing with no error and the same rows retried every run.
        return await RecordImportFailureAsync(serviceProvider, entryId, exception, localizer, cancellationToken);
    }

    /// <summary>
    /// Rolls back what the run's session holds and keeps it from committing anything more. YesSql commits the open
    /// transaction of a session that has saved once when the session is disposed, so a batch that failed half way would
    /// otherwise be committed without its progress, and run again.
    /// </summary>
    internal static async Task CancelSessionAsync(ISession session, ILogger logger)
    {
        try
        {
            await session.CancelAsync();
        }
        catch (Exception ex)
        {
            // The connection may already be gone, which rolls the transaction back too.
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(ex, "Could not cancel the session of a failed import run.");
            }
        }
    }

    /// <summary>
    /// Records, in a scope of its own, a row whose save failed after it began to change its item. The run's batch was
    /// rolled back, so the import continues from its last saved row, and the row is skipped with its error when it is
    /// read again. The entry is saved with a concurrency check, so a run that saved since keeps its progress.
    /// </summary>
    private static async Task<ImportEntryRunOutcome> RecordFailedWriteRowAsync(
        IServiceProvider serviceProvider,
        string entryId,
        ImportRowWriteException exception,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning(
                exception.InnerException,
                "Saving row {RowIndex} of the import of entry '{EntryId}' failed after it began to change its item. The batch was rolled back and runs again without the row.",
                exception.RowIndex,
                entryId);
        }

        try
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<ISession>();
            var entry = await session.Query<ContentTransferEntry, ContentTransferEntryIndex>(x => x.EntryId == entryId).FirstOrDefaultAsync(cancellationToken);

            if (entry == null || entry.Status.ShouldStopImport())
            {
                return ImportEntryRunOutcome.Stop;
            }

            var progressPart = entry.GetOrCreate<ImportFileProcessStatsPart>();
            RecordFailedWriteRow(progressPart, exception.RowIndex, exception.Message);
            entry.Put(progressPart);

            await session.SaveAsync(entry, true, collection: null, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            RecordImportFailure("row_write");

            // The import goes on at once: the row is skipped, so the batch does not fail on it again.
            return ImportEntryRunOutcome.Continue;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Could not record that saving row {RowIndex} of the import of entry '{EntryId}' failed.", exception.RowIndex, entryId);
            }

            RecordImportFailure("unrecorded");

            return ImportEntryRunOutcome.RetryAfterFailure;
        }
    }
}
