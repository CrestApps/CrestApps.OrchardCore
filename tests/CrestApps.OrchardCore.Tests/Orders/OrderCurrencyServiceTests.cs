using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// An order stored without a currency gets the one on record: that of its payment, or, until it's paid, the one its products
/// were priced in, when that can be proved. Nothing is guessed. Staff find the orders that need them under Payment issues.
/// </summary>
public sealed class OrderCurrencyServiceTests
{
    private readonly OrderCurrencyFixture _fixture = new();

    [Theory]
    [InlineData(OrderStatus.Draft)]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.Canceled)]
    public async Task AnUnpaidOrder_GetsTheCurrencyItsProductsWerePricedIn_WithANote(OrderStatus status)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(status);

        // Act
        var filled = await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(filled);
        Assert.Equal(OrderCurrencyFixture.ProductCurrency, order.Currency);
        Assert.Equal("This order was stored without a currency. It's in EUR, the currency its products were priced in.", Assert.Single(_fixture.Timeline.Entries).Body);
        Assert.Empty(_fixture.Issues);
    }

    /// <summary>
    /// Something on the order is priced in another currency than the store's. Which one its prices are in isn't written unless
    /// every line proves it.
    /// </summary>
    [Theory]
    [InlineData("changed")]
    [InlineData("deleted")]
    [InlineData("without a currency of its own")]
    [InlineData("in another currency than the first")]
    [InlineData("keyed in without a product")]
    [InlineData("at a price staff set")]
    public async Task AnUnpaidOrder_WithALineThatProvesNoCurrency_IsLeftAlone_AndListedOnce(string line)
    {
        // Arrange
        _fixture.AddProduct("without a currency of its own", _ => { });
        _fixture.AddProduct("in another currency than the first", part => part.Currency = "GBP");

        var order = OrderCurrencyFixture.NewOrder();
        var added = OrderCurrencyFixture.NewLine(line);

        switch (line)
        {
            case "keyed in without a product":
                added.ContentItemId = added.ContentItemVersionId = null;
                break;
            case "at a price staff set":
                added = OrderCurrencyFixture.NewLine("blanket");
                added.QuotedUnitPrice = 15m;
                break;
        }

        order.Lines.Add(added);
        var service = _fixture.Create();

        // Act
        var filled = await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        await service.ListWaitedForAsync(order, TestContext.Current.CancellationToken);
        var again = await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        await service.ListWaitedForAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, false, null), (filled, again, order.Currency));
        Assert.Empty(_fixture.Timeline.Entries);

        var issue = Assert.Single(_fixture.Issues);
        Assert.Equal((PaymentIssueKinds.OrderWithoutCurrency, CheckoutReferenceTypes.Order, "order-1"), (issue.Kind, issue.ReferenceType, issue.ReferenceId));
        Assert.Contains("choose 'Edit', check its prices and save it", issue.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The ordinary store sells in one currency, and its products are changed, deleted, or leave their currency blank. Its orders
    /// were always billed in the store's currency, so they get it, and nobody has to do anything.
    /// </summary>
    [Theory]
    [InlineData("blanket")]
    [InlineData("changed")]
    [InlineData("deleted")]
    [InlineData("blank")]
    [InlineData("at a price staff set")]
    [InlineData("rung up at a register")]
    public async Task AnUnpaidOrder_InAStoreWithOneCurrency_GetsTheStores(string kind)
    {
        // Arrange
        _fixture.SetStoreCurrency("eur");
        _fixture.TypeCurrency = "EUR";
        _fixture.AddProduct("blank", _ => { }, OrderCurrencyFixture.OrderedUtc.AddMinutes(1));

        var order = OrderCurrencyFixture.NewOrder(OrderStatus.AwaitingPayment);
        order.Lines.Add(OrderCurrencyFixture.NewLine(kind));

        switch (kind)
        {
            case "at a price staff set":
                order.Lines[1].QuotedUnitPrice = 15m;
                break;
            case "rung up at a register":
                order.Channel = OrderChannels.PointOfSale;
                break;
        }

        var service = _fixture.Create();

        // Act
        var canPay = await service.CanPayAsync(order, TestContext.Current.CancellationToken);
        var filled = await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        await service.ListWaitedForAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((true, true, "EUR"), (canPay, filled, order.Currency));
        Assert.Equal("This order was stored without a currency. It's in EUR, the store's: it was always billed in it, and nothing on record names another.", Assert.Single(_fixture.Timeline.Entries).Body);
        Assert.Empty(_fixture.Issues);
        Assert.All(order.Lines, line => Assert.Equal(20m, line.LineTotal));
    }

    /// <summary>
    /// A product priced in another currency than the store's was changed after the order was made, and then deleted. What is left of
    /// it still names that currency, though it no longer proves it, so the order isn't billed as the same number of the store's.
    /// </summary>
    [Theory]
    [InlineData("CAD", "CAD")]
    [InlineData("EUR", null)]
    public async Task AProductThatWasChangedAndDeleted_StillNamesItsCurrency(string productCurrency, string expected)
    {
        // Arrange
        _fixture.AddProduct("gone", part => part.Currency = productCurrency, OrderCurrencyFixture.OrderedUtc.AddMinutes(1));
        _fixture.ContentManager.Setup(manager => manager.GetAsync("gone", It.IsAny<VersionOptions>())).ReturnsAsync((ContentItem)null);

        var order = OrderCurrencyFixture.NewOrder(product: "gone");
        var service = _fixture.Create();

        // Act
        await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        await service.ListWaitedForAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, order.Currency);
        Assert.Equal(expected is null ? 1 : 0, _fixture.Issues.Count);
    }

    /// <summary>
    /// A product that leaves its currency blank is in its type's. When that is another than the store's, its prices may be too.
    /// </summary>
    [Theory]
    [InlineData(null, "CAD")]
    [InlineData("CAD", "CAD")]
    [InlineData("USD", null)]
    public async Task AProductsType_NamesTheCurrencyOfProductsThatLeaveItBlank(string typeCurrency, string expected)
    {
        // Arrange
        _fixture.TypeCurrency = typeCurrency;
        _fixture.AddProduct("blank", _ => { });
        var order = OrderCurrencyFixture.NewOrder(product: "blank");

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, order.Currency);
    }

    /// <summary>
    /// A listed price proves its currency also once it ended: the version it was sold from still says it.
    /// </summary>
    [Theory]
    [InlineData("ended", "GBP")]
    [InlineData("without a currency", "EUR")]
    public async Task AListedPrice_ProvesItsCurrency_AlsoOnceItEnded(string priceId, string expected)
    {
        // Arrange
        var product = _fixture.AddProduct("tour", part => part.Currency = "EUR");
        product.Weld(new ProductPricePart
        {
            Prices =
            [
                new ProductPrice { PriceId = "ended", Currency = "GBP", Amount = 20m, EffectiveToUtc = OrderCurrencyFixture.OrderedUtc.AddDays(1) },
                new ProductPrice { PriceId = "without a currency", Amount = 25m },
            ],
        });
        var order = OrderCurrencyFixture.NewOrder(product: "tour");
        order.Lines[0].PriceId = priceId;

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, order.Currency);
    }

    /// <summary>
    /// The price an order was sold at was taken off the product since. The version it was sold in may still say its currency, which
    /// is no proof once it was changed. When nothing does, nothing names another currency than the store's.
    /// </summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "CAD")]
    public async Task AListedPriceThatIsGone_NamesItsCurrency_WhileTheVersionItWasSoldInHasIt(bool isOnSoldVersion, string expected)
    {
        // Arrange: the product itself is in the store's currency.
        var sold = _fixture.AddProduct("tour", part => part.Currency = "CAD", OrderCurrencyFixture.OrderedUtc.AddMinutes(1));
        sold.Weld(new ProductPricePart { Prices = isOnSoldVersion ? [new ProductPrice { PriceId = "in euros", Currency = "EUR", Amount = 20m }] : [] });

        var current = new ContentItem { ContentItemId = "tour", ContentItemVersionId = "tour-v2", ContentType = "Product", ModifiedUtc = OrderCurrencyFixture.OrderedUtc.AddDays(1) };
        current.Weld(new ProductPart { Price = 20m, Currency = "CAD" });
        _fixture.ContentManager.Setup(manager => manager.GetAsync("tour", VersionOptions.Published)).ReturnsAsync(current);

        var order = OrderCurrencyFixture.NewOrder(product: "tour");
        order.Lines[0].PriceId = "in euros";

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, order.Currency);
    }

    /// <summary>
    /// A document made for the order, or a payment that is at its provider already, says which currency the buyer pays. When
    /// that isn't the products', nothing is written.
    /// </summary>
    [Theory]
    [InlineData("EUR", null, "EUR")]
    [InlineData("USD", null, null)]
    [InlineData(null, "EUR", "EUR")]
    [InlineData(null, "USD", null)]
    public async Task AnUnpaidOrder_WhoseDocumentOrPaymentUnderWayIsInAnotherCurrency_IsLeftAlone(string document, string underWay, string expected)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.AwaitingPayment);

        if (underWay is not null)
        {
            await _fixture.AddPaymentAsync(underWay, PaymentAttemptState.Pending);
        }

        await _fixture.AddPaymentAsync("CHF", PaymentAttemptState.Failed);

        // Act
        _fixture.DocumentCurrency = document;
        var service = _fixture.Create();
        var canPay = await service.CanPayAsync(order, TestContext.Current.CancellationToken);
        await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        await service.ListWaitedForAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected is not null, canPay);
        Assert.Equal(expected, order.Currency);
        Assert.Equal(expected is null ? 1 : 0, _fixture.Issues.Count);
        Assert.All(_fixture.Issues, issue => Assert.Equal(document is not null, issue.Message.Contains("void the invoice or cancel the estimate first, or delete it while it's still a draft", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Staff get an issue for an order its buyer was sent or is paying, not for every old draft.
    /// </summary>
    [Theory]
    [InlineData("sent", 1)]
    [InlineData("checkout open", 1)]
    [InlineData("never sent", 0)]
    [InlineData("canceled", 0)]
    [InlineData("quote expired", 0)]
    [InlineData("register", 0)]
    [InlineData("agent", 0)]
    [InlineData("payment on its way", 1)]
    public async Task OnlyAnOrderItsBuyerCanPay_IsListed(string order, int issues)
    {
        // Arrange
        var stored = OrderCurrencyFixture.NewOrder(order switch { "canceled" => OrderStatus.Canceled, "sent" or "never sent" or "quote expired" => OrderStatus.Draft, _ => OrderStatus.AwaitingPayment }, "changed");

        switch (order)
        {
            case "never sent":
                stored.Invoice.SentUtc = null;
                break;
            case "quote expired":
                stored.Quote = new OrderQuote { Status = OrderQuoteStatus.Sent, ExpiresUtc = OrderCurrencyFixture.OrderedUtc.AddDays(1) };
                break;
            case "register":
                stored.Channel = OrderChannels.PointOfSale;
                break;
            case "agent":
                stored.Channel = OrderChannels.Agent;
                stored.Invoice = null;
                break;
            case "payment on its way":
                await _fixture.AddPaymentAsync("USD", isSettling: true);
                break;
        }

        // Act
        await _fixture.Create().ListWaitedForAsync(stored, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(stored.Currency);
        Assert.Equal(issues, _fixture.Issues.Count);
        Assert.All(_fixture.Issues, issue => Assert.Equal(order == "payment on its way", issue.Message.Contains("this is resolved by itself", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("EUR", 0)]
    [InlineData("USD", 1)]
    public async Task APaidOrder_GetsTheCurrencyOfItsPayment_AndIsListedWhenItsProductsWerePricedInAnother(string charged, int issues)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Total = 25m;
        await _fixture.AddPaymentAsync(charged);

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(charged, order.Currency);
        Assert.Equal($"This order was stored without a currency. It's in {charged}, the currency of its payment.", Assert.Single(_fixture.Timeline.Entries).Body);
        Assert.Equal(issues, _fixture.Issues.Count);
        Assert.All(_fixture.Issues, issue => Assert.Equal((PaymentIssueKinds.OrderChargedInAnotherCurrency, 25m, "USD"), (issue.Kind, issue.Amount, issue.Currency)));
    }

    /// <summary>
    /// Payments that name no currency, or different ones, settle nothing, and neither does an order that was paid outside the
    /// site. Staff look at it, unless the order came to zero.
    /// </summary>
    [Theory]
    [InlineData(new string[0], 20, "no payment on record")]
    [InlineData(new[] { "USD", null }, 20, "no payment on record")]
    [InlineData(new[] { "USD", "EUR" }, 20, "different currencies (USD, EUR)")]
    [InlineData(new string[0], null, "no payment on record")]
    [InlineData(new string[0], 0, null)]
    public async Task APaidOrder_WhosePaymentsTellNoCurrency_IsLeftAlone_AndListedUnlessItWasFree(string[] payments, int? total, string message)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Total = total;

        foreach (var currency in payments)
        {
            await _fixture.AddPaymentAsync(currency);
        }

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(order.Currency);
        Assert.Equal(message is null ? 0 : 1, _fixture.Issues.Count);
        Assert.All(_fixture.Issues, issue => Assert.Contains(message, issue.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// What a person resolved for a paid order stays resolved: there is nothing left to correct on it. One resolved before the
    /// order was paid was about something else, that it couldn't be paid.
    /// </summary>
    [Theory]
    [InlineData(0, PaymentIssueStatus.Resolved)]
    [InlineData(-60, PaymentIssueStatus.Open)]
    public async Task APaidOrdersIssue_StaysResolved_WhenTheStepRunsAgain(int resolvedAfterDays, PaymentIssueStatus expected)
    {
        // Arrange
        var service = _fixture.Create();
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        await service.TryFillAsync(order, TestContext.Current.CancellationToken);
        var issue = Assert.Single(_fixture.Issues);
        issue.Status = PaymentIssueStatus.Resolved;
        issue.ResolvedUtc = OrderCurrencyFixture.Now.AddDays(resolvedAfterDays);

        // Act
        await service.TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, Assert.Single(_fixture.Issues).Status);
    }

    /// <summary>
    /// A gift card, or cash at a register, isn't a payment of a provider: the checkout that took it says its currency.
    /// </summary>
    [Theory]
    [InlineData(null, "USD", "USD")]
    [InlineData("USD", "USD", "USD")]
    [InlineData("USD", "EUR", null)]
    [InlineData(null, null, null)]
    public async Task APaidOrder_PaidByGiftCardOrCash_GetsTheCurrencyOfTheCheckoutThatTookIt(string payment, string billed, string expected)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Tenders = [new OrderTender { ProviderKey = "gift-card", Amount = 5m }];
        _fixture.AddCheckout(billed);

        if (payment is not null)
        {
            await _fixture.AddPaymentAsync(payment);
        }

        // Act
        await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, order.Currency);
    }

    /// <summary>
    /// A buyer who comes before the update reached their order isn't kept waiting: the order gets its currency then.
    /// </summary>
    [Theory]
    [InlineData("blanket", true)]
    [InlineData("changed", false)]
    public async Task AnOrder_GetsItsCurrencyAsSoonAsItIsNeeded(string product, bool expected)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(product: product);

        // Act
        var canBePaid = await _fixture.Create().EnsureAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((expected, expected ? "EUR" : null), (canBePaid, order.Currency));
        _fixture.Orders.Verify(store => store.UpdateAsync(order, It.IsAny<CancellationToken>()), Times.Exactly(expected ? 1 : 0));
    }

    [Fact]
    public async Task AnOrderWithACurrency_IsLeftAsItIs()
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Currency = "GBP";
        await _fixture.AddPaymentAsync("USD");

        // Act
        var filled = await _fixture.Create().TryFillAsync(order, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, "GBP"), (filled, order.Currency));
        Assert.Empty(_fixture.Issues);
    }

    /// <summary>
    /// The issue closes when the order gets a currency, such as when staff save it, and opens again when it's needed again.
    /// </summary>
    [Fact]
    public async Task TheIssue_ClosesOnceTheOrderHasACurrency()
    {
        // Arrange
        var issues = _fixture.CreateIssues();
        var order = OrderCurrencyFixture.NewOrder(product: "changed");
        await issues.ReportUnpayableAsync(order, cancellationToken: TestContext.Current.CancellationToken);
        var issue = Assert.Single(_fixture.Issues);

        // Act
        await issues.CloseAsync(order, "admin", TestContext.Current.CancellationToken);
        var withoutCurrency = issue.Status;

        order.Currency = "EUR";
        await issues.CloseAsync(order, "admin", TestContext.Current.CancellationToken);
        var closed = (issue.Status, issue.ResolvedBy, issue.ResolutionNote);

        order.Currency = null;
        await issues.ReportUnpayableAsync(order, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentIssueStatus.Open, withoutCurrency);
        Assert.Equal((PaymentIssueStatus.Resolved, "admin", "The order is in EUR now."), closed);
        Assert.Equal((PaymentIssueStatus.Open, null, null), (issue.Status, issue.ResolvedBy, issue.ResolvedUtc));
        Assert.Single(_fixture.Issues);
    }

    /// <summary>
    /// Staff may save the order between the moment the update read it and the moment it lists it.
    /// </summary>
    [Fact]
    public async Task AnOrderThatWasSavedMeanwhile_IsNotListed()
    {
        // Arrange
        var saved = OrderCurrencyFixture.NewOrder(product: "changed");
        saved.Currency = "EUR";
        _fixture.Orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(saved);

        // Act
        await _fixture.CreateIssues().ReportUnpayableAsync(OrderCurrencyFixture.NewOrder(product: "changed"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_fixture.Issues);
    }

    /// <summary>
    /// A buyer and their mail scanner open a pay link at the same moment. A second issue couldn't be resolved.
    /// </summary>
    [Fact]
    public async Task AnOrderReportedTwiceAtOnce_IsListedOnce()
    {
        // Arrange
        var issues = _fixture.CreateIssues();
        var order = OrderCurrencyFixture.NewOrder(product: "changed");

        // Act
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => issues.ReportUnpayableAsync(order, cancellationToken: TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Single(_fixture.Issues);
    }
}
