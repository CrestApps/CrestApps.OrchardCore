using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.Migrations;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// The Consent Records feature's services on a real SQLite store, with the module's own migration.
/// </summary>
internal sealed class ConsentChangeSite : IAsyncDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"consent-changes-{Guid.NewGuid():N}.db");
    private ServiceProvider _services;

    public IStore Store { get; private set; }

    public DateTime NowUtc { get; set; } = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// What the consent service asked its sources to record.
    /// </summary>
    public List<(string Channel, string Address, ConsentChange Change)> Recorded { get; } = [];

    public static async Task<ConsentChangeSite> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var site = new ConsentChangeSite();
        var cancellationToken = TestContext.Current.CancellationToken;

        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(() => site.NowUtc);

        var source = new Mock<IConsentSource>();
        source.SetupGet(item => item.Name).Returns("test");
        source
            .Setup(item => item.GetAnswerAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConsentQuery query, CancellationToken _) =>
                site.Recorded.LastOrDefault(item => item.Channel == query.Channel && item.Address == query.Address).Change?.OptedOut == true
                    ? ConsentAnswer.OptedOut
                    : ConsentAnswer.NotOptedOut);
        source
            .Setup(item => item.RecordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ConsentChange>(), It.IsAny<CancellationToken>()))
            .Callback((string channel, string address, ConsentChange change, CancellationToken _) => site.Recorded.Add((channel, address, change)))
            .Returns(Task.CompletedTask);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(clock.Object);
        services.AddSingleton(source.Object);
        services.AddScoped(_ => site.Store.CreateSession());
        services.AddSingleton(_ => site.Store);
        services.AddConsent();
        services.AddConsentGrants();
        configure?.Invoke(services);
        site._services = services.BuildServiceProvider();

        site.Store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={site._databasePath};Pooling=False"));
        site.Store.RegisterIndexes([new ConsentChangeRecordIndexProvider(), new StopRequestIndexProvider()]);
        site.Store.RegisterIndexes([new LeasedWorkItemIndexProvider<ConsentChangeWork>(ConsentChangeWork.CollectionName)], ConsentChangeWork.CollectionName);
        await site.Store.InitializeAsync(cancellationToken);
        await site.Store.InitializeCollectionAsync(ConsentChangeWork.CollectionName, cancellationToken);

        await site.MigrateAsync(schema => new ConsentChangeMigrations { SchemaBuilder = schema }.CreateAsync());

        return site;
    }

    public async Task MigrateAsync(Func<ISchemaBuilder, Task> migrate)
    {
        await using var session = Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await migrate(new SchemaBuilder(Store.Configuration, transaction));
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Uses the services in one request, which saves what it did when it ends.
    /// </summary>
    public async Task<T> UseAsync<T>(Func<IServiceProvider, Task<T>> use)
    {
        await using var scope = _services.CreateAsyncScope();
        var result = await use(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    public Task UseAsync(Func<IServiceProvider, Task> use)
        => UseAsync(async services =>
        {
            await use(services);

            return true;
        });

    public Task<(int Done, int Failed)> RunWorkAsync()
        => UseAsync(services => services.GetRequiredService<LeasedWorkRunner<ConsentChangeWork>>().RunDueAsync(TestContext.Current.CancellationToken));

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(Store, _databasePath);
    }
}
