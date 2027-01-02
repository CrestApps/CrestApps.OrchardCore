using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Dapper;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Counts a campaign's answered and abandoned calls from <see cref="DialerCampaignAnswerIndex"/>, one row per day.
/// </summary>
public sealed class DialerCampaignAnswerReader : IDialerCampaignAnswerReader
{
    private readonly ISession _session;

    // One pacing cycle judges many calls of the same campaign, in one scope.
    private readonly Dictionary<(string CampaignId, DateOnly From), IReadOnlyCollection<AbandonmentDay>> _cache = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DialerCampaignAnswerReader"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public DialerCampaignAnswerReader(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<AbandonmentDay>> GetDaysAsync(string campaignId, DateOnly from, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(campaignId);

        if (_cache.TryGetValue((campaignId, from), out var cached))
        {
            return cached;
        }

        var parameters = new DynamicParameters();
        parameters.Add("CampaignId", campaignId);
        parameters.Add("FromUtc", from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        // The statement runs on the session's own transaction, so it first has to see what this unit of work wrote.
        await _session.FlushAsync(cancellationToken);
        var transaction = await _session.BeginTransactionAsync(cancellationToken);

        var rows = await transaction.Connection.QueryAsync<Row>(
            new CommandDefinition(
                BuildSql(_session.Store.Configuration),
                parameters,
                transaction,
                cancellationToken: cancellationToken));

        var days = rows
            .Select(row => new AbandonmentDay
            {
                Day = DateOnly.FromDateTime(InteractionEventDialerPacingStatisticsProvider.ReadUtc(row.DayUtc) ?? default),
                Answered = row.Answered,
                Abandoned = row.Abandoned,
            })
            .OrderBy(day => day.Day)
            .ToArray();

        _cache[(campaignId, from)] = days;

        return days;
    }

    internal static string BuildSql(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var dialect = configuration.SqlDialect;
        var table = dialect.QuoteForTableName(
            configuration.TablePrefix + configuration.TableNameConvention.GetIndexTable(typeof(DialerCampaignAnswerIndex), ContactCenterStorage.CollectionName),
            configuration.Schema);

        string Column(string name) => dialect.QuoteForColumnName(name);

        var day = Column(nameof(DialerCampaignAnswerIndex.DayUtc));
        var answered = Column(nameof(DialerCampaignAnswerIndex.Answered));
        var abandoned = Column(nameof(DialerCampaignAnswerIndex.Abandoned));

        return $"SELECT {day} AS {Column(nameof(Row.DayUtc))}, SUM({answered}) AS {Column(nameof(Row.Answered))}, SUM({abandoned}) AS {Column(nameof(Row.Abandoned))} " +
            $"FROM {table} WHERE {Column(nameof(DialerCampaignAnswerIndex.CampaignId))} = @CampaignId AND {day} >= @FromUtc GROUP BY {day}";
    }

    private sealed class Row
    {
        public object DayUtc { get; set; }

        public int Answered { get; set; }

        public int Abandoned { get; set; }
    }
}
