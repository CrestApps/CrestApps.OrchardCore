using CrestApps.OrchardCore.YesSql.Core.Services;
using Dapper;
using YesSql;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Keeps the archive in a collection of its own.
/// </summary>
public sealed class MoodleArchiveStore : DocumentCatalog<MoodleArchiveItem, MoodleArchiveItemIndex>, IMoodleArchiveStore
{
    private readonly IStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="store">The YesSql store.</param>
    public MoodleArchiveStore(ISession session, IStore store)
        : base(session)
    {
        CollectionName = MoodleConstants.ArchiveCollectionName;
        _store = store;
    }

    /// <inheritdoc/>
    public async Task<(int Count, IReadOnlyList<MoodleArchiveItem> Items)> PageAsync(MoodleArchiveQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.CourseIds is { Count: 0 })
        {
            return (0, []);
        }

        var count = await Build(query).CountAsync(cancellationToken);
        var items = await Build(query)
            .OrderByDescending(index => index.WrittenUtc)
            .ThenByDescending(index => index.ItemId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, [.. items]);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<(string CourseId, string Kind)>> GetCoursesAsync(CancellationToken cancellationToken = default)
    {
        // The statement runs on the session's own transaction, so it has to see what the session has not written yet.
        await Session.FlushAsync(cancellationToken);
        var transaction = await Session.BeginTransactionAsync(cancellationToken);
        var rows = await transaction.Connection.QueryAsync<CourseKind>(new CommandDefinition(BuildCoursesSql(), transaction: transaction, cancellationToken: cancellationToken));

        return [.. rows.Select(row => (row.CourseId, row.Kind))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MoodleArchiveItem>> FindByAuthorAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. await Session.Query<MoodleArchiveItem, MoodleArchiveAuthorIndex>(index => index.UserId == userId, collection: CollectionName).ListAsync(cancellationToken)];

    private IQuery<MoodleArchiveItem, MoodleArchiveItemIndex> Build(MoodleArchiveQuery query)
    {
        var items = Session.Query<MoodleArchiveItem>(collection: CollectionName);
        var text = query.Text?.Trim().ToLowerInvariant();

        if (!string.IsNullOrEmpty(text))
        {
            // A search inside texts can't seek, so it goes without the grouping (see AGENTS.md, YesSql index declarations).
            items = items.NoIndexOptimizations();
        }

        var matches = items.With<MoodleArchiveItemIndex>();

        if (query.CourseIds is not null)
        {
            var courseIds = query.CourseIds.ToArray();

            matches = matches.Where(index => index.CourseId.IsIn(courseIds));
        }

        if (!string.IsNullOrEmpty(query.CourseId))
        {
            matches = matches.Where(index => index.CourseId == query.CourseId);
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            matches = matches.Where(index => index.Kind == query.Kind);
        }

        return string.IsNullOrEmpty(text) ? matches : matches.Where(index => index.SearchText.Contains(text));
    }

    private string BuildCoursesSql()
    {
        var configuration = _store.Configuration;
        var dialect = configuration.SqlDialect;
        var columns = $"{dialect.QuoteForColumnName(nameof(MoodleArchiveItemIndex.CourseId))}, {dialect.QuoteForColumnName(nameof(MoodleArchiveItemIndex.Kind))}";
        var builder = new SqlBuilder(configuration.TablePrefix, dialect);

        builder.Select();
        builder.Selector(columns);
        builder.Table(configuration.TableNameConvention.GetIndexTable(typeof(MoodleArchiveItemIndex), MoodleConstants.ArchiveCollectionName), alias: null, configuration.Schema);
        builder.GroupBy(columns);

        return builder.ToSqlString();
    }

    private sealed record CourseKind
    {
        public string CourseId { get; init; }

        public string Kind { get; init; }
    }
}
