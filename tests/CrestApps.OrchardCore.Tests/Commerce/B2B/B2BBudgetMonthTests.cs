using CrestApps.Core;
using CrestApps.OrchardCore.Accounts.B2B.Controllers;
using CrestApps.OrchardCore.Accounts.B2B.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// The budget month Mild (fix verification): the budget counted the account's orders by the month they were made in, so
/// a checkout opened on the last day of a month and paid after midnight counted toward neither month. A payment hold
/// counts by when it was made and a paid order by when it was paid, in the month of the site's budget (UTC). The orders
/// are in a real SQLite store.
/// </summary>
public sealed class B2BBudgetMonthTests : IAsyncLifetime
{
    private const string AccountId = "account-1";

    private static readonly DateTime _now = new(2026, 11, 16, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _lastDayOfOctober = new(2026, 10, 31, 23, 50, 0, DateTimeKind.Utc);
    private static readonly DateTime _afterMidnight = new(2026, 11, 1, 0, 10, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-b2b-budget-{Guid.NewGuid():N}.db");
    private readonly List<string> _endedCheckouts = [];
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new OrderIndexProvider()], OrderConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(OrderConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new OrderMigrations(steps: null) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AnOrderMadeLastMonthAndPaidThisMonth_CountsThisMonth()
    {
        // Arrange
        await AddAsync(new Order { ItemId = "paid-after-midnight", Status = OrderStatus.Paid, Total = 40m, CreatedUtc = _lastDayOfOctober, PaidUtc = _afterMidnight });

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(40m, spent);
    }

    [Fact]
    public async Task AnOrderMadeLastMonthWhosePaymentBeganThisMonth_CountsThisMonth()
    {
        // Arrange
        await AddAsync(new Order
        {
            ItemId = "held-after-midnight",
            Status = OrderStatus.AwaitingPayment,
            Subtotal = 30m,
            CreatedUtc = _lastDayOfOctober,
            BudgetHold = new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _afterMidnight },
        });

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(30m, spent);
    }

    [Fact]
    public async Task OrdersPaidOrHeldLastMonth_DontCountThisMonth()
    {
        // Arrange: made this month's first minutes are no excuse; what counts is when it was paid or held.
        await AddAsync(new Order { ItemId = "paid-in-october", Status = OrderStatus.Paid, Total = 40m, CreatedUtc = _lastDayOfOctober.AddDays(-2), PaidUtc = _lastDayOfOctober });
        await AddAsync(new Order
        {
            ItemId = "held-in-october",
            Status = OrderStatus.AwaitingPayment,
            Subtotal = 30m,
            CreatedUtc = _lastDayOfOctober.AddMinutes(-5),
            BudgetHold = new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _lastDayOfOctober },
        });
        await AddAsync(new Order { ItemId = "paid-this-month", Status = OrderStatus.Paid, Total = 25m, CreatedUtc = _now.AddDays(-1), PaidUtc = _now.AddDays(-1) });

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(25m, spent);
    }

    /// <summary>
    /// G16 (fix verification): the unpaid orders were read newest made first, 1,000 at most, from all time, so an order made
    /// last month and held this month fell off the page behind 1,000 newer open checkouts. Only unpaid orders asked for or
    /// held this month are read now.
    /// </summary>
    [Fact]
    public async Task AnOrderMadeLastMonthAndHeldThisMonth_CountsBehindMoreThanAPageOfNewerUnpaidOrders()
    {
        // Arrange: the older order held this month, then a page and more of open checkouts made after it.
        await AddAsync(new Order
        {
            ItemId = "held-after-midnight",
            Status = OrderStatus.AwaitingPayment,
            Subtotal = 30m,
            CreatedUtc = _lastDayOfOctober,
            BudgetHold = new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _afterMidnight },
        });

        await using (var session = _store.CreateSession())
        {
            var orders = new OrderStore(session);

            for (var i = 0; i < 1001; i++)
            {
                await orders.CreateAsync(new Order { ItemId = $"open-{i}", AccountId = AccountId, Currency = "USD", Status = OrderStatus.Draft, Subtotal = 5m, CreatedUtc = _now.AddMinutes(-i) }, TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(30m, spent);
    }

    /// <summary>
    /// G16: the orders migration that adds the budget column indexes the unpaid orders saved before it again, so an order
    /// held this month before the upgrade still counts.
    /// </summary>
    [Fact]
    public async Task AnUnpaidOrderIndexedBeforeTheBudgetColumn_CountsOnceTheUpgradeIndexesItAgain()
    {
        // Arrange
        await AddAsync(new Order
        {
            ItemId = "held-after-midnight",
            Status = OrderStatus.AwaitingPayment,
            Subtotal = 30m,
            CreatedUtc = _lastDayOfOctober,
            BudgetHold = new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _afterMidnight },
        });

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var dialect = _store.Configuration.SqlDialect;
            await using var command = transaction.Connection.CreateCommand();

            command.Transaction = transaction;
            command.CommandText = $"UPDATE {dialect.QuoteForTableName(OrderConstants.CollectionName + "_" + nameof(OrderIndex), _store.Configuration.Schema)} SET {dialect.QuoteForColumnName(nameof(OrderIndex.BudgetCommittedUtc))} = NULL";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0m, await GetSpentThisMonthAsync());

        // Act: the step the upgrade asks for.
        await using (var session = _store.CreateSession())
        {
            await ResumableStepKit.RunToEndAsync(new UnpaidOrderBudgetsStep(session, NullLogger<UnpaidOrderBudgetsStep>.Instance));
        }

        // Assert
        Assert.Equal(30m, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// The orders migration adds the paid column without reading every order, so an order indexed before it has no paid
    /// time and counts by when it was made, as before, until it is saved again.
    /// </summary>
    [Fact]
    public async Task PaidOrdersIndexedBeforeThePaidColumn_CountByWhenTheyWereMade()
    {
        // Arrange
        await AddAsync(new Order { ItemId = "made-this-month", Status = OrderStatus.Paid, Total = 40m, CreatedUtc = _now.AddDays(-1), PaidUtc = _now.AddDays(-1) });
        await AddAsync(new Order { ItemId = "made-last-month", Status = OrderStatus.Paid, Total = 30m, CreatedUtc = _lastDayOfOctober, PaidUtc = _afterMidnight });

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var dialect = _store.Configuration.SqlDialect;
            await using var command = transaction.Connection.CreateCommand();

            command.Transaction = transaction;
            command.CommandText = $"UPDATE {dialect.QuoteForTableName(OrderConstants.CollectionName + "_" + nameof(OrderIndex), _store.Configuration.Schema)} SET {dialect.QuoteForColumnName(nameof(OrderIndex.PaidUtc))} = NULL";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(40m, spent);
    }

    /// <summary>
    /// Issue 1798: an order the store sent to pay, or that was sent for approval, goes back to unpaid when its checkout
    /// ends, and the hold its payment made kept counting against the budget for the rest of the month.
    /// </summary>
    [Theory]
    [InlineData("failed")]
    [InlineData("canceled")]
    [InlineData("expired")]
    public async Task AnOrderSentToPay_WhoseCheckoutEndsUnpaid_NoLongerCounts(string end)
    {
        // Arrange
        await AddAsync(HeldOrder("sent-to-pay", checkoutSessionId: "session-1", payingSessionId: "session-1"));
        Assert.Equal(30m, await GetSpentThisMonthAsync());

        // Act
        await EndCheckoutAsync("session-1", "sent-to-pay", end);

        // Assert: it can still be paid, and holds nothing until it is.
        await using var session = _store.CreateSession();
        var order = await new OrderStore(session).FindByIdAsync("sent-to-pay", TestContext.Current.CancellationToken);

        Assert.Equal(OrderStatus.Draft, order.Status);
        Assert.Equal(0m, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// A checkout ends in one tab while another tab of the same order saves it. Writing to the order then would meet that save:
    /// after a payment that failed the buyer would get an error instead of hearing that it was declined, and after a checkout
    /// that is canceled or expires the coupon and gift card holds let go in the same commit would stay.
    /// </summary>
    [Theory]
    [InlineData("failed")]
    [InlineData("canceled")]
    [InlineData("expired")]
    public async Task ACheckoutThatEnds_WhileAnotherTabSavesTheOrder_ChangesNothingOnIt(string end)
    {
        // Arrange: the first tab is paying, and the order is on the checkout of the second one.
        await AddAsync(HeldOrder("two-tabs", checkoutSessionId: "session-2", payingSessionId: "session-1"));

        // Act
        await EndCheckoutAsync("session-1", "two-tabs", end, meanwhile: async () =>
        {
            await using var otherTab = _store.CreateSession();
            var orders = new OrderStore(otherTab);
            var edited = await orders.FindByIdAsync("two-tabs", TestContext.Current.CancellationToken);

            edited.PurchaseOrderNumber = "PO-7";
            await orders.UpdateAsync(edited, TestContext.Current.CancellationToken);
            await otherTab.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        // Assert
        await using var session = _store.CreateSession();
        var order = await new OrderStore(session).FindByIdAsync("two-tabs", TestContext.Current.CancellationToken);

        Assert.Equal("PO-7", order.PurchaseOrderNumber);
        Assert.Equal(0m, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// A payment that is refused, such as one over the budget, has already made its checkout the one that is paying the order. An
    /// earlier checkout's hold doesn't become its hold: it counts exactly until the checkout that made it ends.
    /// </summary>
    [Theory]
    [InlineData("session-1", 0)]
    [InlineData("session-2", 30)]
    public async Task AnOrderOpenedAgain_WhosePaymentIsRefused_CountsOnlyUntilTheCheckoutThatHeldItEnds(string endedSessionId, int expected)
    {
        // Arrange
        _endedCheckouts.Add(endedSessionId);
        await AddAsync(HeldOrder("opened-again", checkoutSessionId: "session-2", payingSessionId: "session-2", holdingSessionId: "session-1"));

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(expected, spent);
    }

    /// <summary>
    /// The hold belongs to the checkout that made it. A second page of the same order that expires, whether
    /// it was opened before or after that payment began, doesn't let go of money that may still be taken.
    /// </summary>
    [Theory]
    [InlineData("session-1")]
    [InlineData("session-2")]
    public async Task ACheckoutThatExpires_WhileAnotherOneOfItsOrderIsPaying_LeavesTheHold(string orderSessionId)
    {
        // Arrange
        await AddAsync(HeldOrder("two-pages", orderSessionId, payingSessionId: "session-1"));

        // Act
        await EndCheckoutAsync("session-2", "two-pages", "expired");

        // Assert
        Assert.Equal(30m, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// An approval asked for this month covers what its order's payment held, so the order still counts after a payment of it
    /// ended.
    /// </summary>
    [Fact]
    public async Task AnApprovedOrder_CountsAfterItsPaymentEnded_WhenItWasAskedForThisMonth()
    {
        // Arrange
        var approved = HeldOrder("approved", checkoutSessionId: "session-1", payingSessionId: "session-1");
        approved.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 30m, Currency = "USD", RequestedUtc = _afterMidnight };
        var askedLastMonth = HeldOrder("asked-last-month", checkoutSessionId: "session-1", payingSessionId: "session-1");
        askedLastMonth.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 50m, Currency = "USD", RequestedUtc = _lastDayOfOctober };

        await AddAsync(approved);
        await AddAsync(askedLastMonth);
        Assert.Equal(80m, await GetSpentThisMonthAsync());

        // Act
        await EndCheckoutAsync("session-1", "approved", "expired");
        await EndCheckoutAsync("session-1", "asked-last-month", "expired");

        // Assert
        Assert.Equal(30m, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// A hold made before holds kept their checkout ends with the checkout whose payment began last.
    /// </summary>
    [Theory]
    [InlineData("session-1", 0)]
    [InlineData("session-2", 30)]
    public async Task AHoldThatDoesntSayWhichCheckoutMadeIt_EndsWithTheCheckoutThatWasPaying(string payingSessionId, int expected)
    {
        // Arrange
        var older = HeldOrder("older", checkoutSessionId: "session-1", payingSessionId);
        older.BudgetHold.CheckoutSessionId = null;
        await AddAsync(older);

        // Act
        await EndCheckoutAsync("session-1", "older", "expired");

        // Assert
        Assert.Equal(expected, await GetSpentThisMonthAsync());
    }

    /// <summary>
    /// Issue 1798: the paid orders were read 1,000 at most, so an account with more of them in a month spent past its
    /// budget unseen.
    /// </summary>
    [Fact]
    public async Task MoreThanAThousandPaidOrders_AllCount()
    {
        // Arrange
        await AddManyAsync(1001, i => new Order { ItemId = $"paid-{i}", Status = OrderStatus.Paid, Subtotal = 1m, Total = 1m, CreatedUtc = _now, PaidUtc = _now });

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(1001m, spent);
    }

    /// <summary>
    /// Issue 1798: unpaid orders asked for or held this month were read 1,000 at most too.
    /// </summary>
    [Fact]
    public async Task MoreThanAThousandHeldOrders_AllCount()
    {
        // Arrange
        await AddManyAsync(1001, i => new Order
        {
            ItemId = $"held-{i}",
            Status = OrderStatus.AwaitingPayment,
            Subtotal = 1m,
            CreatedUtc = _now,
            BudgetHold = new OrderBudgetHold { Amount = 1m, Currency = "USD", HeldUtc = _now },
        });

        // Act
        var spent = await GetSpentThisMonthAsync();

        // Assert
        Assert.Equal(1001m, spent);
    }

    /// <summary>
    /// The approvals an account's admin sees were looked for in the account's 200 newest unpaid orders, so an order waiting
    /// behind newer open checkouts was never shown.
    /// </summary>
    [Fact]
    public async Task AnApprovalBehindManyNewerUnpaidOrders_IsStillListed()
    {
        // Arrange
        await AddAsync(new Order
        {
            ItemId = "waiting",
            Status = OrderStatus.Draft,
            Subtotal = 40m,
            CreatedUtc = _now.AddDays(-2),
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, Amount = 40m, Currency = "USD", RequestedUtc = _now.AddDays(-2) },
        });
        await AddManyAsync(1001, i => new Order { ItemId = $"open-{i}", Status = OrderStatus.Draft, Subtotal = 5m, CreatedUtc = _now.AddMinutes(-i) });

        // Act
        await using var session = _store.CreateSession();
        var approvals = await BusinessAccountController.ListApprovalsAsync(new OrderStore(session), AccountId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("waiting", Assert.Single(approvals).ItemId);
    }

    // An order the store sent to pay, with a payment begun after midnight: in the checkout that is paying it, unless another one
    // made the hold.
    private static Order HeldOrder(string id, string checkoutSessionId, string payingSessionId, string holdingSessionId = null)
    {
        var order = new Order
        {
            ItemId = id,
            OrderNumber = id,
            Status = OrderStatus.AwaitingPayment,
            CheckoutSessionId = checkoutSessionId,
            Subtotal = 30m,
            CreatedUtc = _afterMidnight,
            Invoice = new OrderInvoice { CreatedBy = "Store", SentUtc = _afterMidnight },
            BudgetHold = new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _afterMidnight, CheckoutSessionId = holdingSessionId ?? payingSessionId },
        };

        order.Put(new CheckoutPaymentHold { SessionId = payingSessionId, HeldUtc = _afterMidnight });

        return order;
    }

    // Ends an order's checkout as the engine does: it has ended before anyone hears of it, every handler hears of it, in the
    // order their features register them, and what they changed is committed once.
    private async Task EndCheckoutAsync(string sessionId, string orderId, string end, Func<Task> meanwhile = null)
    {
        _endedCheckouts.Add(sessionId);

        await using var session = _store.CreateSession();
        await using var services = CreateServices(session);

        var flow = new CheckoutFlow(new CheckoutSession { SessionId = sessionId, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = orderId });

        foreach (var handler in services.GetServices<ICheckoutHandler>())
        {
            await (end switch
            {
                "failed" => handler.FailedAsync(new CheckoutFlowFailedContext(flow)),
                "canceled" => handler.CanceledAsync(new CheckoutFlowCanceledContext(flow, "The buyer left.")),
                _ => handler.ExpiredAsync(new CheckoutFlowExpiredContext(flow)),
            });
        }

        if (meanwhile is not null)
        {
            await meanwhile();
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task AddManyAsync(int count, Func<int, Order> create)
    {
        await using var session = _store.CreateSession();
        var orders = new OrderStore(session);

        for (var i = 0; i < count; i++)
        {
            var order = create(i);

            order.AccountId = AccountId;
            order.Currency = "USD";
            await orders.CreateAsync(order, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task AddAsync(Order order)
    {
        order.AccountId = AccountId;
        order.Currency = "USD";
        order.Subtotal = order.Subtotal == 0m ? order.Total ?? 0m : order.Subtotal;

        await using var session = _store.CreateSession();
        await new OrderStore(session).CreateAsync(order, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<decimal> GetSpentThisMonthAsync()
    {
        await using var session = _store.CreateSession();
        await using var services = CreateServices(session);

        return (await services.GetRequiredService<B2BApprovalService>().GetSpentThisMonthAsync(TestB2BAccounts.Create(id: AccountId), "USD", cancellationToken: TestContext.Current.CancellationToken)).Amount;
    }

    // The B2B services over the real order store, and the checkout handlers of the Orders and Accounts B2B features.
    private ServiceProvider CreateServices(global::YesSql.ISession session)
    {
        var checkouts = new Mock<ILiveCheckoutLookup>();
        checkouts.Setup(lookup => lookup.ListEndedSessionIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => [.. ids.Intersect(_endedCheckouts)]);
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<IOrderStore>(new OrderStore(session))
            .AddSingleton(Mock.Of<IOrderService>())
            .AddSingleton(Mock.Of<ITransactionStore>())
            .AddSingleton(Mock.Of<IPaymentAttemptStore>())
            .AddSingleton(Mock.Of<ICheckoutTenderLedger>())
            .AddSingleton<KeptOrderMoneyService>()
            .AddSingleton(Mock.Of<IOrderLinkService>())
            .AddSingleton(siteService.Object)
            .AddSingleton<ICommerceEmailSender>(CommerceEmailSenders.Create(new ServiceCollection().BuildServiceProvider()))
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == _now))
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(Mock.Of<IShopperCurrency>())
            .AddSingleton(Mock.Of<IHttpContextAccessor>())
            .AddSingleton(Mock.Of<LinkGenerator>())
            .AddSingleton(Mock.Of<ICartStore>())
            .AddSingleton(checkouts.Object)
            .AddSingleton(Mock.Of<ICheckoutPaymentProviderResolver>())
            .AddSingleton(new B2BAccountService(Mock.Of<IB2BAccountStore>(), new HttpContextAccessor()))
            .AddSingleton<B2BCheckoutStepService>()
            .AddSingleton<B2BApprovalService>()
            .AddSingleton<ICheckoutHandler, OrderCheckoutHandler>()
            .AddSingleton<ICheckoutHandler, B2BCheckoutHandler>()
            .BuildServiceProvider();
    }
}
