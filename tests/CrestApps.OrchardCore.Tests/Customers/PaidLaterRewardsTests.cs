using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Handlers;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// An order paid later (Pay Later, a bank transfer) is marked paid when it is placed. Its buyer earns points, and the
/// customer who referred them is rewarded, only once the money is in, and once for it.
/// </summary>
public sealed class PaidLaterRewardsTests
{
    private static readonly DateTime _now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryOrderStore _orders = new();
    private readonly InMemoryCustomerStore _customers = new();
    private readonly List<LoyaltyAccount> _accounts = [];
    private readonly ReferralProfile _profile = new() { CustomerId = "referrer", Code = "K7PQ2MXA" };

    public PaidLaterRewardsTests()
    {
        _customers.Customers.Add(new Customer { ItemId = "buyer", UserId = "user-1", Email = "ben@example.test" });
        _customers.Customers.Add(new Customer { ItemId = "referrer", UserId = "user-2", Email = "ana@example.test" });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOrder_GivesPointsAndTheReferralReward_OnceItsMoneyIsIn(bool paidLater)
    {
        // Arrange
        var order = AddOrder("order-1", _now, paidLater);

        // Act
        await RaiseAsync((handler, context) => handler.PaidAsync(context, TestContext.Current.CancellationToken), order);
        var whilePlaced = (Points("buyer"), Points("referrer"));

        if (paidLater)
        {
            order.PaymentSettledUtc = _now.AddDays(20);
            await RaiseAsync((handler, context) => handler.PaymentSettledAsync(context, TestContext.Current.CancellationToken), order);
        }

        // Assert
        Assert.Equal(paidLater ? (0, 0) : (50, 500), whilePlaced);
        Assert.Equal((50, 500), (Points("buyer"), Points("referrer")));
        Assert.Single(_profile.Referrals);
    }

    [Fact]
    public async Task ATestPayment_OnALiveStore_RewardsNobody()
    {
        // Arrange
        var order = AddOrder("order-1", _now, paidLater: false);
        order.IsTestPayment = true;

        // Act
        await RaiseAsync((handler, context) => handler.PaidAsync(context, TestContext.Current.CancellationToken), order);

        // Assert
        Assert.Equal((0, 0), (Points("buyer"), Points("referrer")));
    }

    [Fact]
    public async Task AnOrderPaidLater_ThatWasPartlyRefundedWhileOwed_EarnsPointsForTheRest()
    {
        // Arrange: half of the order was given back before the rest was paid.
        var order = AddOrder("order-1", _now, paidLater: true);
        order.Refunds = [new OrderRefund { RefundId = "r1", Amount = 25m }];
        order.PaymentSettledUtc = _now.AddDays(20);

        // Act
        await RaiseAsync((handler, context) => handler.PaymentSettledAsync(context, TestContext.Current.CancellationToken), order);

        // Assert
        Assert.Equal(25, Points("buyer"));

        // Act: the other half is given back after the order was paid, in two refunds.
        await RefundAsync(order, 10m);
        var afterPart = Points("buyer");
        await RefundAsync(order, 15m);

        // Assert: a fully refunded order leaves no points.
        Assert.Equal((15, 0), (afterPart, Points("buyer")));
    }

    [Fact]
    public async Task AnOrderRefundedInParts_LosesAMatchingShareEachTime_AndEveryPointInTheEnd()
    {
        // Arrange
        var order = AddOrder("order-1", _now, paidLater: false);
        await RaiseAsync((handler, context) => handler.PaidAsync(context, TestContext.Current.CancellationToken), order);
        var points = new List<int>();

        // Act
        foreach (var amount in new[] { 12.5m, 12.5m, 25m })
        {
            await RefundAsync(order, amount);
            points.Add(Points("buyer"));
        }

        // Assert
        Assert.Equal([37, 25, 0], points);
    }

    [Theory]
    [InlineData(1, 500)]
    [InlineData(-1, 0)]
    public async Task AFriendsOrderPaidLater_CountsAsTheirFirst_WhenTheOtherOneCameAfterIt(int otherOrderDays, int reward)
    {
        // Arrange: the friend has another paid order by the time the money for this one arrives.
        var order = AddOrder("order-1", _now, paidLater: true);
        AddOrder("order-2", _now.AddDays(otherOrderDays), paidLater: false);
        order.PaymentSettledUtc = _now.AddDays(20);

        // Act
        await RaiseAsync((handler, context) => handler.PaymentSettledAsync(context, TestContext.Current.CancellationToken), order);

        // Assert
        Assert.Equal(reward, Points("referrer"));
    }

    // Refunds as the order service does: the refund is on the order when the handlers hear of it.
    private Task RefundAsync(Order order, decimal amount)
    {
        var refund = new OrderRefund { RefundId = "refund-" + (order.Refunds?.Count ?? 0), Amount = amount };
        order.Refunds = [.. order.Refunds ?? [], refund];

        return RunAsync(services => services.GetRequiredService<LoyaltyOrderEventHandler>().RefundedAsync(new OrderRefundedContext(order, refund), TestContext.Current.CancellationToken));
    }

    private int Points(string customerId)
        => _accounts.FirstOrDefault(account => account.CustomerId == customerId)?.Points ?? 0;

    private Order AddOrder(string id, DateTime placedUtc, bool paidLater)
    {
        var order = new Order
        {
            ItemId = id,
            OrderNumber = id,
            CheckoutSessionId = "session-" + id,
            Status = OrderStatus.Paid,
            UserId = "user-1",
            CustomerEmail = "ben@example.test",
            CustomerName = "Ben Lee",
            Currency = "USD",
            Subtotal = 50m,
            Total = 50m,
            CreatedUtc = placedUtc,
            PaidUtc = placedUtc,
            PaymentDeferred = paidLater,
        };

        _orders.Orders.Add(order);

        return order;
    }

    // Raises an order event as a request does: what the handlers defer runs once the request's scope ended.
    private Task RaiseAsync(Func<IOrderEventHandler, OrderPaidContext, Task> raise, Order order)
        => RunAsync(async services =>
        {
            await raise(services.GetRequiredService<LoyaltyOrderEventHandler>(), new OrderPaidContext(order));
            await raise(services.GetRequiredService<ReferralOrderEventHandler>(), new OrderPaidContext(order));
        });

    private async Task RunAsync(Func<IServiceProvider, Task> run)
    {
        ShellContext shellContext = null;
        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shellContext));

        await using var services = BuildServices(shellHost.Object);
        shellContext = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services, IsActivated = true };

        await new ShellScope(shellContext).UsingAsync(scope => run(scope.ServiceProvider), activateShell: false);
    }

    private ServiceProvider BuildServices(IShellHost shellHost)
    {
        var site = new SiteSettings();
        site.Put(new LoyaltySettings { PointsPerUnit = 1m });
        site.Put(new ReferralSettings { RewardKind = ReferralRewardKind.Points, RewardPoints = 500 });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var accounts = new Mock<ILoyaltyStore>();
        accounts.Setup(store => store.FindByCustomerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string customerId, CancellationToken _) => _accounts.FirstOrDefault(account => account.CustomerId == customerId));
        accounts.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _accounts.FirstOrDefault(account => account.ItemId == id));
        accounts.Setup(store => store.CreateAsync(It.IsAny<LoyaltyAccount>(), It.IsAny<CancellationToken>()))
            .Callback((LoyaltyAccount account, CancellationToken _) => _accounts.Add(account))
            .Returns(ValueTask.CompletedTask);

        var referrals = new Mock<IReferralStore>();
        referrals.Setup(store => store.FindByCodeAsync(_profile.Code, It.IsAny<CancellationToken>())).ReturnsAsync(_profile);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) =>
            {
                var session = new CheckoutSession { SessionId = id };
                session.Put(new CheckoutReferral { Code = _profile.Code });

                return session;
            });

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(shellHost)
            .AddSingleton<IOrderStore>(_orders)
            .AddSingleton<ICustomerStore>(_customers)
            .AddSingleton(accounts.Object)
            .AddSingleton(referrals.Object)
            .AddSingleton(sessions.Object)
            .AddSingleton(siteService.Object)
            .AddSingleton(Mock.Of<YesSqlSession>())
            .AddSingleton(Mock.Of<IOrderService>())
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == _now))
            .AddSingleton<IDistributedLock>(new FakeDistributedLock())
            .AddSingleton<IStringLocalizer<LoyaltyService>>(new PassThroughStringLocalizer<LoyaltyService>())
            .AddSingleton<IStringLocalizer<LoyaltyOrderEventHandler>>(new PassThroughStringLocalizer<LoyaltyOrderEventHandler>())
            .AddSingleton<IStringLocalizer<ReferralOrderEventHandler>>(new PassThroughStringLocalizer<ReferralOrderEventHandler>())
            .AddScoped<LoyaltyService>()
            .AddScoped<LoyaltyOrderEventHandler>()
            .AddScoped<ReferralOrderEventHandler>()
            .BuildServiceProvider();
    }
}
