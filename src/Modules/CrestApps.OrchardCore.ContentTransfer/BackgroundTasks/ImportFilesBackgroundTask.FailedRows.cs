using System.Data;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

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

            // The row filters don't see it again with the saved rows of its batch either.
            progressPart.RowByRowFailedRows ??= [];
            progressPart.RowByRowFailedRows.Add(rowIndex);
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

        // Its error was saved with a row before it, and the run stopped in between.
        return progressPart.RowByRowFailedRows?.Contains(rowIndex) == true;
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
        progressPart.RowByRowFailedRows ??= [];
        progressPart.RowByRowFailedRows.Add(rowIndex);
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
    /// Makes the rows of a batch that was rolled back be saved one at a time when they run again. What a row does outside the
    /// database, such as a mail or a call to another system, can't be rolled back, so a second failure in the batch would
    /// repeat it for every good row before it, and so would a third (#1800). Saved one by one, a good row runs twice at most.
    /// </summary>
    /// <param name="progressPart">The import's progress, as last saved.</param>
    /// <param name="batch">The rows of the batch that was rolled back.</param>
    internal static void GoOnRowByRow(ImportFileProcessStatsPart progressPart, ImportRowRange batch)
    {
        if (batch.Last == 0)
        {
            return;
        }

        progressPart.RowByRowUntil = IsRowByRow(progressPart, batch) ? Math.Max(progressPart.RowByRowUntil, batch.Last) : batch.Last;

        // The batch read again after a failure starts at the first row that isn't saved, and is still the batch that failed.
        if (batch.First < progressPart.RowByRowFrom || batch.First > progressPart.RowByRowBatchEnd)
        {
            progressPart.RowByRowFrom = batch.First;
            progressPart.RowByRowBatchEnd = batch.Last;

            // A skipped row past the saved progress is read again.
            progressPart.RowByRowFailedRows?.RemoveWhere(row => row < batch.First && row <= progressPart.CurrentRow);
        }
    }

    /// <summary>
    /// Remembers the row an abandoned run was stuck on, so a row that stops run after run is skipped instead of holding
    /// the import at the same place forever. The entry is saved with a concurrency check: if the abandoned run managed
    /// to save a batch after all, its progress stands and the row is not recorded.
    /// </summary>
    /// <remarks>
    /// A run may also be stuck on a whole batch, whose rows an importer saves together or a filter looks up together. When it is
    /// the first batch, none of its rows is blamed for that: the import is marked as failed after a few such runs, as after any
    /// other failure, and says which rows it was on.
    /// </remarks>
    internal static async Task RecordStalledRowAsync(IServiceProvider serviceProvider, string entryId, int rowIndex, ImportRowRange batch, bool isWholeBatch, ILogger logger, CancellationToken cancellationToken)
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
            var isFirstBatch = isWholeBatch && progressPart.CurrentRow == 0;

            if (isFirstBatch)
            {
                RecordStalledBatch(scope.ServiceProvider, entry, progressPart, batch);
            }
            else
            {
                RecordStalledRow(progressPart, rowIndex, batch);
            }

            entry.Put(progressPart);

            await session.SaveAsync(entry, true, collection: null, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportStalledRows, 1, CrestAppsOrchardCoreTelemetry.ResultTag, "recorded");

            if (entry.Status == ContentTransferEntryStatus.Failed)
            {
                ContentTransferDiagnostics.Add(ContentTransferDiagnostics.ImportEntriesFailed, 1, CrestAppsOrchardCoreTelemetry.ReasonTag, "repeated_failures");
            }

            if (isFirstBatch && logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "The rows {FirstRow} to {LastRow} of the import of entry '{EntryId}', worked on together, have now stopped {Attempts} of the {MaxAttempts} runs allowed before the import is marked as failed.",
                    batch.First,
                    batch.Last,
                    entryId,
                    progressPart.FailedRunAttempts,
                    MaxFailedRunAttempts);
            }
            else if (logger.IsEnabled(LogLevel.Warning))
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

    // The import isn't marked as failed before the last allowed run: whatever held the rows may work again.
    private static void RecordStalledBatch(IServiceProvider serviceProvider, ContentTransferEntry entry, ImportFileProcessStatsPart progressPart, ImportRowRange batch)
    {
        if (!RecordFailedRun(progressPart))
        {
            return;
        }

        var nowUtc = serviceProvider.GetRequiredService<IClock>().UtcNow;

        entry.Status = ContentTransferEntryStatus.Failed;
        entry.Error = serviceProvider.GetRequiredService<IStringLocalizer<ImportFilesBackgroundTask>>()["Importing the rows {0} to {1} stopped responding {2} times.", batch.First, batch.Last, progressPart.FailedRunAttempts];
        entry.ProcessSaveUtc = nowUtc;
        entry.CompletedUtc = nowUtc;
    }

    /// <summary>
    /// Records the row a run stopped on. A run also stops on a row that is saved, when a filter that sees it again doesn't
    /// respond. That row can't be skipped like one to import, so the import goes on without showing the filters such rows.
    /// </summary>
    /// <param name="progressPart">The import's progress, as last saved.</param>
    /// <param name="rowIndex">The row.</param>
    /// <param name="batch">The rows of the batch that was rolled back.</param>
    private static void RecordStalledRow(ImportFileProcessStatsPart progressPart, int rowIndex, ImportRowRange batch)
    {
        GoOnRowByRow(progressPart, batch);

        if (rowIndex <= progressPart.CurrentRow)
        {
            progressPart.RowByRowFrom = progressPart.CurrentRow + 1;

            return;
        }

        RecordStalledRow(progressPart, rowIndex);
    }

    /// <summary>
    /// Returns whether a batch has rows of a batch that failed.
    /// </summary>
    /// <param name="progressPart">The import's progress.</param>
    /// <param name="batch">The rows of the batch.</param>
    internal static bool IsRowByRow(ImportFileProcessStatsPart progressPart, ImportRowRange batch)
        => batch.First <= progressPart.RowByRowUntil && batch.Last >= progressPart.RowByRowFrom;

    /// <summary>
    /// Saves the rows of a batch together, or one at a time. Each row is then committed with the progress up to it, so a
    /// failure takes back only its own row, and the run goes on with it. The whole batch waits once for its turn at the
    /// database: row by row, each would wait for a batch of every other bulk job.
    /// </summary>
    /// <param name="isRowByRow">Whether to save the rows one at a time.</param>
    /// <param name="newRecords">The rows that make an item.</param>
    /// <param name="existingRows">The rows that change one, by the item's id. One at a time, a row that a later one replaces is
    /// saved too: the later one may fail when the rows before it are done.</param>
    /// <param name="progressPart">The import's progress, up to the last row read.</param>
    /// <param name="saveAsync">Saves rows with the progress; returns whether the import goes on.</param>
    /// <returns>Whether the import goes on.</returns>
    private static async Task<bool> SaveRowsAsync(
        bool isRowByRow,
        Dictionary<int, DataRow> newRecords,
        ImportItemRows existingRows,
        ImportFileProcessStatsPart progressPart,
        Func<Dictionary<int, DataRow>, Dictionary<string, KeyValuePair<int, DataRow>>, Task<bool>> saveAsync)
    {
        // Without a row to import, the progress past the skipped ones is saved.
        if (!isRowByRow || newRecords.Count + existingRows.Count == 0)
        {
            return await saveAsync(newRecords, existingRows);
        }

        var lastRead = progressPart.CurrentRow;
        var processed = progressPart.TotalProcessed;
        var rows = newRecords.Select(row => (Index: row.Key, Created: new Dictionary<int, DataRow> { [row.Key] = row.Value }, Updated: new Dictionary<string, KeyValuePair<int, DataRow>>()))
            .Concat(existingRows.All.Select(row => (Index: row.Value.Key, Created: new Dictionary<int, DataRow>(), Updated: new Dictionary<string, KeyValuePair<int, DataRow>>(StringComparer.OrdinalIgnoreCase) { [row.Key] = row.Value })))
            .OrderBy(row => row.Index)
            .ToList();

        for (var i = 0; i < rows.Count; i++)
        {
            // The rows up to the next one were skipped, so they are done with this one: a bad row isn't tried again.
            progressPart.CurrentRow = i == rows.Count - 1 ? lastRead : rows[i + 1].Index - 1;
            progressPart.TotalProcessed = processed - (lastRead - progressPart.CurrentRow);

            if (!await saveAsync(rows[i].Created, rows[i].Updated))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Shows the row filters the rows of a failed batch that were saved one by one before another of its rows failed. The run
    /// goes on after them with new filters, and one that skips a row that repeats an earlier row, such as a phone number twice
    /// in a file, must know them. Their decisions about these rows are dropped: the rows are imported.
    /// </summary>
    private static async Task FilterSavedRowsAgainAsync(
        ImportRunFile file,
        DataTable dataTable,
        List<IContentImportRowFilter> rowFilters,
        ContentTypeDefinition contentTypeDefinition,
        ContentTransferEntry entry,
        ImportFileProcessStatsPart progressPart,
        ImportRunMonitor monitor,
        CancellationToken cancellationToken)
    {
        if (rowFilters.Count == 0 || progressPart.CurrentRow < progressPart.RowByRowFrom || progressPart.CurrentRow >= progressPart.RowByRowUntil)
        {
            return;
        }

        var rows = file.ReadAfter(progressPart.RowByRowFrom - 1, cancellationToken)
            .TakeWhile(row => row.Key <= progressPart.CurrentRow)
            .Where(row => progressPart.RowByRowFailedRows?.Contains(row.Key) != true)
            .Select(row => CreateRowContext(dataTable, row.Key, row.Value, contentTypeDefinition, entry))
            .Where(context => context is not null)
            .ToList();

        await FilterPendingRowsAsync(
            rows,
            rowFilters,
            contentTypeDefinition,
            entry,
            new ImportFileProcessStatsPart(),
            indexOfKeyColumn: -1,
            newRecords: [],
            existingRows: new ImportItemRows(),
            monitor,
            cancellationToken);
    }

    // Returns null for a row with no values.
    private static ContentImportRowFilterContext CreateRowContext(DataTable dataTable, int rowIndex, string[] rowValues, ContentTypeDefinition contentTypeDefinition, ContentTransferEntry entry)
    {
        var dataRow = dataTable.NewRow();
        var isEmpty = true;

        for (var colIndex = 0; colIndex < rowValues.Length && colIndex < dataTable.Columns.Count; colIndex++)
        {
            var value = NormalizeCellValue(rowValues[colIndex]);

            // A DataRow cannot hold null; DBNull is its null, and reads back as no text like an empty cell.
            dataRow[colIndex] = (object)value ?? DBNull.Value;

            if (!string.IsNullOrWhiteSpace(value))
            {
                isEmpty = false;
            }
        }

        return isEmpty
            ? null
            : new ContentImportRowFilterContext
            {
                Row = dataRow,
                Columns = dataTable.Columns,
                ContentTypeDefinition = contentTypeDefinition,
                Entry = entry,
                RowIndex = rowIndex,
            };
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
        ImportRowRange batch,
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
            return await RecordFailedWriteRowAsync(serviceProvider, entryId, batch, rowWriteException, logger, cancellationToken);
        }

        // The session that ran the import is unusable after a failed save, and saving the failure through it fails
        // too, which left the entry in Processing with no error and the same rows retried every run.
        return await RecordImportFailureAsync(serviceProvider, entryId, batch, exception, localizer, cancellationToken);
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
    /// rolled back, so the run goes on from its last saved row, one row at a time to the end of that batch, and the row is
    /// skipped with its error when it is read again. The entry is saved with a concurrency check, so a run that saved since
    /// keeps its progress.
    /// </summary>
    private static async Task<ImportEntryRunOutcome> RecordFailedWriteRowAsync(
        IServiceProvider serviceProvider,
        string entryId,
        ImportRowRange batch,
        ImportRowWriteException exception,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning(
                exception.InnerException,
                "Saving row {RowIndex} of the import of entry '{EntryId}' failed after it began to change its item. The batch was rolled back and runs again without the row, one row at a time.",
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
            GoOnRowByRow(progressPart, batch);
            RecordFailedWriteRow(progressPart, exception.RowIndex, exception.Message);
            entry.Put(progressPart);

            await session.SaveAsync(entry, true, collection: null, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            RecordImportFailure("row_write");

            // The import goes on at once: the row is skipped, so the batch does not fail on it again.
            return ImportEntryRunOutcome.ContinueInRun;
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
