using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// A saved draft keeps its currency while one of its products is sold in it, whichever market staff change it from. A document
/// another module made for the draft, such as an invoice, holds it to its currency, whatever its products are sold in.
/// </summary>
public sealed class DraftOrderCurrencyTests
{
    [Theory]
    [InlineData("saved", "EUR", null, null, "EUR")]
    [InlineData("new", "EUR", null, null, "EUR")]
    [InlineData("saved", "GBP", null, null, "GBP")]
    [InlineData("new", "USD", null, null, "USD")]
    [InlineData("new", "GBP", " gbp ", null, "GBP")]
    [InlineData("new", "EUR", "", null, "EUR")]
    [InlineData("new", "USD", null, "GBP", "GBP")]
    [InlineData("saved", "EUR", "EUR", "GBP", "GBP")]
    public async Task ADraft_KeepsItsCurrency_WhileAProductIsSoldInIt_OrADocumentHoldsItToIt(string lineId, string soldIn, string shownIn, string documentCurrency, string expected)
    {
        // Arrange: a draft saved in euros with a blanket, changed where the staff member's browser is in a market in dollars.
        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
            {
                Cart = cart,
                Currency = (cart.KeepsCurrency ? cart.Currency : "USD") ?? soldIn,
                Lines = [new CartLinePricing { Line = cart.Lines[0], Price = new PriceResult(12.5m, soldIn, 1) }],
            });
        var documents = new Mock<IOrderDocumentSender>();
        documents
            .Setup(sender => sender.GetCurrencyAsync(It.Is<Order>(order => order.ItemId == "order-1"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(documentCurrency);
        var services = new ServiceCollection().AddSingleton(documents.Object).BuildServiceProvider();
        var service = new DraftOrderService(carts.Object, null, null, null, null, services, null, new StubClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)), new PassThroughStringLocalizer<DraftOrderService>(), null);
        var draft = new Order { ItemId = "order-1", Currency = "EUR", Lines = [new OrderLine { LineId = "saved", ContentItemId = "blanket", Quantity = 1 }] };
        var input = new DraftOrderInput { ShownCurrency = shownIn, Lines = [new DraftOrderLineInput(lineId, "blanket", VariantId: null, Quantity: 1)] };

        // Act
        var pricing = await service.PriceAsync(input, draft.CartId, draft.Currency, draft, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, pricing.Currency);
    }

    /// <summary>
    /// A draft that moves to another currency isn't saved before staff were shown it in that one, whether it was saved before
    /// or not: a price they set, or a buyer was quoted, would become the same number of it.
    /// </summary>
    [Theory]
    [InlineData("EUR", null, true)]
    [InlineData("EUR", "EUR", true)]
    [InlineData(null, "EUR", true)]
    [InlineData("EUR", "USD", false)]
    [InlineData("USD", null, false)]
    [InlineData(null, null, false)]
    public void ADraftThatMovesToAnotherCurrency_HasToBeChecked(string savedIn, string shownIn, bool expected)
    {
        // Arrange: the order's items are all priced in dollars now.
        var service = new DraftOrderService(null, null, null, null, null, null, null, null, new PassThroughStringLocalizer<DraftOrderService>(), null);

        // Act
        var problem = service.GetCurrencyProblem(new DraftOrderInput { ShownCurrency = shownIn }, savedIn is null ? null : new Order { Currency = savedIn }, new CartPricing { Currency = "USD" });

        // Assert
        Assert.Equal(expected ? "This order was in EUR and is now in USD. Check its prices, then save it." : null, problem);
    }

    /// <summary>
    /// New lines a handler refuses, such as stock running short, change nothing of the draft, its currency included.
    /// </summary>
    [Fact]
    public async Task ADraftWhoseNewLinesAreRefused_StaysAsItWas()
    {
        // Arrange
        var saved = new OrderLine { LineId = "saved", ContentItemId = "blanket", Quantity = 1, UnitPrice = 20m, LineTotal = 20m };
        var draft = new Order { ItemId = "order-1", Status = OrderStatus.Draft, Currency = "EUR", Lines = [saved], Subtotal = 20m };
        var pricing = new CartPricing
        {
            Currency = "USD",
            Lines = [new CartLinePricing { Line = new CartLine { LineId = "new", ContentItemId = "map", Quantity = 1 }, Price = new PriceResult(12.5m, "USD", 1), UnitPrice = 12.5m }],
        };
        var service = new OrderService(Mock.Of<IOrderStore>(), [new OutOfStockHandler()], new InMemoryNumberSequence(), new InMemoryTimelineService(), new StubClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)), NullLogger<OrderService>.Instance);

        // Act
        var problems = await service.ReplaceLinesAsync(draft, pricing, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["None left."], problems);
        Assert.Equal(("EUR", 20m), (draft.Currency, draft.Subtotal));
        Assert.Same(saved, Assert.Single(draft.Lines));
    }

    /// <summary>
    /// Saving a draft stored without a currency gives it its products', and takes it off the list of payment issues.
    /// </summary>
    [Fact]
    public async Task ADraftWithoutACurrency_GetsItsProducts_WhenStaffSaveIt()
    {
        // Arrange
        var draft = OrderCurrencyFixture.NewOrder(product: "changed");
        var pricing = new CartPricing
        {
            Cart = new Cart { ItemId = draft.ItemId },
            Currency = "EUR",
            Lines = [new CartLinePricing { Line = new CartLine { LineId = "new", ContentItemId = "blanket", Quantity = 1 }, Price = new PriceResult(20m, "EUR", 1), UnitPrice = 20m }],
        };
        var carts = new Mock<ICartService>();
        carts.Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>())).ReturnsAsync(pricing);

        var fixture = new OrderCurrencyFixture();
        var issues = fixture.CreateIssues();
        await issues.ReportUnpayableAsync(draft, cancellationToken: TestContext.Current.CancellationToken);

        var clock = new StubClock(OrderCurrencyFixture.OrderedUtc.AddDays(30));
        var orders = new OrderService(Mock.Of<IOrderStore>(), [], new InMemoryNumberSequence(), fixture.Timeline, clock, NullLogger<OrderService>.Instance);
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        var services = new ServiceCollection().AddSingleton(issues).BuildServiceProvider();
        var service = new DraftOrderService(carts.Object, orders, Mock.Of<IOrderStore>(), null, users.Object, services, null, clock, new PassThroughStringLocalizer<DraftOrderService>(), null);

        Task<(Order Order, IReadOnlyList<string> Problems)> SaveAsync(string shownIn)
            => service.SaveAsync(
                draft,
                new DraftOrderInput { CustomerEmail = "pat@example.com", ShownCurrency = shownIn, Lines = [new DraftOrderLineInput("new", "blanket", VariantId: null, Quantity: 1)] },
                "admin",
                TestContext.Current.CancellationToken);

        // Act: staff are shown the prices in it first, since one they set, or the buyer was quoted, names no currency.
        var (unsaved, asked) = await SaveAsync(shownIn: null);
        var (saved, problems) = await SaveAsync("EUR");

        // Assert
        Assert.Null(unsaved);
        Assert.Equal(["This order had no currency and is now in EUR. Check its prices, then save it."], asked);
        Assert.Empty(problems);
        Assert.Equal("EUR", saved.Currency);
        carts.Verify(service => service.PriceAsync(It.Is<Cart>(cart => !cart.KeepsCurrency), It.IsAny<CancellationToken>()), Times.Never);

        var issue = Assert.Single(fixture.Issues);
        Assert.Equal((PaymentIssueStatus.Resolved, "admin"), (issue.Status, issue.ResolvedBy));
    }

    /// <summary>
    /// An invoice made for the draft keeps it in the invoice's currency, so staff are told to end the invoice rather than to
    /// check prices they can't save.
    /// </summary>
    [Fact]
    public async Task ADraftHeldByAnInvoiceInAnotherCurrency_SaysWhatToDo()
    {
        // Arrange
        var line = new CartLinePricing { Line = new CartLine { LineId = "new", ContentItemId = "blanket", Quantity = 1 }, Title = "Wool blanket", Price = new PriceResult(20m, "EUR", 1), UnitPrice = 20m };
        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing { Cart = cart, Currency = cart.Currency, Lines = [line] });
        var documents = new Mock<IOrderDocumentSender>();
        documents.Setup(sender => sender.GetCurrencyAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).ReturnsAsync("USD");
        var services = new ServiceCollection().AddSingleton(documents.Object).BuildServiceProvider();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        var service = new DraftOrderService(carts.Object, null, null, null, users.Object, services, null, new StubClock(OrderCurrencyFixture.Now), new PassThroughStringLocalizer<DraftOrderService>(), null);

        // Act
        var (saved, problems) = await service.SaveAsync(OrderCurrencyFixture.NewOrder(), new DraftOrderInput { CustomerEmail = "pat@example.com", Lines = [new DraftOrderLineInput("new", "blanket", VariantId: null, Quantity: 1)] }, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(saved);
        Assert.Equal(["An invoice or estimate in USD was made for this order, which keeps it in USD. To sell it in another currency, void the invoice or cancel the estimate first. Delete it instead while it's still a draft."], problems);
    }

    /// <summary>
    /// A payment the buyer began on a page opened before may still go through, so the draft isn't changed until it's settled. When
    /// the page is closed and the new product then can't be held, staff hear of both.
    /// </summary>
    [Theory]
    [InlineData("EUR", CheckoutCompletionStatus.Pending, "so it can't be changed now")]
    [InlineData("USD", CheckoutCompletionStatus.Pending, "so it can't be changed now")]
    [InlineData("EUR", CheckoutCompletionStatus.Canceled, "None left.", "The page the buyer had open for this order was closed.")]
    [InlineData("USD", CheckoutCompletionStatus.Canceled, "None left.", "The page the buyer had open for this order was closed.")]
    public async Task ADraftThatCannotBeChanged_SaysWhy(string currency, CheckoutCompletionStatus closed, params string[] expected)
    {
        // Arrange
        var draft = OrderCurrencyFixture.NewOrder();
        draft.Currency = "USD";
        var line = new CartLinePricing { Line = new CartLine { LineId = "new", ContentItemId = "blanket", Quantity = 1 }, Title = "Wool blanket", Price = new PriceResult(20m, currency, 1), UnitPrice = 20m };
        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing { Cart = cart, Currency = currency, Lines = [line] });

        var fixture = new OrderCurrencyFixture();
        fixture.AddCheckout("USD");
        fixture.Orders.Setup(store => store.FindByIdAsync(draft.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(draft);
        var engine = new Mock<ICheckoutEngine>();
        engine
            .Setup(value => value.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = closed });

        var clock = new StubClock(OrderCurrencyFixture.Now);
        var orders = new OrderService(fixture.Orders.Object, [new OutOfStockHandler()], new InMemoryNumberSequence(), fixture.Timeline, clock, NullLogger<OrderService>.Instance);
        var payments = new OrderPayments(fixture.Payments, Mock.Of<IPaymentRefundStore>(), Mock.Of<ICheckoutPaymentProviderResolver>(), fixture.Checkouts);
        var services = new ServiceCollection().AddSingleton(new OrderOpenCheckouts(payments, fixture.Checkouts, new ServiceCollection().AddSingleton(engine.Object).BuildServiceProvider())).BuildServiceProvider();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        var service = new DraftOrderService(carts.Object, orders, fixture.Orders.Object, null, users.Object, services, null, clock, new PassThroughStringLocalizer<DraftOrderService>(), null);

        // Act
        var (saved, problems) = await service.SaveAsync(draft, new DraftOrderInput { CustomerEmail = "pat@example.com", ShownCurrency = currency, Lines = [new DraftOrderLineInput("new", "blanket", VariantId: null, Quantity: 1)] }, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(saved);
        Assert.Equal(expected.Length, problems.Count);
        Assert.All(expected.Zip(problems), pair => Assert.Contains(pair.First, pair.Second, StringComparison.Ordinal));
        Assert.Equal("USD", draft.Currency);
    }

    private sealed class OutOfStockHandler : OrderEventHandlerBase
    {
        public override Task LinesChangedAsync(OrderLinesChangedContext context, CancellationToken cancellationToken = default)
        {
            context.Refuse("None left.");

            return Task.CompletedTask;
        }
    }
}
