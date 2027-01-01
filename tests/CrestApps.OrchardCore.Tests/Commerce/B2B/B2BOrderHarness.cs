using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// An account with an admin and two buyers and another account, whose orders are held in memory and paid through the gate
/// the checkout runs, with the checkout's own payment holds.
/// </summary>
internal sealed class B2BOrderHarness
{
    private const string AccountId = "account-1";
    private const string OtherAccountId = "account-2";

    private readonly List<Order> _orders = [];
    private readonly InMemoryCheckoutSessionStore _sessions = new();
    private readonly InMemoryPaymentAttemptStore _attempts = new();
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly ServiceProvider _services;
    private readonly B2BAccount _account;

    public B2BOrderHarness(Action<B2BAccountPart> configure, decimal? euroRate = null)
    {
        var account = _account = TestB2BAccounts.Create(
            id: AccountId,
            configure: configure,
            members:
            [
                new AccountMember { UserId = "admin-1", Role = AccountMemberRole.Admin },
                new AccountMember { UserId = "buyer-a", UserName = "ana", Role = AccountMemberRole.Member },
                new AccountMember { UserId = "buyer-b", UserName = "ben", Role = AccountMemberRole.Member },
            ]);
        var other = TestB2BAccounts.Create(id: OtherAccountId, members: [new AccountMember { UserId = "other-buyer", Role = AccountMemberRole.Admin }]);

        var accounts = new Mock<IB2BAccountStore>();
        accounts.Setup(store => store.FindByBuyerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => new[] { account, other }.FirstOrDefault(entry => entry.FindBuyer(userId) is not null));
        accounts.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new[] { account, other }.FirstOrDefault(entry => entry.AccountId == id));

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(Order(id)));
        orders.Setup(store => store.PageAsync(It.IsAny<OrderQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderQuery query, int _, int _, CancellationToken _) => Page(query));

        var checkouts = new Mock<ILiveCheckoutLookup>();
        checkouts.Setup(lookup => lookup.ListEndedSessionIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        checkouts.Setup(lookup => lookup.MayStillTakeMoneyAsync(It.IsAny<CheckoutPaymentHold>(), It.IsAny<CancellationToken>()))
            .Returns(async (CheckoutPaymentHold hold, CancellationToken cancellationToken) => await CheckoutPaymentHoldStates.GetAsync(
                hold,
                (await _sessions.GetAsync(hold.SessionId, cancellationToken))?.Status,
                _attempts,
                _lock,
                DateTime.UtcNow,
                cancellationToken: cancellationToken) != CheckoutPaymentHoldState.Free);

        checkouts.Setup(lookup => lookup.FindOwnerIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string id, CancellationToken cancellationToken) => (await _sessions.GetAsync(id, cancellationToken))?.OwnerId);

        var currency = new Mock<IShopperCurrency>();
        currency.Setup(value => value.ConvertAsync(It.IsAny<decimal>(), "EUR", "USD", false, It.IsAny<CancellationToken>()))
            .Returns((decimal amount, string _, string _, bool _, CancellationToken _) => ValueTask.FromResult(euroRate is { } rate ? amount * rate : (decimal?)null));

        var transactions = new Mock<ITransactionStore>();
        transactions.Setup(store => store.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, int _, TransactionQuery query, CancellationToken _) =>
            {
                Transaction[] entries = [.. Transactions.Where(transaction => transaction.ReferenceId == query.ReferenceId)];

                return new PageResult<Transaction> { Count = entries.Length, Entries = entries };
            });

        transactions.Setup(store => store.GetByCheckoutSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => [.. Transactions.Where(transaction => transaction.CheckoutSessionId == id)]);
        transactions.Setup(store => store.GetByParentReferenceAsync(CheckoutReferenceTypes.Order, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string id, CancellationToken _) => [.. Transactions.Where(transaction => transaction.ParentReferenceId == id)]);

        var links = new Mock<IOrderLinkService>();
        links.Setup(service => service.CreatePayUrlAsync(It.IsAny<Order>())).ReturnsAsync((Order order) => "https://store.example/pay/" + order.ItemId);

        var tenders = new Mock<ICheckoutTenderLedger>();
        tenders.Setup(ledger => ledger.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string sessionId, CancellationToken _) => [.. TenderHolds.Where(hold => hold.SessionId == sessionId && hold.Amount > hold.ReturnedAmount)]);

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        _services = new ServiceCollection()
            .AddSingleton(orders.Object)
            .AddSingleton(checkouts.Object)
            .AddSingleton(OrderService.Object)
            .AddSingleton(siteService.Object)
            .AddSingleton<ICommerceEmailSender>(CommerceEmailSenders.Create(new ServiceCollection().BuildServiceProvider()))
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow))
            .AddSingleton(currency.Object)
            .AddSingleton(Mock.Of<IHttpContextAccessor>())
            .AddSingleton(Mock.Of<LinkGenerator>())
            .AddSingleton(Session.Object)
            .AddSingleton<IDistributedLock>(_lock)
            .AddSingleton(transactions.Object)
            .AddSingleton<IPaymentAttemptStore>(_attempts)
            .AddSingleton(new B2BAccountService(accounts.Object, new HttpContextAccessor()))
            .AddSingleton(tenders.Object)
            .AddSingleton(accounts.Object)
            .AddSingleton(Mock.Of<ITransactionManager>())
            .AddSingleton(Mock.Of<ITransactionCommandService>())
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<ICheckoutTenderProvider, AccountTermsTenderProvider>()
            .AddSingleton<KeptOrderMoneyService>()
            .AddSingleton(links.Object)
            .AddSingleton<B2BApprovalService>()
            .AddSingleton<AccountTermsService>()
            .AddSingleton<B2BCheckoutStepService>()
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .BuildServiceProvider();
    }

    public AccountTermsService Terms
        => _services.GetRequiredService<AccountTermsService>();

    public B2BApprovalService Approvals
        => _services.GetRequiredService<B2BApprovalService>();

    public B2BCheckoutStepService Step
        => _services.GetRequiredService<B2BCheckoutStepService>();

    /// <summary>
    /// Gets the ledger: what was owed and paid for the orders.
    /// </summary>
    public List<Transaction> Transactions { get; } = [];

    public Mock<IOrderService> OrderService { get; } = new();

    public Mock<global::YesSql.ISession> Session { get; } = new();

    /// <summary>
    /// Gets what the checkouts took off balances, such as the account's terms and gift cards.
    /// </summary>
    public List<CheckoutTenderHold> TenderHolds { get; } = [];

    public void Add(Order order)
    {
        order.AccountId ??= AccountId;
        order.Currency ??= "USD";
        order.CreatedUtc = DateTime.UtcNow;
        _orders.Add(order);
    }

    public Order Order(string id)
        => _orders.FirstOrDefault(order => order.ItemId == id);

    public void Cancel(string id, OrderCancelReason reason)
    {
        var order = Order(id);

        order.Status = OrderStatus.Canceled;
        order.CancelReason = reason;
        order.CanceledUtc = DateTime.UtcNow;
    }

    // The checkout of a buyer's order, opened by them.
    public CheckoutSession Checkout(string orderId, string buyerId, decimal total, string currency = "USD")
        => CheckoutBy(orderId, buyerId, total, buyerId, currency);

    // The checkout of a buyer's order, opened by someone who is signed in or, with no payer, a guest.
    public CheckoutSession CheckoutBy(string orderId, string buyerId, decimal total, string payerId, string currency = "USD")
    {
        Add(new Order { ItemId = orderId, UserId = buyerId, Status = OrderStatus.AwaitingPayment, Currency = currency, Subtotal = total, CheckoutSessionId = "session-" + orderId });

        return CheckoutAgain(orderId, total, payerId, currency, "session-" + orderId);
    }

    // Another checkout of an order that was added, opened by someone who is signed in or, with no payer, a guest.
    public CheckoutSession CheckoutAgain(string orderId, decimal total, string payerId, string currency = "USD", string sessionId = null)
    {
        var session = new CheckoutSession
        {
            SessionId = sessionId ?? $"session-{orderId}-{payerId}",
            OwnerId = payerId,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = orderId,
            Status = CheckoutSessionStatus.Pending,
        };

        session.Put(new CheckoutInvoice { Currency = currency, GrandTotal = total });
        _sessions.Seed(session);

        return session;
    }

    public async Task AddReturnedPaymentAsync(string attemptId, decimal amount)
        => await _attempts.CreateAsync(new PaymentAttempt { ItemId = attemptId, ProviderKey = "bank", State = PaymentAttemptState.Returned, ConfirmedAmount = amount });

    public async Task AddAttemptAsync(CheckoutSession session, PaymentAttemptState state)
        => await _attempts.CreateAsync(new PaymentAttempt { ItemId = "attempt-" + session.SessionId, SessionId = session.SessionId, ProviderKey = "card", State = state });

    // An admin of the account decides about an order that waits for its approval.
    public Task<bool> DecideAsync(Order order, bool approve, string adminName, string note, CancellationToken cancellationToken)
        => Approvals.DecideAsync(_account, order, approve, adminName, note, cancellationToken);

    public Task<B2BMonthSpending> GetSpentAsync()
        => _services.GetRequiredService<B2BApprovalService>().GetSpentThisMonthAsync(_account, "USD", cancellationToken: TestContext.Current.CancellationToken);

    public async Task<CheckoutPaymentBeginningContext> BeginPaymentAsync(CheckoutSession session)
    {
        var gate = ActivatorUtilities.CreateInstance<B2BApprovalPaymentGate>(_services);
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(session), "card");

        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        return context;
    }

    // Opens the checkout's flow, as starting it does.
    public Task ActivateAsync(CheckoutSession session)
        => ActivatorUtilities.CreateInstance<B2BCheckoutHandler>(_services).ActivatingAsync(new CheckoutFlowActivatingContext(session));

    // Loads the checkout, as each of its pages does.
    public Task LoadAsync(CheckoutSession session)
        => ActivatorUtilities.CreateInstance<B2BCheckoutHandler>(_services).InitializingAsync(new CheckoutFlowInitializingContext(new CheckoutFlow(session)));

    // Loads the checkout as saving a step or paying does: again, while that request holds the checkout's lock.
    public async Task LoadLockedAsync(CheckoutSession session)
    {
        var (locker, locked) = await _lock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + session.SessionId, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));

        Assert.True(locked);

        await using (locker)
        {
            await LoadAsync(session);
        }
    }

    // Completes the checkout's flow, as the engine does once it is paid.
    public Task CompleteAsync(CheckoutSession session)
        => ActivatorUtilities.CreateInstance<B2BCheckoutHandler>(_services).CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

    private (int Count, IReadOnlyList<Order> Orders) Page(OrderQuery query)
    {
        Order[] matches = [.. _orders.Where(order =>
            (query.AccountId is null || order.AccountId == query.AccountId) &&
            (query.Statuses is not { Count: > 0 } || query.Statuses.Contains(order.Status)) &&
            (query.PaidOnOrAfter is null || (order.PaidUtc ?? order.CreatedUtc) >= query.PaidOnOrAfter) &&
            (query.BudgetCommittedOnOrAfter is null || (order.BudgetHold?.HeldUtc ?? order.Approval?.RequestedUtc) >= query.BudgetCommittedOnOrAfter))];

        return (matches.Length, matches);
    }
}
