using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Modules.ContactCenter;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The record link queries on a real tenant, whose table the Resources module's migration made: each finds the links of
/// a record from both ends and none of another record, and, on SQLite, seeks an index by the record's id instead of
/// reading every link of the site.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class RecordLinkQueriesTests
{
    private const string ResourcesFeature = "CrestApps.OrchardCore.Resources";

    private static readonly RecordRef _ticket = new("Ticket", "shared-id");
    private static readonly RecordRef _problem = new("Ticket", "t-problem");
    private static readonly RecordRef _asset = new("Asset", "a-router");

    // Another kind of record with the ticket's id.
    private static readonly RecordRef _order = new("Order", "shared-id");

    private readonly ProfessionalServicesTestHost _host;

    public RecordLinkQueriesTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Queries_ReturnTheLinksOfTheRecord_FromBothEnds()
    {
        // Arrange
        var tenant = await CreateTenantAsync();

        // Act
        var (found, reversed, otherKind, ofTicket, ofAsset, ofOrder, toProblem, problems) = await _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<IRecordLinkStore>();
            var inverse = services.GetRequiredService<IOptions<RecordLinkOptions>>().Value.InverseOf("AffectsAsset");
            var token = TestContext.Current.CancellationToken;

            return (
                await store.FindAsync(_ticket, _asset, "AffectsAsset", token),
                await store.FindAsync(_asset, _ticket, inverse, token),
                await store.FindAsync(_order, _asset, "AffectsAsset", token),
                await store.ListAsync(_ticket, token),
                await store.ListAsync(_asset, token),
                await store.ListAsync(_order, token),
                await store.ListToAsync("Ticket", _problem.Id, "Problem", token),
                await store.ListToAsync("Ticket", null, "Problem", token));
        });

        // Assert
        Assert.Equal("l-asset", found?.ItemId);
        Assert.Equal("l-asset", reversed?.ItemId);
        Assert.Null(otherKind);
        Assert.Equal(["l-asset", "l-problem"], ofTicket.Select(link => link.ItemId));
        Assert.Equal(["l-asset", "l-order"], ofAsset.Select(link => link.ItemId));
        Assert.Equal(["l-order"], ofOrder.Select(link => link.ItemId));
        Assert.Equal(["l-problem"], toProblem.Select(link => link.ItemId));
        Assert.Equal(["l-other", "l-problem"], problems.Select(link => link.ItemId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Queries_SeekAnIndexByRecordId()
    {
        if (TestDatabase.IsSqlServer)
        {
            Assert.Skip("Reads SQLite's query plans.");
        }

        // Arrange
        var tenant = await CreateTenantAsync();

        // Act
        var find = await PlanAsync(tenant, store => store.FindAsync(_ticket, _asset, "AffectsAsset", TestContext.Current.CancellationToken));
        var list = await PlanAsync(tenant, store => store.ListAsync(_ticket, TestContext.Current.CancellationToken));
        var listTo = await PlanAsync(tenant, store => store.ListToAsync("Ticket", _problem.Id, "Problem", TestContext.Current.CancellationToken));

        // Assert: from either end, by id first. A pair is looked up through either index, whichever SQLite picks.
        AssertSeeks(find);
        AssertSeeks(list, "IDX_RecordLinkIndex_From (FromId=?", "IDX_RecordLinkIndex_To (ToId=?");
        AssertSeeks(listTo, "IDX_RecordLinkIndex_To (ToId=?");
    }

    // Every read of the links seeks an index by a record's id, and the plan has each seek named. The only scan allowed is
    // of YesSql's subquery (IndexQuery), which holds the rows already found.
    private static void AssertSeeks(string plan, params string[] seeks)
    {
        var lines = plan.Split(Environment.NewLine);
        var reads = lines.Where(line => line.Contains($"SEARCH {nameof(RecordLinkIndex)}", StringComparison.Ordinal)).ToArray();

        Assert.All(lines.Where(line => line.Contains("SCAN", StringComparison.Ordinal)), scan => Assert.Equal("SCAN IndexQuery", scan));
        Assert.NotEmpty(reads);
        Assert.All(reads, read => Assert.Matches(@"\((From|To)Id=\?", read));
        Assert.All(seeks, seek => Assert.Contains(seek, plan, StringComparison.Ordinal));
    }

    private async Task<TestTenant> CreateTenantAsync()
    {
        var tenant = await _host.CreateTenantAsync(ResourcesFeature);
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        await _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<IRecordLinkStore>();

            foreach (var (id, from, to, kind) in new[]
            {
                ("l-asset", _ticket, _asset, "AffectsAsset"),
                ("l-problem", _ticket, _problem, "Problem"),
                ("l-order", _order, _asset, "Related"),
                ("l-other", new RecordRef("Ticket", "t-other"), new RecordRef("Ticket", "t-other-problem"), "Problem"),
            })
            {
                await store.AddAsync(new RecordLink { ItemId = id, From = from, To = to, Kind = kind, CreatedUtc = day }, TestContext.Current.CancellationToken);
                day = day.AddDays(1);
            }
        });

        return tenant;
    }

    // Runs a query of the store on the tenant's database and explains the statement it sent.
    private Task<string> PlanAsync(TestTenant tenant, Func<YesSqlRecordLinkStore, Task> query)
        => _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<IStore>();
            var original = store.Configuration.ConnectionFactory;
            RecordingConnectionFactory recording;

            await using (var connection = original.CreateConnection())
            {
                recording = new RecordingConnectionFactory(connection.ConnectionString);
            }

            store.Configuration.ConnectionFactory = recording;

            try
            {
                await using var session = store.CreateSession();

                await query(new YesSqlRecordLinkStore(session, services.GetRequiredService<IClock>(), services.GetRequiredService<IOptions<RecordLinkOptions>>()));
            }
            finally
            {
                store.Configuration.ConnectionFactory = original;
            }

            var statement = Assert.Single(recording.Executions, execution => execution.CommandText.Contains(nameof(RecordLinkIndex), StringComparison.Ordinal));

            await using var plan = original.CreateConnection();
            await plan.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = plan.CreateCommand();

            command.CommandText = "EXPLAIN QUERY PLAN " + statement.CommandText;

            foreach (var (name, value) in statement.Parameters)
            {
                var parameter = command.CreateParameter();

                parameter.ParameterName = name;
                parameter.Value = value ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }

            var lines = new List<string>();

            await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);

            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                lines.Add(reader.GetString(reader.FieldCount - 1));
            }

            return string.Join(Environment.NewLine, lines);
        });
}
