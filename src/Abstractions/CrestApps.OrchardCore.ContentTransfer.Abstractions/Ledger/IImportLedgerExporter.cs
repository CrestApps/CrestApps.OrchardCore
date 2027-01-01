namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Writes the rows of a run to a file in one of Content Transfer's file formats.
/// </summary>
public interface IImportLedgerExporter
{
    /// <summary>
    /// Gets the extensions it can write, such as <c>.csv</c> and, when its feature is enabled, <c>.xlsx</c>.
    /// </summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>
    /// Writes the rows.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="query">Which of its rows.</param>
    /// <param name="extension">One of <see cref="Extensions"/>.</param>
    /// <param name="stream">The stream to write to. It stays open.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>How many rows were written.</returns>
    Task<long> WriteAsync(ImportRun run, ImportLedgerQuery query, string extension, Stream stream, CancellationToken cancellationToken = default);
}
