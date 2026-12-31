using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ContentTransfer.Models;

public sealed class ImportFileProcessStatsPart : ContentPart
{
    /// <summary>
    /// The most rows that keep their error message. The part is saved with the entry after every batch, so a file
    /// where most rows fail would otherwise rewrite every message each time; <see cref="Errors"/> still lists every
    /// failed row.
    /// </summary>
    public const int MaxStoredErrorMessages = 1000;

    /// <summary>
    /// Current row being processed.
    /// </summary>
    public int CurrentRow { get; set; }

    /// <summary>
    /// Total processes records.
    /// </summary>

    public int TotalProcessed { get; set; }

    /// <summary>
    /// Total successfully imported records.
    /// </summary>
    public int ImportedCount { get; set; }

    /// <summary>
    /// The index of each row that failed validation.
    /// </summary>
    public HashSet<int> Errors { get; set; }

    /// <summary>
    /// The error message for each failed row, kept for at most <see cref="MaxStoredErrorMessages"/> rows.
    /// </summary>
    public Dictionary<int, string> ErrorMessages { get; set; }

    /// <summary>
    /// The failed rows for each kind of error, keyed by the kind's display name, such as "On a national do-not-call
    /// registry". Unlike <see cref="ErrorMessages"/> it is kept for every failed row, as it costs a row number per row,
    /// so it counts the rows that failed for each reason and names the reason of a row whose message was not kept.
    /// </summary>
    public Dictionary<string, HashSet<int>> ErrorCategories { get; set; }

    /// <summary>
    /// Total records available if the file.
    /// </summary>
    public int TotalRecords { get; set; }

    /// <summary>
    /// The row the last run that stopped responding was stuck on; 0 when no run has.
    /// </summary>
    public int StalledRow { get; set; }

    /// <summary>
    /// How many runs in a row got stuck on <see cref="StalledRow"/>. Once it reaches the limit the row is skipped
    /// and recorded as an error.
    /// </summary>
    public int StalledRowAttempts { get; set; }

    /// <summary>
    /// The saved row the last failed run stopped at; 0 when no run has failed.
    /// </summary>
    public int FailedRunRow { get; set; }

    /// <summary>
    /// How many runs in a row failed at <see cref="FailedRunRow"/> without saving any progress. The import keeps
    /// resuming on its own until it reaches the limit, then it is marked as failed.
    /// </summary>
    public int FailedRunAttempts { get; set; }

    /// <summary>
    /// The rows after <see cref="CurrentRow"/> whose save failed once they had begun to change their item, with the
    /// error. Their batch was rolled back, and each is skipped and recorded with its error when the batch runs again.
    /// </summary>
    public Dictionary<int, string> FailedWriteRows { get; set; }

    /// <summary>
    /// The first row of the batch that failed and was rolled back last; 0 when none did. The rows from it to
    /// <see cref="RowByRowUntil"/> are saved one at a time instead of together, so another failure among them repeats no row
    /// that was imported, and the row filters see the saved ones among them again after such a failure.
    /// </summary>
    public int RowByRowFrom { get; set; }

    /// <summary>
    /// The last row of the batch that starts at <see cref="RowByRowFrom"/>. What is left of it is read again with the rows after
    /// it, so a failure there is one of the same batch until the import is past this row.
    /// </summary>
    public int RowByRowBatchEnd { get; set; }

    /// <summary>
    /// The last row that is saved on its own.
    /// </summary>
    public int RowByRowUntil { get; set; }

    /// <summary>
    /// The rows from <see cref="RowByRowFrom"/> to <see cref="RowByRowUntil"/> that could not be saved. They are not tried
    /// again, whichever row the import goes on from.
    /// </summary>
    public HashSet<int> RowByRowFailedRows { get; set; }
}
