using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Keeps the import runs.
/// </summary>
public interface IImportRunStore : ICatalog<ImportRun>
{
    /// <summary>
    /// Returns a page of an importer's runs, newest first.
    /// </summary>
    /// <param name="importer">The importer, such as <c>Moodle</c>.</param>
    /// <param name="skip">How many runs to skip.</param>
    /// <param name="take">How many runs to return.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>How many runs there are, and the page of them.</returns>
    Task<(int Count, IReadOnlyList<ImportRun> Items)> PageByImporterAsync(string importer, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the runs of an importer that have not ended.
    /// </summary>
    /// <param name="importer">The importer.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The runs, oldest first.</returns>
    Task<IReadOnlyList<ImportRun>> GetOpenAsync(string importer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a run: writes its totals, as the database counts them, and when it ended.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="status">How it ended: completed or canceled.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task.</returns>
    Task EndAsync(ImportRun run, ImportRunStatus status, CancellationToken cancellationToken = default);
}
