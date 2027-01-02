using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Jobs;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A reminder can't be taken back, so that it went out is saved before the next one is sent, whatever else happens to the
/// transaction meanwhile. Against a real store, so a conflict is the one the database reports.
/// </summary>
public sealed class TransactionReminderDurabilityTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-reminder-durability-{Guid.NewGuid():N}.db");
    private readonly List<string> _sent = [];
    private readonly RecordingTransactionEventHandler _events = new();
    private Func<Transaction, Task> _whileSending = _ => Task.CompletedTask;
    private IStore _store;
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new TransactionIndexProvider()], TransactionsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(TransactionsConstants.CollectionName, cancellationToken);

        await using (var connection = _store.Configuration.ConnectionFactory.CreateConnection())
        {
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await new TransactionMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        var reminders = new Mock<ITransactionReminderService>();
        reminders
            .Setup(service => service.SendReminderAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
            .Returns(async (Transaction transaction, CancellationToken _) =>
            {
                _sent.Add(transaction.ItemId);
                await _whileSending(transaction);

                transaction.ReminderCount++;
                transaction.LastReminderSentUtc = _now;
                transaction.Events.Add(new TransactionEvent { CreatedUtc = _now, Type = TransactionEventType.ReminderSent });

                return true;
            });

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(_store)
            .AddScoped(_ => _store.CreateSession())
            .AddSingleton<IClock>(new TestClock(_now))
            .AddSingleton(SiteServiceFactory.Create(new TransactionReminderSettings()))
            .AddScoped<ITransactionStore, TransactionStore>()
            .AddScoped<ITransactionManager>(services => new TransactionManager(services.GetRequiredService<ITransactionStore>(), [], services, NullLogger<CrestApps.Core.Services.CatalogManager<Transaction>>.Instance))
            .AddSingleton<ITransactionEventHandler>(_events)
            .AddSingleton(reminders.Object)
            .AddSingleton(Mock.Of<ITransactionCommandService>())
            .BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);
    }

    [Fact]
    public async Task ATransactionSavedWhileItsReminderIsSent_KeepsBothChanges_AndNoReminderGoesOutTwice()
    {
        // Arrange: someone edits the second of three transactions while its reminder is on its way.
        await SaveAsync("tx-1", "tx-2", "tx-3");
        _whileSending = transaction => transaction.ItemId == "tx-2"
            ? InScopeAsync(async services =>
            {
                var store = services.GetRequiredService<ITransactionStore>();
                var edited = await store.FindByIdAsync("tx-2", TestContext.Current.CancellationToken);
                edited.Title = "Edited";
                await store.UpdateAsync(edited, TestContext.Current.CancellationToken);
            })
            : Task.CompletedTask;

        // Act
        await RunJobAsync();
        await RunJobAsync();

        // Assert
        Assert.Equal(["tx-1", "tx-2", "tx-3"], _sent.Order());

        foreach (var id in _sent)
        {
            var transaction = await FindAsync(id);

            Assert.Equal(1, transaction.ReminderCount);
            Assert.Equal(_now, transaction.LastReminderSentUtc);
            Assert.Single(transaction.Events, entry => entry.Type == TransactionEventType.ReminderSent);
            Assert.Equal(id == "tx-2" ? "Edited" : id, transaction.Title);
        }
    }

    [Fact]
    public async Task ARunThatFailsLater_KeepsTheRemindersItSent_AndWhatBecameOverdue()
    {
        // Arrange: the process stops while the second reminder is sent.
        await SaveAsync("tx-1", "tx-2");
        _whileSending = _ => _sent.Count == 2 ? throw new InvalidOperationException("The mail server is down.") : Task.CompletedTask;

        // Act
        await Assert.ThrowsAnyAsync<Exception>(RunJobAsync);

        // Assert
        var counts = new[] { (await FindAsync(_sent[0])).ReminderCount, (await FindAsync(_sent[1])).ReminderCount };
        Assert.Equal([1, 0], counts);
        Assert.Equal(_now, (await FindAsync("tx-1")).BecameOverdueUtc);
        Assert.Equal(_now, (await FindAsync("tx-2")).BecameOverdueUtc);
    }

    [Fact]
    public async Task ATransactionPaidSinceItWasListed_GetsNoReminder()
    {
        // Arrange: the second one listed is paid while the reminder of the first is sent.
        await SaveAsync("tx-1", "tx-2");
        _whileSending = transaction => InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<ITransactionStore>();
            var other = await store.FindByIdAsync(transaction.ItemId == "tx-1" ? "tx-2" : "tx-1", TestContext.Current.CancellationToken);
            other.AmountPaid = other.TotalAmount;
            other.Status = TransactionStatus.Paid;
            await store.UpdateAsync(other, TestContext.Current.CancellationToken);
        });

        // Act
        await RunJobAsync();

        // Assert
        Assert.Single(_sent);
    }

    // The scope of a run is saved when it ends, as Orchard Core does.
    private Task RunJobAsync()
        => InScopeAsync(services => new TransactionReminderJob().RunAsync(services, TestContext.Current.CancellationToken));

    private Task SaveAsync(params string[] ids)
        => InScopeAsync(async services =>
        {
            foreach (var id in ids)
            {
                await services.GetRequiredService<ITransactionStore>().CreateAsync(new Transaction
                {
                    ItemId = id,
                    OwnerId = "user-1",
                    OwnerKind = CrestApps.OrchardCore.Customers.Models.CustomerOwnerKind.Authenticated,
                    Title = id,
                    Currency = "USD",
                    Amount = 100m,
                    TotalAmount = 100m,
                    Status = TransactionStatus.Outstanding,
                    DueUtc = _now.AddDays(-20),
                    CreatedUtc = _now.AddDays(-40),
                    UpdatedUtc = _now.AddDays(-40),
                }, TestContext.Current.CancellationToken);
            }
        });

    private async Task<Transaction> FindAsync(string id)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ITransactionStore>().FindByIdAsync(id, TestContext.Current.CancellationToken);
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> work)
    {
        await using var scope = _provider.CreateAsyncScope();
        await work(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
