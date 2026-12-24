using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Migrations;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Moq;
using OrchardCore.Documents;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// Returns and notices of change on a real SQLite store.
/// </summary>
public sealed class AchReturnItemStoreTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ach-returns-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new AchReturnItemIndexProvider(), new AchOriginatedFileIndexProvider()], AchOriginationConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(AchOriginationConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new AchOriginationMigrations(Steps()) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ALongName_FitsTheIndex_AndTheRecordKeepsItWhole()
    {
        // Arrange: databases other than SQLite refuse a value longer than its column, which would keep the return out.
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = new string('n', 300);

        await using (var session = _store.CreateSession())
        {
            await new AchReturnItemStore(session).CreateAsync(new AchReturnItem { ItemId = "long", Name = name, TraceNumber = "021000020000001", Code = "R01" }, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        await using var read = _store.CreateSession();
        var index = await read.QueryIndex<AchReturnItemIndex>(entry => entry.ItemId == "long", AchOriginationConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);
        var item = await new AchReturnItemStore(read).FindByIdAsync("long", cancellationToken);

        // Assert
        Assert.Equal(255, index.Name.Length);
        Assert.Equal(name, item.Name);
    }

    private static ResumableSteps Steps()
    {
        var documents = new Mock<IDocumentManager<ResumableStepsDocument>>();

        documents.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(new ResumableStepsDocument());

        return new ResumableSteps(documents.Object);
    }
}
