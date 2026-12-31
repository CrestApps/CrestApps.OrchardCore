using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Reports.Designer.DataSources;

/// <summary>
/// A data set whose rows come from the documents of one record type, read through a YesSql map index a page at a time,
/// newest first. Only a principal that holds every permission the data set asks for may read it. The date range the
/// conditions put on the data set's date column, the keys of a join, and the values a viewer's filter allows for the
/// declared columns are pushed down to the index; the consumer filters every row again.
/// </summary>
/// <remarks>
/// A document can give one row, such as an order, or several, such as the lines of an order: <see cref="GetRows"/>
/// turns each document read into the rows of the data set. A data set whose rows are the documents themselves derives
/// from <see cref="IndexedReportDataSet{TRecord, TIndex}"/>.
/// </remarks>
/// <typeparam name="TDocument">The type of the documents read.</typeparam>
/// <typeparam name="TIndex">The index the documents are read through.</typeparam>
/// <typeparam name="TRow">The type of the rows of the data set.</typeparam>
public abstract class IndexedReportDataSet<TDocument, TIndex, TRow> : RecordDataSet<TRow>, IAggregateRecordDataSet
    where TDocument : class
    where TIndex : MapIndex
    where TRow : class
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> _restrictsRows = new();

    // Bounds are widened by this much before they reach the store, so a date the store keeps with less precision
    // than the record never falls outside a bound the record itself is inside. The consumer filters every row again.
    private static readonly TimeSpan _boundSlack = TimeSpan.FromSeconds(1);

    // YesSql's IN operator, found from a sample expression so it can be applied to any key column.
    private static readonly MethodInfo _isIn = ((MethodCallExpression)((Expression<Func<string, bool>>)(value => value.IsIn(Array.Empty<string>()))).Body).Method;

    private readonly IAuthorizationService _authorizationService;
    private readonly Permission[] _permissions;
    private IReadOnlyDictionary<string, string> _aggregateColumns;

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexedReportDataSet{TDocument, TIndex, TRow}"/> class.
    /// </summary>
    /// <param name="descriptor">The data set's descriptor.</param>
    /// <param name="session">The YesSql session the documents are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="collection">The collection the documents are stored in, or <see langword="null"/>.</param>
    /// <param name="permissions">The permissions a principal needs to read the data set.</param>
    protected IndexedReportDataSet(
        DataSetDescriptor descriptor,
        ISession session,
        IAuthorizationService authorizationService,
        string collection,
        params Permission[] permissions)
        : base(descriptor)
    {
        Session = session;
        Collection = collection;
        _authorizationService = authorizationService;
        _permissions = permissions ?? [];
    }

    /// <summary>
    /// Gets the YesSql session the documents are read from.
    /// </summary>
    protected ISession Session { get; }

    /// <summary>
    /// Gets the collection the documents are stored in, or <see langword="null"/>.
    /// </summary>
    protected string Collection { get; }

    /// <summary>
    /// Gets the date field whose range is pushed down to the store, and the index column that holds the same value;
    /// <see langword="null"/> when the data set has none. Documents are then read newest first by that column, and
    /// otherwise newest first by their index rows.
    /// </summary>
    protected virtual (string Field, Expression<Func<TIndex, DateTime>> Column)? DateColumn => null;

    /// <summary>
    /// Gets the text columns of the index a join can narrow the read on, by field name. Each column must hold exactly
    /// the value of its field, for every row a document gives.
    /// </summary>
    protected virtual IReadOnlyDictionary<string, Expression<Func<TIndex, string>>> KeyColumns
        => new Dictionary<string, Expression<Func<TIndex, string>>>(StringComparer.Ordinal);

    /// <summary>
    /// Gets a value indicating whether the data set can group and aggregate itself in the database. By default, only a
    /// data set whose rows are its documents can, since the index holds one row per document. A data set that restricts
    /// which documents a principal reads (<see cref="RestrictAsync"/>) never does, whatever this returns, since the
    /// grouping statement reads the whole index: its rows are read, restricted, and grouped afterwards.
    /// </summary>
    protected virtual bool CanAggregate => typeof(TRow) == typeof(TDocument);

    /// <inheritdoc/>
    public Task<IReadOnlyList<object[]>> AggregateAsync(DataAggregateQuery query, CancellationToken cancellationToken = default)
    {
        if (!CanAggregate || RestrictsRows)
        {
            return Task.FromResult<IReadOnlyList<object[]>>(null);
        }

        _aggregateColumns ??= GetAggregateColumns();

        return ReportIndexAggregator.AggregateAsync<TIndex>(Session, Collection, query, _aggregateColumns, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
    {
        if (context?.User is null)
        {
            return false;
        }

        foreach (var permission in _permissions)
        {
            if (!await _authorizationService.AuthorizeAsync(context.User, permission))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finishes describing the data set once its constructor added its fields: its date field and the fields a join can
    /// narrow the read on.
    /// </summary>
    protected void CompleteDescription()
    {
        Descriptor.DefaultDateField = DateColumn?.Field;
        Fields.MarkKeyFilterable(KeyColumns.Keys);
    }

    /// <summary>
    /// Gets the rows a document gives.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The rows.</returns>
    protected abstract IEnumerable<TRow> GetRows(TDocument document);

    /// <summary>
    /// Maps the fields the index copies from the document unchanged to their index column, so they can be grouped,
    /// aggregated, and filtered there. The default maps each field to the index column of the same name; a data set
    /// whose index changes a value it copies, such as an email address kept in upper case, leaves that field out.
    /// </summary>
    /// <returns>The index column of each field, by field name.</returns>
    protected virtual IReadOnlyDictionary<string, string> GetAggregateColumns()
    {
        return ReportIndexAggregator.MapByName<TIndex>(Fields.Select(field => field.Name));
    }

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<TRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var restrict = await RestrictAsync(query.Context, cancellationToken);

        if (RowsDependOnReader)
        {
            // The rows depend on the reader, so a stored result of this read belongs to this reader only.
            ReportRowScope.MarkRestricted(query.Context);
        }
        else if (RestrictsRows)
        {
            ReportRowScope.MarkNarrowed(query.Context);
        }

        if (restrict is null)
        {
            yield break;
        }

        var keyFilters = new List<(Expression<Func<TIndex, string>> Column, string[] Values)>();

        // Only the keys of a join are matched exactly. A viewer's filter on a key field is left to the consumer, which
        // compares text without regard to case, as an exact match in the database could drop a row it keeps.
        var joinKeys = query.Conditions?.Where(condition => condition is { IsJoinKey: true }).ToArray() ?? [];

        foreach (var (field, column) in KeyColumns)
        {
            if (DataConditions.Keys(joinKeys, field) is not { } keys)
            {
                continue;
            }

            if (keys.Count == 0)
            {
                yield break;
            }

            keyFilters.Add((column, keys.Select(key => key?.ToString()).ToArray()));
        }

        var columns = new ReportIndexConditions<TIndex>(query.Conditions);

        DescribeColumns(columns);

        if (columns.MatchesNothing)
        {
            yield break;
        }

        var dateColumn = DateColumn;
        var (from, to) = dateColumn is { } dated
            ? DataConditions.DateRange(query.Conditions, dated.Field)
            : (null, null);

        IQueryIndex<TIndex> Filter(IQueryIndex<TIndex> rows)
        {
            rows = columns.Apply(restrict(rows));

            foreach (var (column, values) in keyFilters)
            {
                rows = rows.Where(In(column, values));
            }

            if (dateColumn is { } date)
            {
                if (from.HasValue)
                {
                    rows = rows.Where(Compare(date.Column, ExpressionType.GreaterThanOrEqual, Earlier(from.Value)));
                }

                if (to.HasValue)
                {
                    rows = rows.Where(Compare(date.Column, ExpressionType.LessThanOrEqual, Later(to.Value)));
                }
            }

            return rows;
        }

        await foreach (var document in ReportIndexPages.ReadAsync<TDocument, TIndex>(
            Session,
            Filter,
            dateColumn?.Column,
            Collection,
            cancellationToken))
        {
            foreach (var row in GetRows(document))
            {
                yield return row;
            }
        }
    }

    /// <summary>
    /// Declares the text and enumeration columns of the index that hold the values of fields, so a viewer's filter
    /// that limits such a field to a list of values, such as a status filter, narrows the read itself. Declare only a
    /// column that holds exactly the value of its field for every row a document gives. The default declares none.
    /// </summary>
    /// <param name="columns">The columns to declare the fields on.</param>
    protected virtual void DescribeColumns(ReportIndexConditions<TIndex> columns)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the data set narrows the documents it reads, which it does when it overrides
    /// <see cref="RestrictAsync"/>. The database can't group its rows then, whoever reads them.
    /// </summary>
    protected bool RestrictsRows => _restrictsRows.GetOrAdd(GetType(), static type => ReportRowScope.Overrides(type, nameof(RestrictAsync)));

    /// <summary>
    /// Gets a value indicating whether two readers who may both read the data set can get different rows, or different
    /// values in them. By default, a data set that overrides <see cref="RestrictAsync"/> says so, and a scheduled report
    /// view then keeps a stored result of it for its owner only. Return <see langword="false"/> only when the override
    /// never looks at who reads: it leaves out what is no row for anybody, such as a draft, or loads names for the rows.
    /// </summary>
    /// <remarks>
    /// Everybody who may read the data set gets the stored rows then, so a data set that returns <see langword="false"/>
    /// and still looks at its reader hands the rows of one reader to another. It never lets anyone read the data set who
    /// may not (<see cref="CanReadAsync"/>), and it doesn't let the database group the rows (<see cref="CanAggregate"/>).
    /// A view that also reads content items, users or another view stays its owner's (<see cref="ReportRowScope.MarkNarrowed"/>).
    /// </remarks>
    protected virtual bool RowsDependOnReader => RestrictsRows;

    /// <summary>
    /// Decides which documents the principal may read, when the data set's permissions alone do not decide it. The
    /// default reads every document. A data set that overrides it is treated as returning rows that depend on the
    /// reader (<see cref="RowsDependOnReader"/>): a scheduled report view keeps a stored result of it for its owner only.
    /// </summary>
    /// <param name="context">The context of the run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A function that narrows the index rows read to those of the documents the principal may read, or
    /// <see langword="null"/> when it may read no document.</returns>
    protected virtual Task<Func<IQueryIndex<TIndex>, IQueryIndex<TIndex>>> RestrictAsync(
        DataSourceContext context,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Func<IQueryIndex<TIndex>, IQueryIndex<TIndex>>>(rows => rows);
    }

    private static DateTime Earlier(DateTime value)
    {
        return value.Ticks > _boundSlack.Ticks ? value - _boundSlack : DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
    }

    private static DateTime Later(DateTime value)
    {
        return DateTime.MaxValue.Ticks - value.Ticks > _boundSlack.Ticks ? value + _boundSlack : DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
    }

    private static Expression<Func<TIndex, bool>> Compare(Expression<Func<TIndex, DateTime>> column, ExpressionType comparison, DateTime value)
    {
        return Expression.Lambda<Func<TIndex, bool>>(
            Expression.MakeBinary(comparison, column.Body, Expression.Constant(value, typeof(DateTime))),
            column.Parameters);
    }

    private static Expression<Func<TIndex, bool>> In(Expression<Func<TIndex, string>> column, string[] values)
    {
        return Expression.Lambda<Func<TIndex, bool>>(
            Expression.Call(_isIn, column.Body, Expression.Constant(values, _isIn.GetParameters()[1].ParameterType)),
            column.Parameters);
    }
}

/// <summary>
/// A data set with one row per document of one record type, read through a YesSql map index a page at a time, newest
/// first. See <see cref="IndexedReportDataSet{TDocument, TIndex, TRow}"/>.
/// </summary>
/// <typeparam name="TRecord">The type of the records.</typeparam>
/// <typeparam name="TIndex">The index the records are read through.</typeparam>
public abstract class IndexedReportDataSet<TRecord, TIndex> : IndexedReportDataSet<TRecord, TIndex, TRecord>
    where TRecord : class
    where TIndex : MapIndex
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IndexedReportDataSet{TRecord, TIndex}"/> class.
    /// </summary>
    /// <param name="descriptor">The data set's descriptor.</param>
    /// <param name="session">The YesSql session the records are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="collection">The collection the records are stored in, or <see langword="null"/>.</param>
    /// <param name="permissions">The permissions a principal needs to read the data set.</param>
    protected IndexedReportDataSet(
        DataSetDescriptor descriptor,
        ISession session,
        IAuthorizationService authorizationService,
        string collection,
        params Permission[] permissions)
        : base(descriptor, session, authorizationService, collection, permissions)
    {
    }

    /// <inheritdoc/>
    protected sealed override IEnumerable<TRecord> GetRows(TRecord document)
    {
        yield return document;
    }
}
