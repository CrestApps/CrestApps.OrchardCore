using System.Text.Json;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Migrations;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// A SQLite store with the tables of the Follow-ups module and the services of its core, for tests over stored follow-ups.
/// </summary>
internal sealed class FollowUpStoreFixture : IAsyncDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"follow-ups-{Guid.NewGuid():N}.db");
    private IStore _store;

    private FollowUpStoreFixture()
    {
    }

    /// <summary>
    /// Gets the time it is.
    /// </summary>
    public DateTime UtcNow { get; } = new(2026, 1, 15, 18, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Gets the site's follow-up settings.
    /// </summary>
    public FollowUpSettings Settings { get; } = new();

    /// <summary>
    /// Gets the services.
    /// </summary>
    public ServiceProvider Services { get; private set; }

    /// <summary>
    /// Creates the store.
    /// </summary>
    /// <param name="configure">Registers what the test adds.</param>
    /// <returns>The store.</returns>
    public static async Task<FollowUpStoreFixture> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new FollowUpStoreFixture();

        fixture._store = StoreFactory.Create(configuration =>
        {
            configuration.UseSqLite($"Data Source={fixture._databasePath};Pooling=False");
            configuration.ContentSerializer = new global::YesSql.Serialization.DefaultContentJsonSerializer(JOptions.Default);
        });
        fixture._store.RegisterIndexes(new IIndexProvider[] { new FollowUpIndexProvider(), new FollowUpRequestedChangeIndexProvider(), new LeasedWorkItemIndexProvider<FollowUp>(FollowUpsConstants.CollectionName) });

        await fixture._store.InitializeAsync(cancellationToken);
        await fixture._store.InitializeCollectionAsync(FollowUpsConstants.CollectionName, cancellationToken);

        await using (var session = fixture._store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await new FollowUpsMigrations { SchemaBuilder = new SchemaBuilder(fixture._store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        var site = new Mock<ISite>();
        site.Setup(value => value.TimeZoneId).Returns("America/Los_Angeles");
        site.Setup(value => value.GetOrCreate<FollowUpSettings>()).Returns(fixture.Settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(fixture.UtcNow);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(fixture._store);
        services.AddScoped(_ => fixture._store.CreateSession());
        services.AddSingleton(clock.Object);
        services.AddSingleton(siteService.Object);
        services.AddFollowUpsCore();
        configure?.Invoke(services);

        fixture.Services = services.BuildServiceProvider();

        return fixture;
    }

    /// <summary>
    /// Saves follow-ups.
    /// </summary>
    /// <param name="followUps">The follow-ups.</param>
    /// <returns>A task.</returns>
    public async Task SaveAsync(params FollowUp[] followUps)
    {
        await using var session = _store.CreateSession();

        foreach (var followUp in followUps)
        {
            await session.SaveAsync(followUp, collection: FollowUpsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Gets every stored follow-up, by id.
    /// </summary>
    /// <returns>The follow-ups.</returns>
    public async Task<Dictionary<string, FollowUp>> LoadAllAsync()
    {
        await using var session = _store.CreateSession();

        return (await session.Query<FollowUp, FollowUpIndex>(collection: FollowUpsConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            .ToDictionary(followUp => followUp.ItemId, StringComparer.Ordinal);
    }

    /// <summary>
    /// Runs an action in a request of its own, which is saved, and applies the changes it asked for as the site does then.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>What the action returned.</returns>
    public async Task<TResult> InScopeAsync<TResult>(Func<IServiceProvider, Task<TResult>> action)
    {
        TResult result;

        await using (var scope = Services.CreateAsyncScope())
        {
            result = await action(scope.ServiceProvider);

            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var deferred = Services.CreateAsyncScope())
        {
            await deferred.ServiceProvider.GetRequiredService<FollowUpRequestedChanges>().ApplyAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }
}
