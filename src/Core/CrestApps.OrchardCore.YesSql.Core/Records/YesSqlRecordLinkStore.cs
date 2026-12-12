using CrestApps.Core;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

/// <summary>
/// The default <see cref="IRecordLinkStore"/>: links are documents of the <see cref="RecordLinkConstants.CollectionName"/>
/// collection, written with the caller's session. Rows are found by record id and checked again in memory, where
/// record kinds and link kinds compare without case.
/// </summary>
public sealed class YesSqlRecordLinkStore : IRecordLinkStore
{
    private const string Collection = RecordLinkConstants.CollectionName;

    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly RecordLinkOptions _options;
    private readonly List<RecordLink> _added = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="YesSqlRecordLinkStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The registered link kinds, for their inverses.</param>
    public YesSqlRecordLinkStore(ISession session, IClock clock, IOptions<RecordLinkOptions> options)
    {
        _session = session;
        _clock = clock;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public async Task<RecordLink> FindAsync(RecordRef from, RecordRef to, string kind, CancellationToken cancellationToken = default)
    {
        if (from.IsEmpty || to.IsEmpty || string.IsNullOrWhiteSpace(kind))
        {
            return null;
        }

        kind = kind.Trim();
        var inverse = _options.InverseOf(kind);

        if (_added.FirstOrDefault(link => link.Joins(from, to, kind, inverse)) is { } pending)
        {
            return pending;
        }

        var (fromId, toId) = (from.Id, to.Id);
        var rows = await _session.Query<RecordLink, RecordLinkIndex>(
                index => (index.FromId == fromId && index.ToId == toId) || (index.FromId == toId && index.ToId == fromId),
                collection: Collection)
            .ListAsync(cancellationToken);

        return rows.FirstOrDefault(link => link.Joins(from, to, kind, inverse));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordLink>> ListAsync(RecordRef record, CancellationToken cancellationToken = default)
    {
        if (record.IsEmpty)
        {
            return [];
        }

        var id = record.Id;
        var rows = await _session.Query<RecordLink, RecordLinkIndex>(index => index.FromId == id || index.ToId == id, collection: Collection)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .ListAsync(cancellationToken);

        return [.. rows
            .Concat(_added.Where(link => !rows.Contains(link)))
            .Where(link => RecordLink.Same(link.From, record) || RecordLink.Same(link.To, record))
            .DistinctBy(link => link.ItemId, StringComparer.Ordinal)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordLink>> ListToAsync(string toKind, string toId, string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(toKind);
        ArgumentException.ThrowIfNullOrEmpty(kind);

        var query = string.IsNullOrEmpty(toId)
            ? _session.Query<RecordLink, RecordLinkIndex>(index => index.Kind == kind && index.ToKind == toKind, collection: Collection)
            : _session.Query<RecordLink, RecordLinkIndex>(index => index.ToId == toId && index.ToKind == toKind && index.Kind == kind, collection: Collection);

        return [.. await query.ListAsync(cancellationToken)];
    }

    /// <inheritdoc/>
    public async Task<(RecordLink Link, bool Created)> AddAsync(RecordLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        if (link.From.IsEmpty || link.To.IsEmpty || string.IsNullOrWhiteSpace(link.Kind))
        {
            throw new ArgumentException("A record link needs both records and a kind.", nameof(link));
        }

        link.Kind = link.Kind.Trim();

        if (await FindAsync(link.From, link.To, link.Kind, cancellationToken) is { } existing)
        {
            return (existing, false);
        }

        if (string.IsNullOrEmpty(link.ItemId))
        {
            link.ItemId = UniqueId.GenerateId();
        }

        if (link.CreatedUtc == default)
        {
            link.CreatedUtc = _clock.UtcNow;
        }

        await _session.SaveAsync(link, checkConcurrency: false, collection: Collection, cancellationToken: cancellationToken);
        _added.Add(link);

        return (link, true);
    }

    /// <inheritdoc/>
    public Task RemoveAsync(RecordLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        _added.Remove(link);
        _session.Delete(link, Collection);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordLink>> ListPageAsync(int skip, int take, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        return [.. await _session.Query<RecordLink, RecordLinkIndex>(collection: Collection)
            .OrderBy(index => index.Id)
            .Skip(Math.Max(0, skip))
            .Take(take)
            .ListAsync(cancellationToken)];
    }
}
