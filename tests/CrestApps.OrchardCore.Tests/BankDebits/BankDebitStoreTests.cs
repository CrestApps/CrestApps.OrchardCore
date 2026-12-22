using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Migrations;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Utilities;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Debits on a real SQLite store: a copy somebody else changed meanwhile is never saved over their change.
/// </summary>
public sealed class BankDebitStoreTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"bank-debits-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new BankDebitIndexProvider(), new BankAccountCheckIndexProvider()], BankDebitsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(BankDebitsConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(BankDebitsConstants.WorkCollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new BankDebitsMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);

        await using var seed = _store.CreateSession();

        await new BankDebitStore(seed).CreateAsync(new BankDebit
        {
            ItemId = "debit-1",
            IdempotencyKey = "payment-1",
            Source = new RecordRef("Transaction", "1"),
            Status = BankDebitStatus.Created,
            CreatedUtc = new DateTime(2026, 11, 13, 15, 0, 0, DateTimeKind.Utc),
        }, cancellationToken);
        await seed.SaveChangesAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task UpdateAsync_OfACopySomebodyChangedMeanwhile_Fails()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var first = _store.CreateSession();
        await using var second = _store.CreateSession();
        var stale = await new BankDebitStore(first).FindByIdAsync("debit-1", cancellationToken);

        await ChangeAsync(second, BankDebitStatus.Canceled);

        // Act
        stale.Status = BankDebitStatus.Batched;
        await new BankDebitStore(first).UpdateAsync(stale, cancellationToken);

        // Assert
        await Assert.ThrowsAsync<ConcurrencyException>(() => first.SaveChangesAsync(cancellationToken));
        await using var read = _store.CreateSession();
        Assert.Equal(BankDebitStatus.Canceled, (await new BankDebitStore(read).FindByIdAsync("debit-1", cancellationToken)).Status);
    }

    [Fact]
    public async Task ReloadAsync_AfterAnEarlierRead_SeesTheChange_AndKeepsWhatThisSessionChanged()
    {
        // Arrange: a debit is read, and somebody else changes it before the lock is taken.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var first = _store.CreateSession();
        await using var second = _store.CreateSession();
        var store = new BankDebitStore(first);

        await store.FindByIdAsync("debit-1", cancellationToken);
        await ChangeAsync(second, BankDebitStatus.Batched);

        // Act
        var debit = await store.ReloadAsync("debit-1", cancellationToken);
        var seen = debit.Status;

        debit.Status = BankDebitStatus.Transmitted;
        await store.UpdateAsync(debit, cancellationToken);

        var again = await store.ReloadAsync("debit-1", cancellationToken);

        // Assert: a change of this unit of work is not lost by reading again.
        Assert.Equal((BankDebitStatus.Batched, BankDebitStatus.Transmitted), (seen, again.Status));
        again.NeedsReview = true;
        await store.UpdateAsync(again, cancellationToken);
        await first.SaveChangesAsync(cancellationToken);

        await using var read = _store.CreateSession();
        var saved = Assert.Single(await new BankDebitStore(read).GetAllAsync(cancellationToken));
        Assert.Equal((BankDebitStatus.Transmitted, true), (saved.Status, saved.NeedsReview));
    }

    private static async Task ChangeAsync(ISession session, BankDebitStatus status)
    {
        var store = new BankDebitStore(session);
        var debit = await store.FindByIdAsync("debit-1", TestContext.Current.CancellationToken);

        debit.Status = status;
        await store.UpdateAsync(debit, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
