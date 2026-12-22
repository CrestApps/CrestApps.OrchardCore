using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.YesSql.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.SourceAccess;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores returns and notices of change in YesSql. One changed by someone else since it was read is never overwritten.
/// </summary>
public sealed class AchReturnItemStore : DocumentCatalog<AchReturnItem, AchReturnItemIndex>, IAchReturnItemStore
{
    // Databases limit how many values one query takes.
    private const int QueryBatchSize = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchReturnItemStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public AchReturnItemStore(ISession session)
        : base(session)
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency => true;

    /// <inheritdoc />
    public async Task<AchReturnItem> ReloadAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (await FindByIdAsync(id, cancellationToken) is not { } known)
        {
            return null;
        }

        // The session answers with the copy it already has; forgetting it makes the next query read the database.
        Session.Detach(known, CollectionName);

        return await FindByIdAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchReturnItem>> ListAboutAsync(AchReturnItemKind kind, string traceNumber, string code, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(traceNumber);
        ArgumentException.ThrowIfNullOrEmpty(code);

        var kindName = kind.ToString();

        return (await Session.Query<AchReturnItem, AchReturnItemIndex>(index => index.TraceNumber == traceNumber && index.Code == code && index.Kind == kindName, collection: CollectionName).ListAsync(cancellationToken)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchReturnItem>> ListByTraceNumbersAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(traceNumbers);

        var found = new List<AchReturnItem>();

        foreach (var numbers in traceNumbers.Where(number => !string.IsNullOrEmpty(number)).Distinct(StringComparer.Ordinal).Chunk(QueryBatchSize))
        {
            found.AddRange(await Session.Query<AchReturnItem, AchReturnItemIndex>(index => index.TraceNumber.IsIn(numbers), collection: CollectionName).ListAsync(cancellationToken));
        }

        return found;
    }

    /// <inheritdoc />
    public async Task<bool> HasForFileAsync(string fileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileId);

        return await Session.QueryIndex<AchReturnItemIndex>(index => index.FileId == fileId, collection: CollectionName).CountAsync(cancellationToken) > 0;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListPendingIdsAsync(CancellationToken cancellationToken = default)
    {
        var pending = nameof(AchReturnItemStatus.Pending);

        return (await Session.QueryIndex<AchReturnItemIndex>(index => index.Status == pending, collection: CollectionName)
            .OrderBy(index => index.ReceivedUtc)
            .ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<(int Count, IReadOnlyList<AchReturnItem> Items)> ListPageAsync(AchReturnItemQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var items = Session.Query<AchReturnItem, AchReturnItemIndex>(collection: CollectionName);

        if (SourceAccessExpressions.Restrict<AchReturnItemIndex>(query.Access ?? SourceAccessFilter.Unrestricted) is { } restrict)
        {
            items = items.Where(restrict);
        }

        if (query.Kind is { } kind)
        {
            var kindName = kind.ToString();
            items = items.Where(index => index.Kind == kindName);
        }

        if (query.Status is { } status)
        {
            var statusName = status.ToString();
            items = items.Where(index => index.Status == statusName);
        }

        if (!string.IsNullOrEmpty(query.FileId))
        {
            var fileId = query.FileId;
            items = items.Where(index => index.FileId == fileId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var code = search.ToUpperInvariant();
            items = items.Where(index => index.Name.Contains(search) || index.TraceNumber == search || index.Code == code);
        }

        var count = await items.CountAsync(cancellationToken);
        var page = await items.OrderByDescending(index => index.ReceivedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToList());
    }
}
