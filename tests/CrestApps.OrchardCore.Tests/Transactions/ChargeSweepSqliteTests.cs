using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// The sweep that charges what is due, on a real SQLite store: it keeps a whole amount and one with cents as different
/// types, and one session at a time can write to it.
/// </summary>
public sealed class ChargeSweepSqliteTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-charge-sweep-{Guid.NewGuid():N}.db");
    private readonly List<string> _charged = [];
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False;Default Timeout=2"));
        _store.RegisterIndexes([new TransactionIndexProvider()], TransactionsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(TransactionsConstants.CollectionName, cancellationToken);

        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await new TransactionMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(224.68, 995)]
    [InlineData(995, 224.68)]
    public async Task TheSweep_ChargesAWholeAmountAndOneWithCents(double first, double second)
    {
        // Arrange
        await SaveAsync(
            Due("first", (decimal)first, _now.AddHours(-2)),
            Due("second", (decimal)second, _now.AddHours(-1)));

        // Act
        var charged = await SweepAsync();

        // Assert
        Assert.Equal(2, charged);
        Assert.Equal(["first", "second"], _charged);
    }

    [Fact]
    public async Task TheSweep_ChargesOnlyWhatIsDue_TheLongestDueFirst()
    {
        // Arrange
        await SaveAsync(
            Due("due-now", 10m, _now),
            Due("later", 20m, _now.AddSeconds(1)),
            Due("not-scheduled", 30m, nextAttemptUtc: null),
            Due("due-yesterday", 40.5m, _now.AddDays(-1)));

        // Act
        await SweepAsync();

        // Assert
        Assert.Equal(["due-yesterday", "due-now"], _charged);
    }

    [Fact]
    public async Task ATimeOutOfOneCharge_DoesNotKeepTheOthersFromBeingCharged()
    {
        // Arrange: a request that times out is canceled, though nobody canceled the sweep.
        await SaveAsync(
            Due("times-out", 10m, _now.AddHours(-2)),
            Due("fine", 20m, _now.AddHours(-1)));

        // Act
        var charged = await SweepAsync(transactionId => transactionId == "times-out"
            ? throw new TaskCanceledException("The request timed out.", new TimeoutException())
            : Task.CompletedTask);

        // Assert
        Assert.Equal(1, charged);
        Assert.Equal(["fine"], _charged);
    }

    [Fact]
    public async Task TheSweep_Stops_WhenItIsCanceled()
    {
        // Arrange
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await SaveAsync(
            Due("first", 10m, _now.AddHours(-2)),
            Due("second", 20m, _now.AddHours(-1)));

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SweepAsync(async _ =>
        {
            await stopping.CancelAsync();
            stopping.Token.ThrowIfCancellationRequested();
        }, stopping));

        // Assert
        Assert.Empty(_charged);
    }

    private async Task<int> SweepAsync(Func<string, Task> beforeCharge = null, CancellationTokenSource stopping = null)
    {
        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges
            .Setup(service => service.ChargeIfDueAsync(It.IsAny<string>(), _now, It.IsAny<CancellationToken>()))
            .Returns(async (string transactionId, DateTime _, CancellationToken cancellationToken) =>
            {
                if (beforeCharge is not null)
                {
                    await beforeCharge(transactionId);
                }

                // A charge writes in a session of its own while the sweep's session is open.
                await using var session = _store.CreateSession();
                var transaction = await session
                    .Query<Transaction, TransactionIndex>(index => index.ItemId == transactionId, collection: TransactionsConstants.CollectionName)
                    .FirstOrDefaultAsync(cancellationToken);
                transaction.AutoCharge = null;
                await session.SaveAsync(transaction, collection: TransactionsConstants.CollectionName, cancellationToken: cancellationToken);
                await session.SaveChangesAsync(cancellationToken);
                _charged.Add(transactionId);

                return new SavedPaymentMethodChargeResult { ChargeStatus = SavedPaymentMethodChargeStatus.Succeeded };
            });

        await using var provider = new ServiceCollection().AddSingleton(charges.Object).BuildServiceProvider();
        await using var session = _store.CreateSession();

        var service = new DefaultSavedPaymentMethodChargeService(
            Mock.Of<ITransactionManager>(),
            Mock.Of<ITransactionCommandService>(),
            new HookedDistributedLock(),
            session,
            Mock.Of<ISiteService>(),
            new TestClock(_now),
            provider,
            NullLogger<DefaultSavedPaymentMethodChargeService>.Instance,
            new PassThroughStringLocalizer<DefaultSavedPaymentMethodChargeService>());

        return await service.ChargeDueAsync(_now, stopping?.Token ?? TestContext.Current.CancellationToken);
    }

    private async Task SaveAsync(params Transaction[] transactions)
    {
        await using var session = _store.CreateSession();

        foreach (var transaction in transactions)
        {
            await session.SaveAsync(transaction, collection: TransactionsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static Transaction Due(string itemId, decimal amount, DateTime? nextAttemptUtc)
        => new()
        {
            ItemId = itemId,
            OwnerId = "customer-1",
            Title = "October hosting",
            Currency = "USD",
            Amount = amount,
            TotalAmount = amount,
            Status = TransactionStatus.Outstanding,
            DueUtc = _now,
            AutoCharge = nextAttemptUtc is null
                ? null
                : new TransactionAutoCharge { SavedPaymentMethodId = "card-1", NextAttemptUtc = nextAttemptUtc.Value },
        };
}
