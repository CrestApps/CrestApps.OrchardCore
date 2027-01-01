using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using Xunit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// An order's pay link opened on two devices starts two checkouts of the same order. Only one of them may take the
/// money: the other is refused while the first payment may still go through, and once the order is paid.
/// </summary>
public sealed class OrderPaymentGateTests
{
    private static readonly DateTime _now = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly Order _order = new()
    {
        ItemId = "order-1",
        Status = OrderStatus.AwaitingPayment,
        Currency = "USD",
        CreatedUtc = OrderCurrencyFixture.OrderedUtc,
        Lines = [OrderCurrencyFixture.NewLine("changed")],
    };
    private readonly OrderCurrencyFixture _currencies = new();
    private readonly InMemoryCheckoutSessionStore _sessions;
    private readonly InMemoryPaymentAttemptStore _attempts;
    private readonly TestClock _clock = new(_now);

    public OrderPaymentGateTests()
    {
        _sessions = _currencies.Checkouts;
        _attempts = _currencies.Payments;
        _sessions.Seed(Session("session-a"));
        _sessions.Seed(Session("session-b"));
    }

    [Fact]
    public async Task ASecondCheckoutOfTheOrder_IsRefused_WhileTheFirstPaymentMayStillGoThrough()
    {
        // Arrange
        var gate = CreateGate();
        var first = await ContextAsync("session-a");

        await gate.BeginningAsync(first, TestContext.Current.CancellationToken);
        await _attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-a",
            SessionId = "session-a",
            ObligationId = CheckoutObligations.OneTime,
            ProviderKey = "card",
            State = PaymentAttemptState.Pending,
            CreatedUtc = _now,
        }, TestContext.Current.CancellationToken);

        var second = await ContextAsync("session-b");

        // Act
        await gate.BeginningAsync(second, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(first.IsRefused);
        Assert.True(second.IsRefused);
    }

    [Fact]
    public async Task ACheckoutOfAnOrderAlreadyPaid_IsRefused()
    {
        // Arrange
        _order.Status = OrderStatus.Paid;
        var context = await ContextAsync("session-b");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.IsRefused);
    }

    /// <summary>
    /// A payment page opened before the store canceled the order stays open in the buyer's browser. A payment there made the
    /// canceled order paid. One that only its checkout ended, or a newer order of the cart replaced, may still be paid.
    /// </summary>
    [Theory]
    [InlineData(OrderCancelReason.CanceledByStore, true)]
    [InlineData(OrderCancelReason.Declined, true)]
    [InlineData(OrderCancelReason.Rejected, true)]
    [InlineData(OrderCancelReason.Replaced, false)]
    [InlineData(OrderCancelReason.CheckoutExpired, false)]
    public async Task AnOlderCheckoutOfACanceledOrder_IsRefused_WhenSomebodyEndedTheOrder(OrderCancelReason reason, bool isRefused)
    {
        // Arrange
        _order.Status = OrderStatus.Canceled;
        _order.CancelReason = reason;
        var context = await ContextAsync("session-a");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isRefused, context.IsRefused);
    }

    [Fact]
    public async Task TheSameCheckout_MayBeginAgain()
    {
        // Arrange
        var gate = CreateGate();
        await gate.BeginningAsync(await ContextAsync("session-a"), TestContext.Current.CancellationToken);

        var again = await ContextAsync("session-a");

        // Act
        await gate.BeginningAsync(again, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(again.IsRefused);
    }

    /// <summary>
    /// The amounts of an order without a currency would be charged as the same number of the store's. Its buyer reads what to
    /// do, and staff find it under Payment issues when they can do something about it.
    /// </summary>
    [Theory]
    [InlineData("sent by the store", "Contact the store", false, 1)]
    [InlineData("the buyer's own", "Check out again", true, 1)]
    [InlineData("an agent's", "Check out again", true, 1)]
    [InlineData("a register's", "ring it up again", false, 0)]
    public async Task AnOrderWithoutACurrency_IsNotCharged(string kind, string refusal, bool requiresNewCheckout, int issues)
    {
        // Arrange
        _order.Currency = null;
        _order.Invoice = kind == "sent by the store" ? new OrderInvoice() : null;
        _order.Channel = kind switch { "an agent's" => OrderChannels.Agent, "a register's" => OrderChannels.PointOfSale, _ => null };
        var gate = CreateGate();
        var context = await ContextAsync("session-a");

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(await ContextAsync("session-b"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(refusal, context.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(requiresNewCheckout, context.RequiresNewCheckout);
        Assert.Equal(issues, _currencies.Issues.Count);
    }

    /// <summary>
    /// A buyer who pays before the update reached their order isn't turned away when its currency is on record and the
    /// checkout bills it. One that bills another tells them to open the order again.
    /// </summary>
    [Theory]
    [InlineData("EUR", null)]
    [InlineData("CAD", "Open the order again")]
    public async Task AnOrderWhoseCurrencyIsOnRecord_GetsItBeforeItIsPaid(string billed, string refusal)
    {
        // Arrange
        _order.Currency = null;
        _order.Invoice = new OrderInvoice();
        _order.Lines = [OrderCurrencyFixture.NewLine("blanket")];
        _currencies.AddCheckout(billed, "opened-before");
        var context = await ContextAsync("opened-before");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("EUR", _order.Currency);
        Assert.Equal(refusal is not null, context.IsRefused);
        Assert.Contains(refusal ?? string.Empty, context.ErrorMessage ?? string.Empty, StringComparison.Ordinal);
        Assert.Empty(_currencies.Issues);
    }

    /// <summary>
    /// A payment page opened before the update bills the store's currency, while the order now has its products'.
    /// </summary>
    [Theory]
    [InlineData("USD", false)]
    [InlineData("usd", false)]
    [InlineData("CAD", true)]
    public async Task ACheckout_ThatBillsAnotherCurrencyThanTheOrders_IsRefused(string billed, bool isRefused)
    {
        // Arrange
        _currencies.AddCheckout(billed, "opened-before");
        var context = await ContextAsync("opened-before");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((isRefused, isRefused), (context.IsRefused, context.RequiresNewCheckout));
        Assert.Empty(_currencies.Issues);
    }

    /// <summary>
    /// A register sale the buyer already handed cash or a gift card over for is finished in what its till showed. Online, a
    /// gift card is only chosen until the order is paid, so nothing was taken.
    /// </summary>
    [Theory]
    [InlineData(OrderChannels.PointOfSale, 5, false)]
    [InlineData(OrderChannels.PointOfSale, 0, true)]
    [InlineData(OrderChannels.Draft, 5, true)]
    public async Task ARegisterSaleWithoutACurrency_IsFinished_OnceSomethingWasTakenForIt(string channel, int taken, bool isRefused)
    {
        // Arrange
        _order.Currency = null;
        _order.Channel = channel;
        _currencies.AddCheckout("CAD", "rung-up").Put(new CheckoutInvoice { Currency = "CAD", Tenders = [new TenderLine { ProviderKey = "cash", Amount = taken }] });
        var context = await ContextAsync("rung-up");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isRefused, context.IsRefused);
    }

    /// <summary>
    /// A payment on its way in another checkout gives the order its currency, so there is nothing for staff to check.
    /// </summary>
    [Fact]
    public async Task AnOrderBeingPaidInAnotherCheckout_IsNotListed()
    {
        // Arrange
        _order.Currency = null;
        _order.Invoice = new OrderInvoice();
        await _currencies.AddPaymentAsync("CAD", sessionId: "session-a", isSettling: true);
        var context = await ContextAsync("session-b");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("already started on another page", context.ErrorMessage, StringComparison.Ordinal);
        Assert.False(context.RequiresNewCheckout);
        Assert.Empty(_currencies.Issues);
    }

    /// <summary>
    /// A payment that may take the money when the update runs is finished in the checkout it began in. A card form the buyer
    /// only opened, and left, lets no new payment begin there.
    /// </summary>
    [Theory]
    [InlineData(true, PaymentAttemptState.Pending, false)]
    [InlineData(false, PaymentAttemptState.Pending, true)]
    [InlineData(false, PaymentAttemptState.Failed, true)]
    public async Task APaymentInFlight_IsFinished_WhateverTheOrdersCurrency(bool isSettling, PaymentAttemptState state, bool isRefused)
    {
        // Arrange
        _order.Currency = null;
        await _currencies.AddPaymentAsync("CAD", state, "session-a", isSettling);
        var context = await ContextAsync("session-a");

        // Act
        await CreateGate().BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isRefused, context.IsRefused);
    }

    private OrderPaymentGate CreateGate()
    {
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_order);

        var distributedLock = new LocalLock(NullLogger<LocalLock>.Instance);
        var holds = new CheckoutPaymentHoldService(_attempts, _sessions, Mock.Of<ICheckoutPaymentReleaseService>(), distributedLock, _clock);

        return new OrderPaymentGate(orders.Object, holds, distributedLock, Mock.Of<ISession>(), _currencies.Create(), _currencies.CreateIssues(), new PassThroughStringLocalizer<OrderPaymentGate>());
    }

    private async Task<CheckoutPaymentBeginningContext> ContextAsync(string sessionId)
        => new(new CheckoutFlow(await _sessions.GetAsync(sessionId, TestContext.Current.CancellationToken)), "card");

    private static CheckoutSession Session(string sessionId)
        => new()
        {
            SessionId = sessionId,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            Status = CheckoutSessionStatus.Pending,
            Currency = "USD",
        };
}
