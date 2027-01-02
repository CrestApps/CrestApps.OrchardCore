using System.Runtime.CompilerServices;
using CrestApps.Core;
using CrestApps.OrchardCore.Records;
using Dapper;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Keeps the import ledger in YesSql.
/// </summary>
public sealed class ImportLedger : IImportLedger
{
    private const int FindBatchSize = 200;
    private const int ReadBatchSize = 500;

    private readonly ISession _session;
    private readonly IStore _store;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedger"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the entries are written in.</param>
    /// <param name="store">The YesSql store, for the session a long read uses.</param>
    /// <param name="clock">The clock.</param>
    public ImportLedger(
        ISession session,
        IStore store,
        IClock clock)
    {
        _session = session;
        _store = store;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task RecordAsync(ImportRun run, IReadOnlyCollection<ImportLedgerResult> results, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrEmpty(run.ItemId);
        ArgumentNullException.ThrowIfNull(results);

        if (results.Count == 0)
        {
            return;
        }

        var keys = new HashSet<ExternalRecordKey>();

        foreach (var result in results)
        {
            Validate(run, result);

            if (!keys.Add(result.Key))
            {
                throw new ArgumentException($"The record '{result.Key}' has more than one outcome in the batch.", nameof(results));
            }
        }

        var scope = run.IsDryRun ? run.ItemId : null;
        var known = await ReadByKeysAsync(keys, scope, cancellationToken);
        var now = _clock.UtcNow;

        foreach (var result in results)
        {
            if (!known.TryGetValue(result.Key, out var entry))
            {
                entry = new ImportLedgerEntry
                {
                    ItemId = UniqueId.GenerateId(),
                    SourceSystem = result.Key.Source,
                    SourceKind = result.Key.Kind,
                    SourceId = result.Key.Id,
                    IsDryRun = run.IsDryRun,
                    CreatedUtc = now,
                };
            }

            Apply(entry, run, result, now);

            await _session.SaveAsync(entry, collection: ImportLedgerConstants.CollectionName, cancellationToken: cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<ExternalRecordKey, ImportLedgerEntry>> FindAsync(
        IReadOnlyCollection<ExternalRecordKey> keys,
        ImportRun run = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var wanted = keys.Where(key => !key.IsEmpty).ToHashSet();
        var found = run is { IsDryRun: true }
            ? await ReadByKeysAsync(wanted, run.ItemId, cancellationToken)
            : [];

        wanted.ExceptWith(found.Keys);

        foreach (var (key, entry) in await ReadByKeysAsync(wanted, scope: null, cancellationToken))
        {
            found[key] = entry;
        }

        return found;
    }

    /// <inheritdoc />
    public async Task AcceptVersionAsync(ExternalRecordKey key, string knownVersion, string version, CancellationToken cancellationToken = default)
    {
        if ((await ReadByKeysAsync([key], scope: null, cancellationToken)).GetValueOrDefault(key) is { TargetVersion: not null } entry &&
            string.Equals(entry.TargetVersion, knownVersion, StringComparison.Ordinal))
        {
            entry.TargetVersion = version;
            await _session.SaveAsync(entry, collection: ImportLedgerConstants.CollectionName, cancellationToken: cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ImportLedgerEntry>> FindByTargetAsync(RecordRef target, CancellationToken cancellationToken = default)
    {
        if (target.IsEmpty)
        {
            return [];
        }

        var entries = await _session
            .Query<ImportLedgerEntry, ImportLedgerEntryIndex>(
                index => index.TargetKind == target.Kind && index.TargetId == target.Id && !index.IsDryRun,
                collection: ImportLedgerConstants.CollectionName)
            .OrderBy(index => index.DocumentId)
            .ListAsync(cancellationToken);

        return [.. entries];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ImportLedgerEntry>> FindByPersonAsync(string sourceSystem, string personId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceSystem);
        ArgumentException.ThrowIfNullOrEmpty(personId);

        var entries = await _session
            .Query<ImportLedgerEntry, ImportLedgerEntryIndex>(index => index.PersonId == personId, collection: ImportLedgerConstants.CollectionName)
            .OrderBy(index => index.DocumentId)
            .ListAsync(cancellationToken);

        // Another system may have a person with the same number.
        return [.. entries.Where(entry => string.Equals(entry.SourceSystem, sourceSystem, StringComparison.Ordinal))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ImportLedgerEntry>> ForgetPersonAsync(string sourceSystem, string personId, CancellationToken cancellationToken = default)
    {
        var entries = await FindByPersonAsync(sourceSystem, personId, cancellationToken);

        foreach (var entry in entries)
        {
            entry.Label = null;

            // A sentence needs as many values as before.
            entry.Reason = entry.Reason is { Values.Length: > 0 } reason ? new ImportReason(reason.Code, [.. reason.Values.Select(_ => string.Empty)]) : entry.Reason;
            await _session.SaveAsync(entry, collection: ImportLedgerConstants.CollectionName, cancellationToken: cancellationToken);
        }

        return entries;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ImportLedgerTotal>> GetTotalsAsync(string runId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(runId);

        // The statement runs on the session's own transaction, so it has to see what the session has not written yet.
        await _session.FlushAsync(cancellationToken);
        var transaction = await _session.BeginTransactionAsync(cancellationToken);

        var totals = await transaction.Connection.QueryAsync<ImportLedgerTotal>(new CommandDefinition(
            ImportLedgerQueries.BuildTotalsSql(_store.Configuration),
            new DynamicParameters(new Dictionary<string, object> { [ImportLedgerQueries.RunIdParameter] = runId }),
            transaction,
            cancellationToken: cancellationToken));

        return
        [
            .. totals
                .OrderBy(total => total.SourceKind, StringComparer.Ordinal)
                .ThenBy(total => total.Outcome)
                .ThenBy(total => total.ReasonCode, StringComparer.Ordinal)
                .ThenBy(total => total.GroupId, StringComparer.Ordinal),
        ];
    }

    /// <inheritdoc/>
    public async Task<(int Count, IReadOnlyList<ImportLedgerEntry> Items)> PageAsync(ImportLedgerQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        var count = await BuildQuery(_session, query).CountAsync(cancellationToken);
        var items = await BuildQuery(_session, query)
            .OrderBy(index => index.DocumentId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, [.. items]);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ImportLedgerEntry> ReadAsync(ImportLedgerQuery query, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var afterId = 0L;

        while (true)
        {
            // A session keeps every document it loaded, so each batch has one of its own.
            await using var session = _store.CreateSession();

            var batch = (await BuildQuery(session, query)
                .Where(index => index.DocumentId > afterId)
                .OrderBy(index => index.DocumentId)
                .Take(ReadBatchSize)
                .ListAsync(cancellationToken)).ToArray();

            foreach (var entry in batch)
            {
                yield return entry;
            }

            if (batch.Length < ReadBatchSize)
            {
                yield break;
            }

            var lastItemId = batch[^1].ItemId;

            afterId = (await session
                .QueryIndex<ImportLedgerEntryIndex>(index => index.ItemId == lastItemId, ImportLedgerConstants.CollectionName)
                .FirstOrDefaultAsync(cancellationToken)).DocumentId;
        }
    }

    private static void Apply(ImportLedgerEntry entry, ImportRun run, ImportLedgerResult result, DateTime now)
    {
        entry.Outcome = result.Outcome;
        entry.Reason = result.Reason;
        entry.RunId = run.ItemId;
        entry.ModifiedUtc = now;
        entry.GroupId = result.GroupId ?? entry.GroupId;
        entry.Label = result.Label ?? entry.Label;
        entry.PersonId = result.PersonId ?? entry.PersonId;
        entry.SourceHash = result.SourceHash ?? entry.SourceHash;
        entry.TargetVersion = result.TargetVersion ?? entry.TargetVersion;

        if (!result.Target.IsEmpty)
        {
            entry.Target = result.Target;
        }
    }

    private static void Validate(ImportRun run, ImportLedgerResult result)
    {
        var key = result.Key;

        if (key.IsEmpty)
        {
            throw new ArgumentException("An outcome names no outside record.", nameof(result));
        }

        if (!string.Equals(key.Source, run.SourceSystem, StringComparison.Ordinal))
        {
            throw new ArgumentException($"The record '{key}' is not one of the run's system '{run.SourceSystem}'.", nameof(result));
        }

        if (key.Source.Length > ExternalRecordKey.MaxSourceLength || key.Kind.Length > ExternalRecordKey.MaxKindLength || key.Id.Length > ExternalRecordKey.MaxIdLength)
        {
            throw new ArgumentException($"The key of the record '{key}' is too long to be written down.", nameof(result));
        }
    }

    private static IQuery<ImportLedgerEntry, ImportLedgerEntryIndex> BuildQuery(ISession session, ImportLedgerQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrEmpty(query.RunId);

        var rows = session.Query<ImportLedgerEntry, ImportLedgerEntryIndex>(index => index.RunId == query.RunId, collection: ImportLedgerConstants.CollectionName);

        if (!string.IsNullOrEmpty(query.SourceKind))
        {
            rows = rows.Where(index => index.SourceKind == query.SourceKind);
        }

        if (query.Outcome is { } outcome)
        {
            rows = rows.Where(index => index.Outcome == outcome);
        }

        if (!string.IsNullOrEmpty(query.ReasonCode))
        {
            rows = rows.Where(index => index.ReasonCode == query.ReasonCode);
        }

        if (query.ReasonCodes is { Count: > 0 } codes)
        {
            rows = rows.Where(index => index.ReasonCode.IsIn(codes));
        }

        if (!string.IsNullOrEmpty(query.GroupId))
        {
            rows = rows.Where(index => index.GroupId == query.GroupId);
        }

        return rows;
    }

    private async Task<Dictionary<ExternalRecordKey, ImportLedgerEntry>> ReadByKeysAsync(
        IReadOnlyCollection<ExternalRecordKey> keys,
        string scope,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<ExternalRecordKey, ImportLedgerEntry>();

        foreach (var batch in keys.Select(key => ImportLedgerEntryKey.Compute(key, scope)).Chunk(FindBatchSize))
        {
            var entries = await _session
                .Query<ImportLedgerEntry, ImportLedgerEntryIndex>(index => index.EntryKey.IsIn(batch), collection: ImportLedgerConstants.CollectionName)
                .ListAsync(cancellationToken);

            foreach (var entry in entries)
            {
                found[entry.GetKey()] = entry;
            }
        }

        return found;
    }
}
