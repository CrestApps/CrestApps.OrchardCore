using System.Globalization;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using Dapper;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Counts the people who learned something since a moment, each once however many courses they take.
/// </summary>
public sealed class ActiveLearnerCounter
{
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveLearnerCounter"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public ActiveLearnerCounter(ISession session)
    {
        _session = session;
    }

    /// <summary>
    /// Counts the people with an activity since a moment.
    /// </summary>
    /// <param name="sinceUtc">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<long> CountSinceAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        var configuration = _session.Store.Configuration;
        var dialect = configuration.SqlDialect;
        var builder = new SqlBuilder(configuration.TablePrefix, dialect);
        builder.Select();
        builder.Selector($"COUNT(DISTINCT {dialect.QuoteForColumnName(nameof(EnrollmentIndex.UserId))})");
        builder.Table(configuration.TableNameConvention.GetIndexTable(typeof(EnrollmentIndex), LearningConstants.CollectionName), null, configuration.Schema);
        builder.WhereAnd($"{dialect.QuoteForColumnName(nameof(EnrollmentIndex.LastActivityUtc))} >= @SinceUtc");

        // The statement runs in the session's own transaction, so it first has to see what this unit of work wrote.
        await _session.FlushAsync(cancellationToken);
        var transaction = await _session.BeginTransactionAsync(cancellationToken);
        var count = await transaction.Connection.ExecuteScalarAsync(new CommandDefinition(builder.ToSqlString(), new { SinceUtc = sinceUtc }, transaction, cancellationToken: cancellationToken));

        return Convert.ToInt64(count, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether a person had an activity since a moment.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="sinceUtc">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> WasActiveSinceAsync(string userId, DateTime sinceUtc, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(userId) &&
            await _session.QueryIndex<EnrollmentIndex>(index => index.UserId == userId && index.LastActivityUtc >= sinceUtc, LearningConstants.CollectionName).CountAsync(cancellationToken) > 0;
}
