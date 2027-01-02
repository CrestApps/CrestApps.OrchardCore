using CrestApps.Core.Data.YesSql;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// The background runner of AI test runs on a real SQLite store: each run is one document that moves from queued to
/// running to finished, never a second document with the same identifier.
/// </summary>
public sealed class AITestRunJobTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ai-test-runs-{Guid.NewGuid():N}.db");
    private readonly YesSqlStoreOptions _options = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = Options.Create(_options);

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new AITestIndexProvider(options), new AITestRunIndexProvider(options)], _options.AICollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(_options.AICollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await AITestIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction), _options);
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task RunAsync_SavesEveryRunOnce_WithItsFinalStatus()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Options.Create(_options));
        services.AddScoped(_ => _store.CreateSession());
        services.AddScoped<IAITestCaseStore, AITestCaseStore>();
        services.AddScoped<IAITestRunStore, AITestRunStore>();

        // The runs point at a test that does not exist, so each one finishes as an error without calling an AI model.
        services.AddScoped(sp => new AITestRunner(
            sp.GetRequiredService<IAITestCaseStore>(),
            sp.GetRequiredService<IAITestRunStore>(),
            profileManager: null,
            versionCopies: null,
            simulator: null,
            evaluationService: null,
            clock.Object,
            NullLogger<AITestRunner>.Instance));

        await using var provider = services.BuildServiceProvider();

        await using (var scope = provider.CreateAsyncScope())
        {
            var runs = scope.ServiceProvider.GetRequiredService<IAITestRunStore>();

            foreach (var id in new[] { "run-1", "run-2", "run-3" })
            {
                await runs.CreateAsync(new AITestRun
                {
                    ItemId = id,
                    TestCaseId = "missing-test",
                    Status = AITestRunStatus.Queued,
                    QueuedUtc = clock.Object.UtcNow.AddMinutes(int.Parse(id[^1..], System.Globalization.CultureInfo.InvariantCulture)),
                }, cancellationToken);
            }

            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        }

        // Act
        await using (var scope = provider.CreateAsyncScope())
        {
            await new AITestRunJob().RunAsync(scope.ServiceProvider, cancellationToken);
        }

        // Assert
        await using var verify = _store.CreateSession();
        var saved = await verify.Query<AITestRun, AITestRunIndex>(collection: _options.AICollectionName).ListAsync(cancellationToken);

        Assert.Equal(["run-1", "run-2", "run-3"], saved.Select(run => run.ItemId).Order(StringComparer.Ordinal));
        Assert.All(saved, run => Assert.Equal(AITestRunStatus.Error, run.Status));
    }
}
