using CrestApps.OrchardCore.YesSql.Core.Services;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Keeps the import runs in YesSql.
/// </summary>
public sealed class ImportRunStore : DocumentCatalog<ImportRun, ImportRunIndex>, IImportRunStore
{
    private static readonly ImportRunStatus[] _open =
    [
        .. Enum.GetValues<ImportRunStatus>().Where(status => !status.IsEnded()),
    ];

    private readonly IImportLedger _ledger;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportRunStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="ledger">The ledger the totals of a run come from.</param>
    /// <param name="clock">The clock.</param>
    public ImportRunStore(
        ISession session,
        IImportLedger ledger,
        IClock clock)
        : base(session)
    {
        CollectionName = ImportLedgerConstants.CollectionName;
        _ledger = ledger;
        _clock = clock;
    }

    /// <summary>
    /// Gets a value indicating whether two saves of one run from different units of work conflict, so a worker that
    /// goes on can't undo a person's pause.
    /// </summary>
    protected override bool CheckConcurrency => true;

    /// <inheritdoc/>
    public async Task<(int Count, IReadOnlyList<ImportRun> Items)> PageByImporterAsync(string importer, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(importer);

        var query = Session.Query<ImportRun, ImportRunIndex>(index => index.Importer == importer, collection: CollectionName);
        var count = await query.CountAsync(cancellationToken);
        var runs = await query
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.DocumentId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, [.. runs]);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ImportRun>> GetOpenAsync(string importer, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(importer);

        var runs = await Session
            .Query<ImportRun, ImportRunIndex>(index => index.Importer == importer && index.Status.IsIn(_open), collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ListAsync(cancellationToken);

        return [.. runs];
    }

    /// <inheritdoc/>
    public async Task EndAsync(ImportRun run, ImportRunStatus status, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (!status.IsEnded())
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "A run ends completed or canceled.");
        }

        run.Totals = [.. await _ledger.GetTotalsAsync(run.ItemId, cancellationToken)];
        run.Status = status;
        run.EndedUtc = _clock.UtcNow;

        await UpdateAsync(run, cancellationToken);
    }
}
