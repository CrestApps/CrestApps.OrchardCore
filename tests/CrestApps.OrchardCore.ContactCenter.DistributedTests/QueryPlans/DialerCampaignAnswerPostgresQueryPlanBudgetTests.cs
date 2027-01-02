using System.Data.Common;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using Npgsql;
using YesSql;
using YesSql.Provider.PostgreSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContactCenter.DistributedTests.QueryPlans;

/// <summary>
/// The dialer asks how many calls a campaign abandoned before each automated call, over two months of answers. That
/// stays one seek of an index that holds the counts, however many answers the site has.
/// </summary>
public sealed class DialerCampaignAnswerPostgresQueryPlanBudgetTests
{
    private const int SeededAnswers = 60000;
    private const int SeededCampaigns = 200;

    [Fact]
    public async Task CampaignAnswers_AreCountedFromTheIndexAlone()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = Environment.GetEnvironmentVariable("CONTACT_CENTER_POSTGRES_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString), "CONTACT_CENTER_POSTGRES_CONNECTION must point to the PostgreSQL instance used by the Contact Center query-plan budget gate.");

        var schema = $"qa{Guid.NewGuid():N}";
        await ExecuteAsync(connectionString, $"CREATE SCHEMA \"{schema}\";", cancellationToken);

        var store = StoreFactory.Create(configuration =>
        {
            configuration.UsePostgreSql(connectionString);
            configuration.Schema = schema;
        });

        try
        {
            await store.InitializeAsync(cancellationToken);
            await store.InitializeCollectionAsync(ContactCenterStorage.CollectionName, cancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(cancellationToken);
                await new DialerCampaignAnswerIndexMigrations { SchemaBuilder = new SchemaBuilder(store.Configuration, transaction) }.CreateAsync();
                await SeedAsync(store.Configuration, transaction, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            var table = store.Configuration.TableNameConvention.GetIndexTable(typeof(DialerCampaignAnswerIndex), ContactCenterStorage.CollectionName);

            // VACUUM marks the pages as visible to all, which an index-only scan needs, as autovacuum does on a live site.
            await ExecuteAsync(connectionString, $"VACUUM ANALYZE \"{schema}\".\"{table}\";", cancellationToken);

            // Act
            var plan = await ExplainAsync(store, cancellationToken);

            await using var querySession = store.CreateSession();
            var days = await new DialerCampaignAnswerReader(querySession).GetDaysAsync("campaign-0007", new DateOnly(2026, 7, 1), cancellationToken);

            // Assert
            var rendered = string.Join(Environment.NewLine, plan);

            Assert.DoesNotContain("Seq Scan", rendered, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("IDX_DialerCampaignAnswerIndex_Day", rendered, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(SeededAnswers / SeededCampaigns, days.Sum(day => day.Answered));
            Assert.InRange(days.Count, 1, 62);
        }
        finally
        {
            store.Dispose();
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(connectionString, $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE;", cancellationToken);
        }
    }

    private static async Task SeedAsync(IConfiguration configuration, DbTransaction transaction, CancellationToken cancellationToken)
    {
        var dialect = configuration.SqlDialect;
        string Column(string name) => dialect.QuoteForColumnName(name);

        // The index table has a foreign key to the documents its rows belong to.
        var documents = dialect.QuoteForTableName(configuration.TableNameConvention.GetDocumentTable(ContactCenterStorage.CollectionName), configuration.Schema);
        var answers = dialect.QuoteForTableName(configuration.TableNameConvention.GetIndexTable(typeof(DialerCampaignAnswerIndex), ContactCenterStorage.CollectionName), configuration.Schema);

        await ExecuteAsync(
            transaction,
            $"INSERT INTO {documents} ({Column("Id")}, {Column("Type")}, {Column("Content")}, {Column("Version")}) " +
            $"SELECT series, '{typeof(InteractionEvent).FullName}', '{{}}', 1 FROM generate_series(1, {SeededAnswers}) AS series",
            cancellationToken);

        await ExecuteAsync(
            transaction,
            $"INSERT INTO {answers} ({Column("DocumentId")}, {Column("CampaignId")}, {Column("DayUtc")}, {Column("Answered")}, {Column("Abandoned")}) " +
            $"SELECT series, 'campaign-' || LPAD((series % {SeededCampaigns})::text, 4, '0'), " +
            "TIMESTAMP '2026-07-01 00:00:00' + ((series / 1000) * INTERVAL '1 day'), 1, CASE WHEN series % 50 = 0 THEN 1 ELSE 0 END " +
            $"FROM generate_series(1, {SeededAnswers}) AS series",
            cancellationToken);
    }

    private static async Task<IReadOnlyList<string>> ExplainAsync(IStore store, CancellationToken cancellationToken)
    {
        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"EXPLAIN {DialerCampaignAnswerReader.BuildSql(store.Configuration)}";
        AddParameter(command, "CampaignId", "campaign-0007");
        AddParameter(command, "FromUtc", new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Unspecified));

        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            plan.Add(reader.GetString(0));
        }

        return plan;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static async Task ExecuteAsync(DbTransaction transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
