using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Migrations;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// The consent records of one site on a real SQLite store, with the module's own migration.
/// </summary>
internal sealed class ConsentGrantSite : IAsyncDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"consent-grants-{Guid.NewGuid():N}.db");

    public IStore Store { get; private set; }

    public DateTime NowUtc { get; set; } = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    public IClock Clock { get; private set; }

    public List<IConsentTermSource> Terms { get; } = [];

    public static async Task<ConsentGrantSite> CreateAsync(CancellationToken cancellationToken)
    {
        var site = new ConsentGrantSite();
        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(() => site.NowUtc);
        site.Clock = clock.Object;
        site.Store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={site._databasePath};Pooling=False"));
        site.Store.RegisterIndexes([new ConsentGrantIndexProvider()]);
        await site.Store.InitializeAsync(cancellationToken);

        await using var session = site.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await new ConsentGrantMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);

        return site;
    }

    public IConsentGrantService CreateService(ISession session)
    {
        var protector = new Mock<IRemoteAddressProtector>();
        protector
            .Setup(item => item.Store(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<RemoteAddressStorageMode>()))
            .Returns((string _, string address, RemoteAddressStorageMode mode) => new StoredRemoteAddress { Mode = mode, Value = "protected:" + address.Length });

        return new DefaultConsentGrantService(session, protector.Object, Terms, Clock);
    }

    public async Task<T> UseAsync<T>(Func<IConsentGrantService, Task<T>> use)
    {
        await using var session = Store.CreateSession();
        var result = await use(CreateService(session));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(Store, _databasePath);

        return ValueTask.CompletedTask;
    }
}
