using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Options;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// The name search of the AI Quality lists on a real SQLite store: a catalog whose index implements
/// <c>INameAwareIndex</c> searches its own index table, not a table named after the interface.
/// </summary>
public sealed class AICatalogNameSearchTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ai-name-search-{Guid.NewGuid():N}.db");
    private readonly YesSqlStoreOptions _options = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = Options.Create(_options);

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new AITestIndexProvider(options)], _options.AICollectionName);
        _store.RegisterIndexes([new AIQACohortIndexProvider(options)], _options.AICollectionName);
        _store.RegisterIndexes([new AIAlertRuleIndexProvider(options)], _options.AICollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(_options.AICollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schema = new SchemaBuilder(_store.Configuration, transaction);

            await AITestIndexSchema.CreateAsync(schema, _options);
            await AIQACohortIndexSchema.CreateAsync(schema, _options);
            await AIAlertRuleIndexSchema.CreateAsync(schema, _options);

            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var tests = new AITestCaseStore(session, options);
            var cohorts = new AIQACohortStore(session, options);
            var rules = new AIAlertRuleStore(session, options);

            foreach (var name in new[] { "Refund request", "Order status", "Cancel the refund" })
            {
                await tests.CreateAsync(new AITestCase { Name = name }, cancellationToken);
                await cohorts.CreateAsync(new AIQACohort { Name = name }, cancellationToken);
                await rules.CreateAsync(new AIAlertRule { Name = name }, cancellationToken);
            }

            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("refund", new[] { "Cancel the refund", "Refund request" })]
    [InlineData("STATUS", new[] { "Order status" })]
    [InlineData("nothing like it", new string[0])]
    public async Task PageAsync_OnTests_ReturnsTheTestsWhoseNameContainsTheSearch(string search, string[] expected)
    {
        // Arrange
        await using var session = _store.CreateSession();
        ICatalog<AITestCase> store = new AITestCaseStore(session, Options.Create(_options));

        // Act
        var result = await store.PageAsync(1, 10, new QueryContext { Name = search, Sorted = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected.Length, result.Count);
        Assert.Equal(expected, result.Entries.Select(entry => entry.Name));
    }

    [Fact]
    public async Task PageAsync_OnCohorts_ReturnsTheCohortsWhoseNameContainsTheSearch()
    {
        // Arrange
        await using var session = _store.CreateSession();
        ICatalog<AIQACohort> store = new AIQACohortStore(session, Options.Create(_options));

        // Act
        var result = await store.PageAsync(1, 10, new QueryContext { Name = "refund", Sorted = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Cancel the refund", "Refund request"], result.Entries.Select(entry => entry.Name));
    }

    [Fact]
    public async Task PageAsync_OnAlertRules_ReturnsTheRulesWhoseNameContainsTheSearch()
    {
        // Arrange
        await using var session = _store.CreateSession();
        ICatalog<AIAlertRule> store = new AIAlertRuleStore(session, Options.Create(_options));

        // Act
        var result = await store.PageAsync(1, 10, new QueryContext { Name = "order" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Order status", Assert.Single(result.Entries).Name);
    }

    [Fact]
    public async Task PageAsync_WithoutASearch_ReturnsEveryRecord()
    {
        // Arrange
        await using var session = _store.CreateSession();
        ICatalog<AITestCase> store = new AITestCaseStore(session, Options.Create(_options));

        // Act
        var result = await store.PageAsync(1, 10, new QueryContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, result.Count);
    }
}
