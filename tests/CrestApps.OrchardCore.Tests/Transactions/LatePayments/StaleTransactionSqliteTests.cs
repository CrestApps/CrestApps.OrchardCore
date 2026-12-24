using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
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
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// A command waits for a lock while another request changes the transaction it has read already. These run on a real store
/// with a session for each request, because a session hands out the copy it read before the other wrote, which a store in
/// memory never shows.
/// </summary>
public sealed class StaleTransactionSqliteTests : IAsyncLifetime
{
    private const string TransactionId = "transaction-1";

    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-stale-transactions-{Guid.NewGuid():N}.db");
    private readonly HookedDistributedLock _lock = new();
    private readonly Mock<ICheckoutEngine> _engine = new();
    private readonly Mock<IPaymentIssueRecorder> _issues = new();
    private readonly Mock<ITransactionEventHandler> _events = new();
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

        var clock = new TestClock(_now);
        var cards = new Mock<ISavedPaymentMethodStore>();
        cards
            .Setup(store => store.FindByIdAsync("card-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerPaymentMethod
            {
                ItemId = "card-1",
                OwnerId = "customer-1",
                Owner = new PartyRef(PartyKinds.User, "customer-1"),
                PaymentMethod = new SavedPaymentMethod
                {
                    ProviderKey = "slow",
                    CustomerReference = "cus_1",
                    PaymentMethodReference = "pm_1",
                    Brand = "visa",
                    Last4 = "4242",
                    ExpirationMonth = 12,
                    ExpirationYear = 2030,
                },
            });

        _engine
            .Setup(engine => engine.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutSession { SessionId = "session-1" });
        _engine
            .Setup(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentBeginOutcome());

        var services = new ServiceCollection();

        services.AddScoped(_ => _store.CreateSession());
        services.AddScoped<ITransactionStore>(sp => new TransactionStore(sp.GetRequiredService<ISession>(), clock));
        services.AddScoped<ITransactionManager>(sp => new TransactionManager(sp.GetRequiredService<ITransactionStore>(), [], sp, NullLogger<CrestApps.Core.Services.CatalogManager<Transaction>>.Instance));
        services.AddSingleton(_engine.Object);
        services.AddSingleton(_issues.Object);
        services.AddSingleton(_events.Object);
        services.AddSingleton(cards.Object);
        services.AddSingleton(Mock.Of<ICheckoutSessionStore>());
        services.AddSingleton(Mock.Of<IPaymentAttemptStore>());
        services.AddScoped<ITransactionCommandService>(sp => TransactionCommandServiceFactory.Create(
            sp.GetRequiredService<ITransactionManager>(),
            clock,
            sp,
            _lock,
            sp.GetRequiredService<ISession>()));
        services.AddScoped<ISavedPaymentMethodChargeService>(sp => new DefaultSavedPaymentMethodChargeService(
            sp.GetRequiredService<ITransactionManager>(),
            sp.GetRequiredService<ITransactionCommandService>(),
            _lock,
            sp.GetRequiredService<ISession>(),
            Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(new SiteSettings())),
            clock,
            sp,
            NullLogger<DefaultSavedPaymentMethodChargeService>.Instance,
            new PassThroughStringLocalizer<DefaultSavedPaymentMethodChargeService>()));

        _provider = services.BuildServiceProvider();

        await RequestAsync(async services =>
        {
            await services.GetRequiredService<ITransactionStore>().CreateAsync(
                new Transaction
                {
                    ItemId = TransactionId,
                    OwnerId = "customer-1",
                    OwnerKind = CustomerOwnerKind.Authenticated,
                    Title = "October hosting",
                    Currency = "USD",
                    Amount = 100m,
                    TotalAmount = 100m,
                    Status = TransactionStatus.Outstanding,
                    DueUtc = _now,
                    AutoCharge = new TransactionAutoCharge { SavedPaymentMethodId = "card-1", NextAttemptUtc = _now },
                },
                cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

            return true;
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);
    }

    [Theory]
    [InlineData("waived")]
    [InlineData("canceled")]
    public async Task AScheduledCharge_IsNotMade_WhenTheBalanceWasLetGoOfWhileItWaitedForItsTurn(string meanwhile)
    {
        // Arrange: the charge has read the transaction when a cancellation, which holds the lock, lets go of the balance.
        BeforeTheLock(TransactionsConstants.ChargeLockPrefix, taken: true, commands => meanwhile == "waived"
            ? commands.AdjustAsync(TransactionId, 100m, TransactionAdjustmentKind.Waiver, "The booking was canceled.", TestContext.Current.CancellationToken)
            : commands.CancelAsync(TransactionId, "The order was canceled.", TestContext.Current.CancellationToken));

        // Act
        var result = await RequestAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(TransactionId, TestContext.Current.CancellationToken));

        // Assert: nothing is charged, and nobody is asked to pay it another way.
        _engine.Verify(engine => engine.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.False(result.HandedOver);
        _issues.Verify(issues => issues.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()), Times.Never);
        _events.Verify(events => events.AutoChargeAbandonedAsync(It.IsAny<Transaction>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        var stored = await ReadAsync();
        Assert.Null(stored.AutoCharge);
        Assert.NotEqual(TransactionStatus.Outstanding, stored.Status);
    }

    [Fact]
    public async Task ASweepThatFellBehind_DoesNotChargeTheCardAgain_ThatAnotherSweepWasJustRefused()
    {
        // Arrange: both sweeps have listed the transaction when the other one's turn comes first, and the card is declined.
        _engine
            .Setup(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentBeginOutcome { Declined = true, ErrorMessage = "Your card was declined." });
        var done = false;
        _lock.Acquiring = async key =>
        {
            if (!done && key == DefaultSavedPaymentMethodChargeService.LockPrefix + TransactionId)
            {
                done = true;
                await SweepAsync();
            }

            return true;
        };

        // Act
        var charged = await SweepAsync();

        // Assert: one try, and the next one is on its day.
        Assert.Equal(0, charged);
        Assert.True(done);
        _engine.Verify(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()), Times.Once);

        var stored = await ReadAsync();
        Assert.Equal((1, _now.AddDays(1)), (stored.AutoCharge.Attempts, stored.AutoCharge.NextAttemptUtc));
    }

    [Fact]
    public async Task AChargeMadeByHand_DoesNotWaitForItsDay()
    {
        // Arrange
        await RequestAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(TransactionId, "card-1", _now.AddDays(3), TestContext.Current.CancellationToken));

        // Act
        await RequestAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(TransactionId, TestContext.Current.CancellationToken));

        // Assert
        _engine.Verify(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ACancellation_DecidesOnWhatIsStored_AfterItWaitedForAnotherCommand()
    {
        // Arrange: another command holds the transaction for longer than the first try, and records its payment.
        BeforeTheLock(DefaultTransactionCommandService.LockPrefix, taken: false, commands =>
            commands.RecordPaymentAsync(TransactionId, new TransactionPaymentRequest { Amount = 100m }, TestContext.Current.CancellationToken));

        // Act
        var result = await RequestAsync(async services =>
        {
            await services.GetRequiredService<ITransactionManager>().FindByIdAsync(TransactionId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<ITransactionCommandService>().CancelAsync(TransactionId, "Not needed", TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("already reached a final state", Assert.Single(result.Errors), StringComparison.Ordinal);

        var stored = await ReadAsync();
        Assert.Equal((TransactionStatus.Paid, 100m), (stored.Status, stored.AmountPaid));
    }

    // Runs a command in another request the first time the lock is asked for, and then lets it be taken, or not.
    private void BeforeTheLock(string prefix, bool taken, Func<ITransactionCommandService, Task<TransactionCommandResult>> command)
    {
        var done = false;

        _lock.Acquiring = async key =>
        {
            if (done || key != prefix + TransactionId)
            {
                return true;
            }

            done = true;

            var result = await RequestAsync(services => command(services.GetRequiredService<ITransactionCommandService>()));
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return taken;
        };
    }

    private Task<int> SweepAsync()
        => RequestAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeDueAsync(_now, TestContext.Current.CancellationToken));

    private async Task<T> RequestAsync<T>(Func<IServiceProvider, Task<T>> request)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await request(scope.ServiceProvider);
    }

    private Task<Transaction> ReadAsync()
        => RequestAsync(async services => await services.GetRequiredService<ITransactionManager>().FindByIdAsync(TransactionId, TestContext.Current.CancellationToken));
}
