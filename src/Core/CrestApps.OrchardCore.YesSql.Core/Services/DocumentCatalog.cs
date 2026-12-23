using System.Linq.Expressions;
using System.Reflection;
using CrestApps.Core;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.YesSql.Core.Services;

/// <summary>
/// YesSql-backed implementation of <see cref="ICatalog{T}"/> that stores catalog entries
/// as individual YesSql documents with a corresponding index.
/// </summary>
/// <typeparam name="T">The type of catalog item managed by this catalog.</typeparam>
/// <typeparam name="TIndex">The YesSql index type used to query catalog items.</typeparam>
public class DocumentCatalog<T, TIndex> : ICatalog<T>
    where T : CatalogItem
    where TIndex : CatalogItemIndex
{
    private static readonly MethodInfo _stringContains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)]);
    private static readonly string[] _nameColumns =
        typeof(INameAwareIndex).IsAssignableFrom(typeof(TIndex)) ? [nameof(INameAwareIndex.Name)]
        : typeof(IDisplayTextAwareIndex).IsAssignableFrom(typeof(TIndex)) ? [nameof(IDisplayTextAwareIndex.DisplayText)]
        : [];

    /// <summary>
    /// Gets or sets the YesSql collection name used for storing documents.
    /// </summary>
    protected string CollectionName { get; set; }

    /// <summary>
    /// Gets a value indicating whether updates use YesSql document-version concurrency checks.
    /// </summary>
    protected virtual bool CheckConcurrency => false;

    /// <summary>
    /// Gets the index columns a list's search text (<see cref="QueryContext.Name"/>) is looked for in: a record is listed
    /// when one of them contains it, sorted by the first one. By default it is the name of an
    /// <see cref="INameAwareIndex"/> or the display text of an <see cref="IDisplayTextAwareIndex"/>. A catalog whose
    /// records show something else too, such as a number, adds its column.
    /// </summary>
    protected virtual IReadOnlyList<string> SearchedColumns
        => _nameColumns;

    /// <summary>
    /// The YesSql session used for database operations.
    /// </summary>
    protected readonly ISession Session;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCatalog{T, TIndex}"/> class.
    /// </summary>
    /// <param name="session">The YesSql session for database access.</param>
    public DocumentCatalog(ISession session)
    {
        Session = session;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCatalog{T, TIndex}"/> class that stamps the created and
    /// updated dates of a record that implements <see cref="ITimestampedModel"/> every time it is saved.
    /// </summary>
    /// <param name="session">The YesSql session for database access.</param>
    /// <param name="clock">The clock the dates are read from.</param>
    protected DocumentCatalog(ISession session, IClock clock)
        : this(session)
    {
        ArgumentNullException.ThrowIfNull(clock);

        Clock = clock;
    }

    /// <summary>
    /// Gets the clock that stamps the created and updated dates of a saved record, or <see langword="null"/> when the
    /// catalog does not stamp them.
    /// </summary>
    protected IClock Clock { get; }

    internal DocumentCatalog(
        ISession session,
        string collectionName)
        : this(session)
    {
        CollectionName = collectionName;
    }

    /// <inheritdoc />
    public async ValueTask<bool> DeleteAsync(T entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await DeletingAsync(entry);

        Session.Delete(entry, CollectionName);

        return true;
    }

    /// <inheritdoc />
    public async ValueTask<T> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var item = await Session.Query<T, TIndex>(x => x.ItemId == id, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return await LoadedAsync(item);
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyCollection<T>> GetAsync(IEnumerable<string> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var items = await Session.Query<T, TIndex>(x => x.ItemId.IsIn(ids), collection: CollectionName).ListAsync(cancellationToken);

        return await LoadedAsync(items);
    }

    /// <inheritdoc />
    public async ValueTask<PageResult<T>> PageAsync<TQuery>(
        int page,
        int pageSize,
        TQuery context,
        CancellationToken cancellationToken = default)
        where TQuery : QueryContext
    {
        IQuery<T> query = Session.Query<T, TIndex>(collection: CollectionName);

        if (context is not null)
        {
            if (!string.IsNullOrEmpty(context.Name))
            {
                // A text can't seek. Grouped by document, the database reads the matches and sorts them; without the
                // grouping the index declarations allow, it could walk an index of the order looking for the few rows
                // that contain the text, all of it when none does.
                query = query.NoIndexOptimizations();

                if (SearchedColumns is { Count: > 0 } columns)
                {
                    query = FilterByText(query, columns, context.Name, context.Sorted);
                }
            }

            if (!string.IsNullOrEmpty(context.Source) && typeof(ISourceAwareIndex).IsAssignableFrom(typeof(TIndex)))
            {
                var index = Expression.Parameter(typeof(TIndex), "index");

                query = query.With(Expression.Lambda<Func<TIndex, bool>>(
                    Expression.Equal(IndexProperty(index, nameof(ISourceAwareIndex.Source)), Expression.Constant(context.Source)),
                    index));
            }

            await PagingAsync(query, context);
        }

        var skip = (page - 1) * pageSize;

        return new PageResult<T>
        {
            Count = await query.CountAsync(cancellationToken),
            Entries = await LoadedAsync(await query.Skip(skip).Take(pageSize).ListAsync(cancellationToken))
        };
    }

    // The condition is written against the catalog's own index type, because YesSql reads the table to query from the
    // type of the lambda's parameter: a lambda over an interface, such as INameAwareIndex, looks for a table that does
    // not exist.
    private static IQuery<T> FilterByText(IQuery<T> query, IReadOnlyList<string> columns, string text, bool sorted)
    {
        var index = Expression.Parameter(typeof(TIndex), "index");
        var contains = columns
            .Select(column => (Expression)Expression.Call(IndexProperty(index, column), _stringContains, Expression.Constant(text)))
            .Aggregate(Expression.OrElse);

        var filtered = query.With(Expression.Lambda<Func<TIndex, bool>>(contains, index));

        return sorted
            ? filtered.OrderBy(Expression.Lambda<Func<TIndex, object>>(IndexProperty(index, columns[0]), index))
            : filtered;
    }

    private static MemberExpression IndexProperty(ParameterExpression index, string name)
    {
        var property = typeof(TIndex).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"The index '{typeof(TIndex).FullName}' has no public '{name}' property to search.");

        return Expression.Property(index, property);
    }

    /// <summary>
    /// Returns a page of the records whose name contains <paramref name="search"/> (every record when it is blank),
    /// ordered by name, and how many there are in all. For a catalog that lists its records by a name in its index.
    /// </summary>
    /// <param name="name">The index column that holds the record's name.</param>
    /// <param name="search">The text the name must contain, or <see langword="null"/> for every record.</param>
    /// <param name="skip">How many records to skip.</param>
    /// <param name="take">How many records to return.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>How many records match, and the page of them.</returns>
    protected async Task<(int Count, IReadOnlyList<T> Items)> PageByNameAsync(
        Expression<Func<TIndex, string>> name,
        string search,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        var query = Session.Query<T, TIndex>(collection: CollectionName);

        if (!string.IsNullOrWhiteSpace(search))
        {
            // Grouped by document, as in PageAsync: a text can't seek, so the database reads the matches and sorts them
            // instead of walking an index of the name looking for the few rows that contain the text.
            query = query.NoIndexOptimizations().With(Expression.Lambda<Func<TIndex, bool>>(
                Expression.Call(name.Body, _stringContains, Expression.Constant(search.Trim())),
                name.Parameters));
        }

        var count = await query.CountAsync(cancellationToken);
        var page = await query.OrderBy(OrderKey(name)).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, await LoadedAsync(page));
    }

    /// <summary>
    /// Returns every record, ordered by name, such as for a list to choose one from.
    /// </summary>
    /// <param name="name">The index column that holds the record's name.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The records, by name.</returns>
    protected async Task<IReadOnlyList<T>> ListByNameAsync(Expression<Func<TIndex, string>> name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        return await LoadedAsync(await Session.Query<T, TIndex>(collection: CollectionName).OrderBy(OrderKey(name)).ListAsync(cancellationToken));
    }

    protected virtual ValueTask PagingAsync<TQuery>(IQuery<T> query, TQuery context)
        where TQuery : QueryContext
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyCollection<T>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await Session.Query<T, TIndex>(collection: CollectionName).ListAsync(cancellationToken);

        return await LoadedAsync(items);
    }

    /// <inheritdoc />
    public async ValueTask CreateAsync(T record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (string.IsNullOrEmpty(record.ItemId))
        {
            record.ItemId = UniqueId.GenerateId();
        }

        Stamp(record);

        await SavingAsync(record);

        await Session.SaveAsync(record, false, CollectionName, cancellationToken);

        await CreatedAsync(record, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask UpdateAsync(T record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (string.IsNullOrEmpty(record.ItemId))
        {
            record.ItemId = UniqueId.GenerateId();
        }

        Stamp(record);

        await SavingAsync(record);

        await Session.SaveAsync(
            record,
            checkConcurrency: CheckConcurrency,
            collection: CollectionName,
            cancellationToken: cancellationToken);
    }

    private void Stamp(T record)
    {
        if (Clock is null || record is not ITimestampedModel timestamped)
        {
            return;
        }

        var now = Clock.UtcNow;

        if (timestamped.CreatedUtc == default)
        {
            timestamped.CreatedUtc = now;
        }

        timestamped.UpdatedUtc = now;
    }

    private static Expression<Func<TIndex, object>> OrderKey(Expression<Func<TIndex, string>> name)
        => Expression.Lambda<Func<TIndex, object>>(name.Body, name.Parameters);

    protected virtual ValueTask DeletingAsync(T model)
    {
        return ValueTask.CompletedTask;
    }

    protected virtual ValueTask SavingAsync(T record)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Called after <see cref="CreateAsync(T, CancellationToken)"/> adds a new record to the session, so a derived
    /// catalog can raise its own created event. The record is committed with the session.
    /// </summary>
    /// <param name="record">The record that was created.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when the created event has run.</returns>
    protected virtual ValueTask CreatedAsync(T record, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Called for every record materialized from storage before it is returned to a caller. Derived catalogs
    /// override this to reconcile a persisted document with the shape the running code expects, so a document
    /// written by an earlier release is never handed to a caller in its stored shape.
    /// </summary>
    /// <param name="record">The record read from storage.</param>
    /// <returns>A task that completes when the record has been reconciled.</returns>
    protected virtual ValueTask LoadingAsync(T record)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Applies <see cref="LoadingAsync(T)"/> to a record read from storage.
    /// </summary>
    /// <param name="record">The record read from storage, which may be <see langword="null"/>.</param>
    /// <returns>The same record, after reconciliation.</returns>
    protected async ValueTask<T> LoadedAsync(T record)
    {
        if (record is null)
        {
            return null;
        }

        await LoadingAsync(record);

        return record;
    }

    /// <summary>
    /// Applies <see cref="LoadingAsync(T)"/> to every record in a sequence read from storage.
    /// </summary>
    /// <param name="records">The records read from storage.</param>
    /// <returns>The records, as an array, after reconciliation.</returns>
    protected async ValueTask<T[]> LoadedAsync(IEnumerable<T> records)
    {
        var materialized = records as T[] ?? records.ToArray();

        foreach (var record in materialized)
        {
            if (record is null)
            {
                continue;
            }

            await LoadingAsync(record);
        }

        return materialized;
    }
}
