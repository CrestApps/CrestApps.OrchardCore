using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// Issue 1798, item 12: the Orders sweep reads the transactions of orders that changed lately, by an index of their own.
/// </summary>
public sealed class TransactionUpdatedIndexTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-transaction-updated-{Guid.NewGuid():N}.db");
    private readonly TestClock _clock = new(_now);
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new TransactionIndexProvider()], TransactionsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(TransactionsConstants.CollectionName, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task PageAsync_ByWhenATransactionWasUpdated_ReturnsThoseInTheWindow()
    {
        // Arrange
        Assert.Equal(7, await MigrateAsync(migrations => migrations.CreateAsync()));
        await SaveAsync("before", _now.AddDays(-4));
        await SaveAsync("first", _now.AddDays(-3));
        await SaveAsync("last", _now.AddMinutes(-3));
        await SaveAsync("after", _now.AddMinutes(-2));

        // Act
        await using var session = _store.CreateSession();
        var page = await new TransactionStore(session, _clock).PageAsync(1, 10, new TransactionQuery
        {
            ReferenceType = "Order",
            UpdatedFromUtc = _now.AddDays(-3),
            UpdatedBeforeUtc = _now.AddMinutes(-2),
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, page.Count);
        Assert.Equal(["first", "last"], page.Entries.Select(entry => entry.ItemId).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Two instances may activate the same tenant at once, so the second finds the index there.
    /// </summary>
    [Fact]
    public async Task UpdateFrom6Async_WhenTheIndexIsThereAlready_RecordsTheVersion()
    {
        // Arrange
        await MigrateAsync(migrations => migrations.CreateAsync());

        // Act
        var version = await MigrateAsync(migrations => migrations.UpdateFrom6Async());

        // Assert
        Assert.Equal(7, version);
    }

    private async Task<int> MigrateAsync(Func<TransactionMigrations, Task<int>> migrate)
    {
        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var version = await migrate(new TransactionMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) });
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return version;
    }

    private async Task SaveAsync(string id, DateTime updatedUtc)
    {
        _clock.UtcNow = updatedUtc;

        await using var session = _store.CreateSession();
        await new TransactionStore(session, _clock).CreateAsync(new Transaction { ItemId = id, Title = "Invoice", ReferenceType = "Order", ReferenceId = "order-" + id, Currency = "USD" }, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        _clock.UtcNow = _now;
    }
}
