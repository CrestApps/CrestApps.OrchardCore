using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.YesSql.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.SourceAccess;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores the entries of bank files in YesSql.
/// </summary>
public sealed class AchOriginatedEntryStore : DocumentCatalog<AchOriginatedEntry, AchOriginatedEntryIndex>, IAchOriginatedEntryStore
{
    // Databases limit how many values one query takes.
    private const int QueryBatchSize = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginatedEntryStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public AchOriginatedEntryStore(ISession session)
        : base(session)
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedEntry>> ListByTraceNumberAsync(string traceNumber, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(traceNumber);

        return (await Session.Query<AchOriginatedEntry, AchOriginatedEntryIndex>(index => index.TraceNumber == traceNumber, collection: CollectionName).ListAsync(cancellationToken)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedEntry>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileId);

        return (await Session.Query<AchOriginatedEntry, AchOriginatedEntryIndex>(index => index.FileId == fileId, collection: CollectionName)
            .OrderBy(index => index.TraceNumber)
            .ListAsync(cancellationToken)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListFileIdsAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(traceNumbers);

        var found = new HashSet<string>(StringComparer.Ordinal);

        foreach (var numbers in traceNumbers.Chunk(QueryBatchSize))
        {
            var entries = await Session.QueryIndex<AchOriginatedEntryIndex>(index => index.TraceNumber.IsIn(numbers) && index.FileId != null, collection: CollectionName)
                .ListAsync(cancellationToken);

            found.UnionWith(entries.Select(entry => entry.FileId));
        }

        return [.. found];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedEntry>> ListSentAsync(string ownerKind, IReadOnlyCollection<string> ownerIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerKind);
        ArgumentNullException.ThrowIfNull(ownerIds);

        var found = new List<AchOriginatedEntry>();

        foreach (var ids in ownerIds.Chunk(QueryBatchSize))
        {
            found.AddRange(await Session.Query<AchOriginatedEntry, AchOriginatedEntryIndex>(index => index.OwnerKind == ownerKind && index.OwnerId.IsIn(ids) && !index.IsRejected, collection: CollectionName)
                .ListAsync(cancellationToken));
        }

        return found;
    }

    /// <inheritdoc />
    public async Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(bankAccountId);

        return await Session.QueryIndex<AchOriginatedEntryIndex>(index => index.BankAccountId == bankAccountId, collection: CollectionName).CountAsync(cancellationToken) > 0;
    }

    /// <inheritdoc />
    public Task<int> CountAsync(AchEntryCountQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var profileId = query.ProfileId;
        var isDebit = query.IsDebit;
        var entries = Session.QueryIndex<AchOriginatedEntryIndex>(index => index.ProfileId == profileId && index.IsDebit == isDebit && !index.IsPrenote && !index.IsRejected && index.FileId != null, collection: CollectionName);

        if (SourceAccessExpressions.Restrict<AchOriginatedEntryIndex>(query.Access ?? SourceAccessFilter.Unrestricted) is { } restrict)
        {
            entries = entries.Where(restrict);
        }

        if (query.ExcludedFileIds is { Count: > 0 } excluded)
        {
            var fileIds = excluded.ToArray();
            entries = entries.Where(index => index.FileId.IsNotIn(fileIds));
        }

        if (query.FromUtc is { } from)
        {
            entries = entries.Where(index => index.CreatedUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            entries = entries.Where(index => index.CreatedUtc < to);
        }

        if (query.ReturnCodes is { } codes)
        {
            var values = codes.ToArray();
            entries = entries.Where(index => index.ReturnCode.IsIn(values));
        }
        else if (query.ReturnedOnly)
        {
            entries = entries.Where(index => index.ReturnCode != null);
        }

        return entries.CountAsync(cancellationToken);
    }
}
