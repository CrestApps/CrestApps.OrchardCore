using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Handlers;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// A cart becomes an order, the order is billed through the checkout line by line, and it is marked paid only
/// when the checkout completes, taking what was bought out of the cart.
/// </summary>
public sealed class OrderCheckoutTests
{
    private static readonly DateTime _now = new(2026, 10, 13, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeOrderStore _orders = new();
    private readonly FakeCartStore _carts = new();
    private readonly List<OrderCanceledContext> _canceled = [];

    [Fact]
    public async Task ACart_BecomesADraftOrder_WithItsLinesFrozen()
    {
        var pricing = CreatePricing(CreateCart(("mug", 2, 12m), ("lamp", 1, 40m)));

        var order = (await CreateService().CreateFromCartAsync(pricing, TestContext.Current.CancellationToken)).Order;

        Assert.Equal(OrderStatus.Draft, order.Status);
        Assert.Equal("cart-1", order.CartId);
        Assert.Equal("USD", order.Currency);
        Assert.Equal(64m, order.Subtotal);
        Assert.Matches(@"^261013-[0-9A-HJKMNP-TV-Z]{6}$", order.OrderNumber);

        var mug = order.Lines.Single(line => line.ContentItemId == "mug");

        Assert.Equal(2, mug.Quantity);
        Assert.Equal(12m, mug.UnitPrice);
        Assert.Equal(24m, mug.LineTotal);
        Assert.Equal("SKU-mug", mug.Sku);
        Assert.Equal("books", mug.TaxCategoryCode);
    }

    [Fact]
    public async Task CheckingOutAgain_CancelsTheEarlierUnpaidOrder()
    {
        var cart = CreateCart(("mug", 1, 12m));
        var service = CreateService();

        var first = (await service.CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var second = (await service.CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;

        Assert.Equal(OrderStatus.Canceled, first.Status);
        Assert.Equal(OrderCancelReason.Replaced, first.CancelReason);
        Assert.Equal(_now, first.CanceledUtc);
        Assert.Equal(OrderStatus.Draft, second.Status);
    }

    [Theory]
    [InlineData("failed", OrderCancelReason.PaymentFailed)]
    [InlineData("canceled", OrderCancelReason.CheckoutCanceled)]
    [InlineData("expired", OrderCancelReason.CheckoutExpired)]
    public async Task ACheckoutThatEndsUnpaid_CancelsItsOrder_AndSaysWhy(string end, OrderCancelReason expected)
    {
        var order = (await CreateService().CreateFromCartAsync(CreatePricing(CreateCart(("mug", 1, 12m))), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);
        var flow = new CheckoutFlow(session);
        var handler = CreateHandler();

        await (end switch
        {
            "failed" => handler.FailedAsync(new CheckoutFlowFailedContext(flow)),
            "canceled" => handler.CanceledAsync(new CheckoutFlowCanceledContext(flow, "abandoned")),
            _ => handler.ExpiredAsync(new CheckoutFlowExpiredContext(flow)),
        });

        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Equal(expected, order.CancelReason);

        // Modules hear of it once, so the stock the order held is released once.
        var canceled = Assert.Single(_canceled);
        Assert.Same(order, canceled.Order);
        Assert.Equal(expected, canceled.Reason);
    }

    [Fact]
    public async Task ACheckoutThatNoLongerOwnsTheOrder_DoesNotCancelIt()
    {
        var order = (await CreateService().CreateFromCartAsync(CreatePricing(CreateCart(("mug", 1, 12m))), TestContext.Current.CancellationToken)).Order;
        await StartCheckoutAsync(order);
        var other = new CheckoutSession { SessionId = "someone-else", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };

        await CreateHandler().ExpiredAsync(new CheckoutFlowExpiredContext(new CheckoutFlow(other)));

        Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        Assert.Empty(_canceled);
    }

    [Fact]
    public async Task APaidOrder_IsNeverCanceled()
    {
        var service = CreateService();
        var order = (await service.CreateFromCartAsync(CreatePricing(CreateCart(("mug", 1, 12m))), TestContext.Current.CancellationToken)).Order;
        order.Status = OrderStatus.Paid;

        Assert.False(await service.CancelAsync(order, OrderCancelReason.Abandoned, TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Empty(_canceled);
    }

    [Fact]
    public async Task BuyingOneVariant_LeavesTheOtherVariantsInTheCart()
    {
        var cart = new Cart
        {
            ItemId = "cart-1",
            Currency = "USD",
            Lines =
            [
                // The red mug comes first, so matching by product and price alone would take it instead of the blue one.
                new CartLine { LineId = "red", ContentItemId = "mug", VariantId = "red", Quantity = 2, AddedUnitPrice = 12m },
                new CartLine { LineId = "blue", ContentItemId = "mug", VariantId = "blue", Quantity = 1, AddedUnitPrice = 12m },
            ],
        };
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        order.Lines.RemoveAll(line => line.VariantId == "red");

        var session = await StartCheckoutAsync(order);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "blue", Quantity = 1, UnitPrice = 12m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        var left = Assert.Single(cart.Lines);
        Assert.Equal("red", left.VariantId);
        Assert.Equal(2, left.Quantity);
    }

    [Fact]
    public async Task AProductThatIsNotTaxable_IsSoldWithNoTax_WhateverItsCategory()
    {
        // Arrange: both products are in the "books" category, which a rate taxes; the lamp's Taxable is unticked.
        var order = (await CreateService().CreateFromCartAsync(CreatePricing(CreateCart(("mug", 1, 12m), ("lamp", 1, 40m)), untaxed: "lamp"), TestContext.Current.CancellationToken)).Order;
        var session = new CheckoutSession { SessionId = "session-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };

        // Act
        await CreateHandler().ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert: the order remembers it, the checkout bills the lamp with no tax, and only the mug is taxed.
        Assert.True(order.Lines.Single(line => line.ContentItemId == "lamp").ExcludeFromTax);
        Assert.False(order.Lines.Single(line => line.ContentItemId == "mug").ExcludeFromTax);

        var items = Assert.Single(session.Steps).BillingItems;
        var invoice = new CheckoutInvoice
        {
            Currency = "USD",
            LineItems = [.. items.Select(item => new CheckoutLineItem
            {
                ItemId = item.ItemId,
                Quantity = item.Quantity,
                UnitPrice = item.Amount,
                ExcludeFromTax = item.ExcludeFromTax,
                TaxCategoryCode = item.TaxCategoryCode,
            })],
        };

        var taxed = Assert.Single(CheckoutTaxContextFactory.Create(invoice, profile: null, _now).Items);
        Assert.Equal(order.Lines.Single(line => line.ContentItemId == "mug").LineId, taxed.Id);
    }

    [Fact]
    public async Task ACartWithALineThatCannotBeBought_DoesNotBecomeAnOrder()
    {
        var pricing = CreatePricing(CreateCart(("mug", 1, 12m)), unavailable: "mug");

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CreateFromCartAsync(pricing, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheCheckout_BillsEveryLineWithItsQuantityAndTaxDetails()
    {
        var order = (await CreateService().CreateFromCartAsync(CreatePricing(CreateCart(("mug", 3, 12m))), TestContext.Current.CancellationToken)).Order;
        var session = new CheckoutSession { SessionId = "session-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };

        await CreateHandler().ActivatingAsync(new CheckoutFlowActivatingContext(session));

        var item = Assert.Single(Assert.Single(session.Steps).BillingItems);

        Assert.Equal(12m, item.Amount);
        Assert.Equal(3, item.Quantity);
        Assert.Equal("SKU-mug", item.Sku);
        Assert.Equal("books", item.TaxCategoryCode);
        Assert.Equal(TaxableItemKind.Physical, item.TaxableKind);
        Assert.Equal("USD", session.Currency);
        Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        Assert.Equal("session-1", order.CheckoutSessionId);
    }

    [Fact]
    public async Task CompletingTheCheckout_MarksTheOrderPaid_AndEmptiesTheCart()
    {
        var cart = CreateCart(("mug", 2, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);

        session.Put(new CheckoutContactInfo { DisplayName = "Avery", Email = "avery@example.com" });
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 25.98m, TaxAmount = 1.98m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 2, UnitPrice = 12m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(_now, order.PaidUtc);
        Assert.Equal(25.98m, order.Total);
        Assert.Equal(1.98m, order.TaxAmount);
        Assert.Equal("avery@example.com", order.CustomerEmail);
        Assert.Empty(_carts.Carts);
    }

    [Fact]
    public async Task CompletingTheCheckout_KeepsWhoTheOrderIsFor_AndItsOwnCopyOfTheBillingAddress()
    {
        var cart = CreateCart(("mug", 1, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;

        // A signed-in buyer's account name, replaced by what they entered for this order.
        order.CustomerName = "avery_l";

        var session = await StartCheckoutAsync(order);
        var billing = new Address { Name = "Avery Lee", AddressLine1 = "1 Main St", City = "Springfield", Region = "IL", PostalCode = "62701", Country = "US" };

        session.Put(new CheckoutContactInfo { DisplayName = "Avery Lee", Email = "avery@example.com", Phone = "555-0100", BillingAddress = billing });
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        Assert.Equal("Avery Lee", order.CustomerName);
        Assert.Equal("avery@example.com", order.CustomerEmail);
        Assert.Equal("555-0100", order.CustomerPhone);
        Assert.Equal("Springfield", order.BillingAddress.City);
        Assert.NotSame(billing, order.BillingAddress);
    }

    [Fact]
    public async Task CompletingTheCheckout_KeepsTheDiscounts_SoTheOrderAddsUp()
    {
        var cart = CreateCart(("mug", 2, 25m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);

        session.Put(new CheckoutInvoice
        {
            Currency = "USD",
            GrandTotal = 45m,
            LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 2, UnitPrice = 25m }],
            Discounts = [new DiscountLine { ProviderKey = "Coupons", Code = "SAVE10", Description = "10% off", Amount = 5m, Target = DiscountTarget.OneTime }],
        });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        var discount = Assert.Single(order.Discounts);
        Assert.Equal(("SAVE10", "10% off", 5m, "Coupons"), (discount.Code, discount.Description, discount.Amount, discount.ProviderKey));
        Assert.Equal(order.Subtotal - order.DiscountTotal, order.Total);
    }

    [Fact]
    public async Task CompletingTheCheckout_KeepsWhereAndHowTheOrderShips()
    {
        var cart = CreateCart(("mug", 1, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);
        var shipTo = new Address { Name = "Sam Lee", AddressLine1 = "9 Pine Rd", City = "Seattle", Region = "WA", PostalCode = "98101", Country = "US", Phone = "555-0199" };

        session.Put(new CheckoutShippingInfo { Address = shipTo, RateId = "standard", MethodId = "standard", ZoneId = "us", ProviderName = "Flat", Name = "Standard", Amount = 5m });
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 17m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }, new CheckoutLineItem { ItemId = "shipping", Quantity = 1, UnitPrice = 5m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        Assert.Equal("Seattle", order.ShippingAddress.City);
        Assert.NotSame(shipTo, order.ShippingAddress);
        Assert.Equal(("Standard", 5m, "standard"), (order.Shipping.Name, order.Shipping.Amount, order.Shipping.MethodId));
        Assert.Equal(17m, order.Total);

        // Forgetting the buyer keeps only where, roughly, the order went.
        order.Anonymize(_now);

        Assert.Equal(("US", "WA", null), (order.ShippingAddress.Country, order.ShippingAddress.Region, order.ShippingAddress.AddressLine1));
    }

    [Fact]
    public async Task CompletingTheCheckout_KeepsWhatWasAddedToTheCartAfterward()
    {
        var cart = CreateCart(("mug", 2, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);

        cart.Lines[0].Quantity = 3;
        cart.Lines.Add(new CartLine { LineId = "late", ContentItemId = "lamp", Quantity = 1 });

        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 24m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 2, UnitPrice = 12m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        var remaining = Assert.Single(_carts.Carts);
        Assert.Equal(1, remaining.Lines.Single(line => line.ContentItemId == "mug").Quantity);
        Assert.Contains(remaining.Lines, line => line.ContentItemId == "lamp");
    }

    [Fact]
    public async Task ACheckoutThatBillsNothing_IsRefused()
    {
        var order = (await CreateService().CreateFromCartAsync(CreatePricing(CreateCart(("mug", 1, 12m))), TestContext.Current.CancellationToken)).Order;
        var session = new CheckoutSession { SessionId = "session-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session))));
        Assert.NotEqual(OrderStatus.Paid, order.Status);
    }

    [Fact]
    public async Task AReplacedOrder_IsStillPaid_WhenItsCheckoutCompletes()
    {
        var cart = CreateCart(("mug", 1, 12m));
        var service = CreateService();

        var first = (await service.CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(first);
        await service.CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken);

        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }] });

        await CreateHandler().CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        Assert.Equal(OrderStatus.Paid, first.Status);
    }

    [Fact]
    public async Task APaidOrderSoldOverCapacity_GetsANote_AndStaffAreTold_EvenWhenOneHandlerFails()
    {
        // Arrange: one handler says the order was sold over what was left, one that tells staff throws, one listens.
        var cart = CreateCart(("mug", 1, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }] });

        var reporter = new Mock<IOrderEventHandler>();
        reporter
            .Setup(handler => handler.PaidAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback<OrderPaidContext, CancellationToken>((context, _) => context.ReportOversold("Mug: sold 1 with 0 available"))
            .Returns(Task.CompletedTask);

        var failing = new Mock<IOrderEventHandler>();
        failing
            .Setup(handler => handler.OversoldAsync(It.IsAny<OrderOversoldContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The notification center is down."));

        OrderOversoldContext told = null;
        var listening = new Mock<IOrderEventHandler>();
        listening
            .Setup(handler => handler.OversoldAsync(It.IsAny<OrderOversoldContext>(), It.IsAny<CancellationToken>()))
            .Callback<OrderOversoldContext, CancellationToken>((context, _) => told = context)
            .Returns(Task.CompletedTask);

        var timeline = new InMemoryTimelineService();
        var service = new OrderService(_orders, [], new InMemoryNumberSequence(), timeline, Clock(), NullLogger<OrderService>.Instance);
        var handler = new OrderCheckoutHandler(_orders, service, [reporter.Object, failing.Object, listening.Object], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>());

        // Act
        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        // Assert: the sale stands.
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.NotNull(told);
        Assert.Same(order, told.Order);
        Assert.Equal(["Mug: sold 1 with 0 available"], told.Items);
        Assert.Contains(timeline.Entries, entry => entry.Body.Contains("Mug: sold 1 with 0 available", StringComparison.Ordinal) && entry.Body.Contains("sold over capacity", StringComparison.Ordinal));
        Assert.Equal(Clock().UtcNow, order.OversoldUtc);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task StaffAreToldOfAnOversoldOrder_OnlyWhenTheReportWasSavedWithTheSale(bool saved, bool told)
    {
        // Arrange: the completion reported the order oversold at 12:00; it was saved, or rolled back to retry.
        var reportedUtc = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
        var stored = new Order { ItemId = "order-1", OversoldUtc = saved ? reportedUtc : null };
        var store = new Mock<IOrderStore>();
        store.Setup(orders => orders.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        var services = new ServiceCollection().AddSingleton(store.Object).BuildServiceProvider();

        // Act
        var result = await OrderOversoldReport.WasSavedAsync(services, "order-1", reportedUtc);

        // Assert
        Assert.Equal(told, result);
    }

    [Fact]
    public async Task APaidOrderNotSoldOverCapacity_TellsNobody()
    {
        var cart = CreateCart(("mug", 1, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        var session = await StartCheckoutAsync(order);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }] });

        var listening = new Mock<IOrderEventHandler>();
        var handler = new OrderCheckoutHandler(_orders, CreateService(), [listening.Object], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>());

        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        Assert.Equal(OrderStatus.Paid, order.Status);
        listening.Verify(h => h.OversoldAsync(It.IsAny<OrderOversoldContext>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// An account that only meant to pay an order has it when its own buyer paid, and not when someone else did: what hears of
    /// the sale, such as what hands the order's goods to its account, already finds it so.
    /// </summary>
    [Theory]
    [InlineData(false, "account-1", "PO-123")]
    [InlineData(true, null, "OWN-1")]
    public async Task AnOrderAnAccountMeantToPay_IsItsWhenItsSaleIsTold_OnlyIfItsBuyerPaid(bool isPaidByAnother, string accountId, string number)
    {
        // Arrange
        var cart = CreateCart(("mug", 1, 12m));
        _carts.Carts.Add(cart);

        var order = (await CreateService().CreateFromCartAsync(CreatePricing(cart), TestContext.Current.CancellationToken)).Order;
        order.AccountId = "account-1";
        order.PurchaseOrderNumber = "PO-123";
        order.PayersAccount = new OrderPayersAccount { PurchaseOrderNumber = "OWN-1", IsPaidByAnother = isPaidByAnother };

        var session = await StartCheckoutAsync(order);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 12m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 12m }] });

        (string AccountId, string Number)? told = null;
        var listening = new Mock<IOrderEventHandler>();
        listening
            .Setup(handler => handler.PaidAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback<OrderPaidContext, CancellationToken>((context, _) => told = (context.Order.AccountId, context.Order.PurchaseOrderNumber))
            .Returns(Task.CompletedTask);

        var handler = new OrderCheckoutHandler(_orders, CreateService(), [listening.Object], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>());

        // Act
        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        // Assert
        Assert.Equal((accountId, number), told);
    }

    private async Task<CheckoutSession> StartCheckoutAsync(Order order)
    {
        var session = new CheckoutSession { SessionId = "session-" + order.ItemId, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };

        await CreateHandler().ActivatingAsync(new CheckoutFlowActivatingContext(session));

        return session;
    }

    private static Cart CreateCart(params (string Id, int Quantity, decimal UnitPrice)[] lines)
        => new()
        {
            ItemId = "cart-1",
            Currency = "USD",
            Lines = [.. lines.Select(line => new CartLine { LineId = line.Id, ContentItemId = line.Id, Quantity = line.Quantity, AddedUnitPrice = line.UnitPrice })],
        };

    private static CartPricing CreatePricing(Cart cart, string unavailable = null, string untaxed = null)
        => new()
        {
            Cart = cart,
            Currency = cart.Currency,
            Lines = [.. cart.Lines.Select(line => new CartLinePricing
            {
                Line = line,
                ContentItem = new ContentItem { ContentItemId = line.ContentItemId, ContentItemVersionId = line.ContentItemId + "-v1", ContentType = "Product" },
                Product = new SellableProduct
                {
                    ContentItemId = line.ContentItemId,
                    ContentItemVersionId = line.ContentItemId + "-v1",
                    ContentType = "Product",
                    Title = line.ContentItemId,
                    Sku = "SKU-" + line.ContentItemId,
                    Currency = cart.Currency,
                    UnitPrice = line.AddedUnitPrice,
                    ProductType = ProductType.Good,
                    Taxable = line.ContentItemId != untaxed,
                    TaxCategoryCode = "books",
                },
                Price = new PriceResult(line.AddedUnitPrice, cart.Currency, line.Quantity),
                Title = line.ContentItemId,
                UnitPrice = line.AddedUnitPrice,
                LineTotal = line.AddedUnitPrice * line.Quantity,
                MaxQuantity = 99,
                Problem = line.ContentItemId == unavailable ? new Microsoft.Extensions.Localization.LocalizedString("gone", "gone") : null,
            })],
        };

    private OrderService CreateService()
    {
        var handler = new Mock<IOrderEventHandler>();
        handler
            .Setup(h => h.CanceledAsync(It.IsAny<OrderCanceledContext>(), It.IsAny<CancellationToken>()))
            .Callback<OrderCanceledContext, CancellationToken>((context, _) => _canceled.Add(context))
            .Returns(Task.CompletedTask);

        return new(_orders, [handler.Object], new InMemoryNumberSequence(), new InMemoryTimelineService(), Clock(), NullLogger<OrderService>.Instance);
    }

    /// <summary>
    /// Round 4: a second checkout of an order (a second tab of its pay link) that got past the payment hold and was paid
    /// completed silently, keeping the second payment with nothing to show for it. The payment is now recorded for the store
    /// to refund, and the order stays paid by the checkout that paid it first.
    /// </summary>
    [Fact]
    public async Task ASecondCheckoutThatPaysAnOrderAlreadyPaid_RecordsThePaymentForARefund()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Paid, CheckoutSessionId = "session-a", Currency = "USD", Total = 40m };
        _orders.Orders.Add(order);

        var attempts = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentAttemptStore(new CrestApps.OrchardCore.Transactions.Models.PaymentAttempt
        {
            ItemId = "attempt-b",
            SessionId = "session-b",
            ProviderKey = "card",
            State = CrestApps.OrchardCore.Transactions.Models.PaymentAttemptState.Succeeded,
            ConfirmedAmount = 40m,
            TransactionId = "txn-b",
            Currency = "USD",
        });

        var issues = new List<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>();
        var recorder = new Mock<CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<CrestApps.OrchardCore.Transactions.Models.PaymentIssue, CancellationToken>((issue, _) => issues.Add(issue))
            .ReturnsAsync(true);

        var handler = new OrderCheckoutHandler(_orders, CreateService(), [], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>(), attempts, recorder.Object);
        var session = new CheckoutSession { SessionId = "session-b", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Currency = "USD" };

        // Act
        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal(CrestApps.OrchardCore.Transactions.Models.PaymentIssueKinds.PaymentNotApplied, issue.Kind);
        Assert.Equal("session-b", issue.ReferenceId);
        Assert.Equal("txn-b", issue.ProviderReference);
        Assert.Equal(40m, issue.Amount);
        Assert.Equal("session-a", order.CheckoutSessionId);
    }

    /// <summary>
    /// Review of round 4: a second checkout that paid with two charges got one issue naming only the first charge, for the
    /// sum of both, so staff refunded only part of it. Each charge now gets its own issue.
    /// </summary>
    [Fact]
    public async Task ASecondCheckoutThatPaysAnOrderAlreadyPaid_WithTwoCharges_RecordsEachForARefund()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Paid, CheckoutSessionId = "session-a", Currency = "USD", Total = 40m };
        _orders.Orders.Add(order);

        var attempts = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentAttemptStore(
            new CrestApps.OrchardCore.Transactions.Models.PaymentAttempt
            {
                ItemId = "attempt-gift",
                SessionId = "session-b",
                ProviderKey = "gift-card",
                State = CrestApps.OrchardCore.Transactions.Models.PaymentAttemptState.Succeeded,
                ConfirmedAmount = 15m,
                TransactionId = "txn-gift",
                Currency = "USD",
            },
            new CrestApps.OrchardCore.Transactions.Models.PaymentAttempt
            {
                ItemId = "attempt-card",
                SessionId = "session-b",
                ProviderKey = "card",
                State = CrestApps.OrchardCore.Transactions.Models.PaymentAttemptState.Succeeded,
                ConfirmedAmount = 25m,
                TransactionId = "txn-card",
                Currency = "USD",
            });

        var issues = new List<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>();
        var recorder = new Mock<CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<CrestApps.OrchardCore.Transactions.Models.PaymentIssue, CancellationToken>((issue, _) => issues.Add(issue))
            .ReturnsAsync(true);

        var handler = new OrderCheckoutHandler(_orders, CreateService(), [], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>(), attempts, recorder.Object);
        var session = new CheckoutSession { SessionId = "session-b", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Currency = "USD" };

        // Act
        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        // Assert
        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, issue => issue.ProviderKey == "gift-card" && issue.ProviderReference == "txn-gift" && issue.Amount == 15m);
        Assert.Contains(issues, issue => issue.ProviderKey == "card" && issue.ProviderReference == "txn-card" && issue.Amount == 25m);
    }

    /// <summary>
    /// A payment on its way when the store canceled the order arrived later and made the order paid again, though what it
    /// sold was let go. The order stays canceled and the payment is put in front of the store to refund.
    /// </summary>
    [Fact]
    public async Task APaymentThatArrivesAfterTheStoreCanceledTheOrder_IsRecordedForARefund_AndTheOrderStaysCanceled()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, CancelReason = OrderCancelReason.CanceledByStore, CheckoutSessionId = "session-b", Currency = "USD", Total = 40m };
        _orders.Orders.Add(order);

        var attempts = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentAttemptStore(new CrestApps.OrchardCore.Transactions.Models.PaymentAttempt
        {
            ItemId = "attempt-b",
            SessionId = "session-b",
            ProviderKey = "card",
            State = CrestApps.OrchardCore.Transactions.Models.PaymentAttemptState.Succeeded,
            ConfirmedAmount = 40m,
            TransactionId = "txn-b",
            Currency = "USD",
        });

        var issues = new List<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>();
        var recorder = new Mock<CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<CrestApps.OrchardCore.Transactions.Models.PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<CrestApps.OrchardCore.Transactions.Models.PaymentIssue, CancellationToken>((issue, _) => issues.Add(issue))
            .ReturnsAsync(true);

        var paid = new Mock<IOrderEventHandler>(MockBehavior.Strict);
        var handler = new OrderCheckoutHandler(_orders, CreateService(), [paid.Object], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>(), attempts, recorder.Object);
        var session = new CheckoutSession { SessionId = "session-b", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Currency = "USD" };
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 40m, LineItems = [new CheckoutLineItem { ItemId = "mug", Quantity = 1, UnitPrice = 40m }] });

        // Act
        await handler.CompletingAsync(new CheckoutFlowCompletingContext(new CheckoutFlow(session)));

        // Assert
        Assert.Equal(OrderStatus.Canceled, order.Status);
        var issue = Assert.Single(issues);
        Assert.Equal(CrestApps.OrchardCore.Transactions.Models.PaymentIssueKinds.PaymentNotApplied, issue.Kind);
        Assert.Equal("txn-b", issue.ProviderReference);
        Assert.Equal(40m, issue.Amount);
        Assert.Contains("canceled", issue.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Issue 1794: a checkout whose payment succeeded without completing was canceled, and its money was kept with nothing to
    /// show for it. It is recorded for a refund, saying where the order stands.
    /// </summary>
    [Theory]
    [InlineData(OrderStatus.Canceled, "had been canceled")]
    [InlineData(OrderStatus.Paid, "had already been paid through another checkout")]
    [InlineData(OrderStatus.AwaitingPayment, "was still unpaid when its checkout was canceled")]
    [InlineData(null, "no longer exists")]
    public async Task ACanceledCheckoutWhosePaymentSucceeded_RecordsItForARefund(OrderStatus? status, string why)
    {
        // Arrange
        if (status is not null)
        {
            _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = status.Value, CheckoutSessionId = "session-a", Currency = "USD" });
        }

        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("txn-b", 36m, 4m)]);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, "session-b", "txn-b", 40m), (issue.Kind, issue.ReferenceId, issue.ProviderReference, issue.Amount));
        Assert.Equal($"Refund this payment, or apply it by hand: order {(status is null ? "order-1" : "261013-AAAAAA")} {why}, so this payment was not applied to it.", issue.Message);
    }

    /// <summary>
    /// The order's page can still refund the checkout the order names, and knows what was given back since, so the issue sends
    /// staff there: two people working from two places could each give the money back. An order the store sent to be paid
    /// goes back to a draft that names no checkout, so its page can't.
    /// </summary>
    [Theory]
    [InlineData(OrderStatus.Canceled, "session-b", true, true)]
    [InlineData(OrderStatus.AwaitingPayment, "session-b", false, true)]
    [InlineData(OrderStatus.AwaitingPayment, "session-b", true, false)]
    [InlineData(OrderStatus.Canceled, "session-a", true, false)]
    public async Task TheIssue_SendsStaffToTheOrdersPage_OnlyWhenItCanRefundThePayment(OrderStatus status, string ordersCheckout, bool sentByTheStore, bool toTheOrder)
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = status, CheckoutSessionId = ordersCheckout, Invoice = sentByTheStore ? new OrderInvoice() : null, Currency = "USD" });
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("txn-b", 40m)]);

        // Assert
        Assert.StartsWith(toTheOrder ? "Refund this payment from the order's page, or apply" : "Refund this payment, or apply", Assert.Single(issues).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The order's page looks refunds up by transaction id only, so it takes off one of another sale with the same id, such as
    /// an approval code, and one made at the provider. It can't refund a payment without a transaction id either.
    /// </summary>
    [Theory]
    [InlineData("txn-b", null, null, true)]
    [InlineData("txn-b", "attempt-of-another-sale", RefundStatus.Succeeded, false)]
    [InlineData("txn-b", "attempt-of-another-sale", RefundStatus.Failed, true)]
    [InlineData("txn-b", null, RefundStatus.Succeeded, false)]
    [InlineData(null, null, null, false)]
    public async Task TheIssue_DoesNotSendStaffToTheOrdersPage_WhenItCountsAnotherRefund(string transactionId, string refundOf, RefundStatus? refund, bool toTheOrder)
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, CheckoutSessionId = "session-b", Currency = "USD" });
        var refunds = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore();
        var issues = new List<PaymentIssue>();

        if (refund is { } status)
        {
            await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = transactionId, OriginalAttemptId = refundOf, RefundGrossAmount = 40m, Status = status, Currency = "USD" }, TestContext.Current.CancellationToken);
        }

        // Act
        await CancelCheckoutAsync(issues, [Payment(transactionId, 40m)], refunds);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal(40m, issue.Amount);
        Assert.StartsWith(toTheOrder ? "Refund this payment from the order's page, or apply" : "Refund this payment, or apply", issue.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// What was given back, or waits for staff to give it back by hand, isn't asked for again. A refund the provider hasn't
    /// confirmed can still fail, and then nobody would look for the money, so the payment is listed and the issue says so.
    /// </summary>
    [Theory]
    [InlineData(RefundStatus.Succeeded, 40, null, false)]
    [InlineData(RefundStatus.PendingManualReview, 40, null, false)]
    [InlineData(RefundStatus.Succeeded, 15, 25, false)]
    [InlineData(RefundStatus.Failed, 40, 40, false)]
    [InlineData(RefundStatus.Canceled, 40, 40, false)]
    [InlineData(RefundStatus.Requested, 40, 40, true)]
    [InlineData(RefundStatus.Pending, 40, 40, true)]
    public async Task ACanceledCheckoutWhosePaymentWasRefunded_RecordsWhatIsNotBackForCertain(RefundStatus status, int refunded, int? expected, bool saysItIsOpen)
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, CheckoutSessionId = "session-b", Currency = "USD" });
        var refunds = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore();
        await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = "txn-b", OriginalAttemptId = "attempt-txn-b", RefundGrossAmount = refunded, Status = status, Currency = "USD" }, TestContext.Current.CancellationToken);
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("txn-b", 40m)], refunds);

        // Assert
        Assert.Equal(expected is null ? [] : [(decimal?)expected], issues.Select(issue => issue.Amount));
        Assert.Equal(saysItIsOpen, issues.Exists(issue => issue.Message.Contains("A refund of it is still open under Refunds", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A refund made at the provider names no payment of this store, and can be a refunded total that covers the refunds made
    /// here too. It isn't taken off, which could hide money the payment still holds; the issue says to look at the provider,
    /// whether or not staff have settled it.
    /// </summary>
    [Theory]
    [InlineData(RefundStatus.PendingManualReview, null, true)]
    [InlineData(RefundStatus.Succeeded, null, true)]
    [InlineData(RefundStatus.Succeeded, "re_1", true)]
    [InlineData(RefundStatus.Canceled, null, false)]
    public async Task ARefundMadeAtTheProvider_IsNamedInTheIssue_AndNotTakenOff(RefundStatus status, string reference, bool saysSo)
    {
        // Arrange: 20 of 40 was refunded here, and the provider reported a refunded total of 20.
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });
        var refunds = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore();
        await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = "txn-b", OriginalAttemptId = "attempt-txn-b", RefundGrossAmount = 20m, Status = RefundStatus.Succeeded, ProviderRefundReference = "re_1", Currency = "USD" }, TestContext.Current.CancellationToken);
        await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = "txn-b", RefundGrossAmount = 20m, Status = status, ProviderRefundReference = reference, Currency = "USD" }, TestContext.Current.CancellationToken);
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("txn-b", 40m)], refunds);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal(20m, issue.Amount);
        Assert.Equal(saysSo, issue.Message.EndsWith(" The payment provider reported a refund of it that wasn't made here: check there how much is left.", StringComparison.Ordinal));
    }

    /// <summary>
    /// A counter card's transaction id is the approval code staff typed, which another sale can have too.
    /// </summary>
    [Fact]
    public async Task ARefundOfAnotherSaleWithTheSameTransactionId_IsNotTakenOff()
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });
        var refunds = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore();
        await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = "pos_card_123456", OriginalAttemptId = "another-sale", RefundGrossAmount = 40m, Status = RefundStatus.Succeeded, Currency = "USD" }, TestContext.Current.CancellationToken);
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("pos_card_123456", 40m)], refunds);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal(40m, issue.Amount);
        Assert.EndsWith("so this payment was not applied to it.", issue.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Store credit refunds no payment, and the order may name another checkout by now than the one it was given for, so the
    /// payment stays listed in full and the issue says what was given.
    /// </summary>
    [Theory]
    [InlineData("session-a")]
    [InlineData("session-b")]
    public async Task ACanceledCheckoutOfAnOrderGivenStoreCredit_SaysSoInTheIssue(string ordersCheckout)
    {
        // Arrange
        _orders.Orders.Add(new Order
        {
            ItemId = "order-1",
            OrderNumber = "261013-AAAAAA",
            Status = OrderStatus.Canceled,
            CheckoutSessionId = ordersCheckout,
            Currency = "USD",
            Refunds = [new OrderRefund { RefundId = "store-credit:1", Amount = 40m, Currency = "USD" }, new OrderRefund { RefundId = "refund-1", Amount = 9m, Currency = "USD" }],
        });
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [Payment("txn-b", 40m)]);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal(40m, issue.Amount);
        Assert.EndsWith(" USD 40.00 was given back for this order as store credit: take that into account.", issue.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The recorder answers instead of throwing when it can't save. Nothing looks at a canceled checkout again, so the checkout
    /// then stays open, and its money is found by the next try or the sweep.
    /// </summary>
    [Fact]
    public async Task ACanceledCheckoutWhoseMoneyCantBeRecorded_IsNotCanceled()
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => CancelCheckoutAsync([], [Payment("txn-b", 40m)], records: false));
        await CancelCheckoutAsync([], [], records: false);
    }

    [Fact]
    public async Task ACanceledCheckoutThatTookNoMoney_RecordsNothing()
    {
        // Arrange: a promise to pay later, a payment that failed, one that was free, and one of something else than an order.
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });
        var failed = Payment("txn-failed", 40m);
        failed.State = PaymentAttemptState.Failed;
        var promised = Payment("txn-later", 40m);
        promised.ProviderKey = "pay-later";
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [failed, promised, Payment("txn-free", 0m)]);
        await CancelCheckoutAsync(issues, [Payment("txn-b", 40m)], referenceType: "Transaction");

        // Assert
        Assert.Empty(issues);
    }

    /// <summary>
    /// A promise to pay later isn't listed, but only its payment method says that it is one. With that method turned off the
    /// money may have been taken or not, so the issue has staff find out before they refund it.
    /// </summary>
    [Theory]
    [InlineData("card", false)]
    [InlineData("turned-off", true)]
    public async Task ThePaymentOfAMethodThatIsTurnedOff_IsListedToBeCheckedFirst(string providerKey, bool checkFirst)
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });
        var payment = Payment("txn-b", 40m);
        payment.ProviderKey = providerKey;
        var issues = new List<PaymentIssue>();

        // Act
        await CancelCheckoutAsync(issues, [payment]);

        // Assert
        Assert.Equal(checkFirst, Assert.Single(issues).Message.EndsWith(" The payment method is turned off now, so check first whether the money was taken: it may have been a promise to pay later.", StringComparison.Ordinal));
    }

    /// <summary>
    /// A checkout that fails asks for its payments back, and lists one it couldn't ask for. Canceled afterwards, it lists only
    /// what nothing names yet: a payment whose refund was turned down, or that has no transaction to refund.
    /// </summary>
    [Theory]
    [InlineData("txn-b", null, false)]
    [InlineData("txn-b", RefundStatus.Succeeded, false)]
    [InlineData("txn-b", RefundStatus.PendingManualReview, false)]
    [InlineData("txn-b", RefundStatus.Requested, false)]
    [InlineData("txn-b", RefundStatus.Pending, false)]
    [InlineData("txn-b", RefundStatus.Failed, true)]
    [InlineData("txn-b", RefundStatus.Canceled, true)]
    [InlineData(null, null, true)]
    public async Task ACanceledCheckoutThatHadFailed_ListsOnlyMoneyNothingNamesYet(string transactionId, RefundStatus? refund, bool listed)
    {
        // Arrange
        _orders.Orders.Add(new Order { ItemId = "order-1", OrderNumber = "261013-AAAAAA", Status = OrderStatus.Canceled, Currency = "USD" });
        var refunds = new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore();
        var issues = new List<PaymentIssue>();

        if (refund is { } status)
        {
            await refunds.CreateAsync(new PaymentRefund { OriginalTransactionId = transactionId, OriginalAttemptId = "attempt-" + transactionId, RefundGrossAmount = 40m, Status = status, Currency = "USD" }, TestContext.Current.CancellationToken);
        }

        // Act
        await CancelCheckoutAsync(issues, [Payment(transactionId, 40m)], refunds, status: CheckoutSessionStatus.Failed);

        // Assert
        Assert.Equal(listed ? [(decimal?)40m] : [], issues.Select(issue => issue.Amount));
    }

    private static PaymentAttempt Payment(string transactionId, decimal amount, decimal taxAmount = 0m)
        => new()
        {
            ItemId = "attempt-" + transactionId,
            SessionId = "session-b",
            ProviderKey = "card",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = amount,
            ConfirmedTaxAmount = taxAmount,
            TransactionId = transactionId,
            Currency = "USD",
        };

    // Tells the order's checkout handler that the checkout 'session-b' with these payments is being canceled.
    private async Task CancelCheckoutAsync(List<PaymentIssue> issues, PaymentAttempt[] payments, IPaymentRefundStore refunds = null, string referenceType = CheckoutReferenceTypes.Order, bool records = true, CheckoutSessionStatus status = CheckoutSessionStatus.PaymentPending)
    {
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => issues.Add(issue))
            .ReturnsAsync(records);

        var payLater = new Mock<ICheckoutPaymentProvider>();
        payLater.Setup(value => value.Capabilities).Returns(new PaymentProviderCapabilities { DefersPayment = true });

        var providers = new Mock<ICheckoutPaymentProviderResolver>();
        providers.Setup(value => value.GetProvider("pay-later")).Returns(payLater.Object);
        providers.Setup(value => value.GetProvider("card")).Returns(Mock.Of<ICheckoutPaymentProvider>());

        var handler = new OrderCheckoutHandler(
            _orders,
            CreateService(),
            [],
            _carts,
            providers.Object,
            Clock(),
            NullLogger<OrderCheckoutHandler>.Instance,
            new PassThroughStringLocalizer<OrderCheckoutHandler>(),
            new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentAttemptStore(payments),
            recorder.Object,
            refunds ?? new CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore());

        var session = new CheckoutSession { SessionId = "session-b", ReferenceType = referenceType, ReferenceId = "order-1", Status = status, Currency = "USD" };

        await handler.CancelingAsync(new CheckoutFlowCancelingContext(new CheckoutFlow(session), "abandoned"), TestContext.Current.CancellationToken);
    }

    private OrderCheckoutHandler CreateHandler()
        => new(_orders, CreateService(), [], _carts, Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentProviderResolver>(), Clock(), NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>());

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(_now);

        return clock.Object;
    }

    private sealed class FakeOrderStore : IOrderStore
    {
        public List<Order> Orders { get; } = [];

        public ValueTask<Order> FindByIdAsync(string orderId, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Orders.FirstOrDefault(order => order.ItemId == orderId));

        public Task<Order> FindByNumberAsync(string orderNumber, CancellationToken cancellationToken = default)
            => Task.FromResult(Orders.FirstOrDefault(order => order.OrderNumber == orderNumber));

        public Task<IReadOnlyList<Order>> ListUnpaidByCartAsync(string cartId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Order>>(Orders.Where(order => order.CartId == cartId && order.Status is OrderStatus.Draft or OrderStatus.AwaitingPayment).ToArray());

        public Task<(int Count, IReadOnlyList<Order> Orders)> PageAsync(OrderQuery query, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(int, IReadOnlyList<Order>)>((Orders.Count, Orders.Skip(skip).Take(take).ToArray()));

        public ValueTask CreateAsync(Order order, CancellationToken cancellationToken = default)
        {
            Orders.Add(order);

            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(Order order, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private sealed class FakeCartStore : ICartStore
    {
        public List<Cart> Carts { get; } = [];

        public ValueTask<Cart> FindByIdAsync(string cartId, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Carts.FirstOrDefault(cart => cart.ItemId == cartId));

        public Task<Cart> FindByUserAsync(string userId, CancellationToken cancellationToken = default)
            => Task.FromResult<Cart>(null);

        public Task<Cart> FindByGuestTokenHashAsync(string guestTokenHash, CancellationToken cancellationToken = default)
            => Task.FromResult<Cart>(null);

        public Task<IReadOnlyList<Cart>> ListExpiredAsync(DateTime nowUtc, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Cart>>([]);

        public ValueTask CreateAsync(Cart cart, CancellationToken cancellationToken = default)
        {
            Carts.Add(cart);

            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(Cart cart, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public ValueTask<bool> DeleteAsync(Cart cart, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Carts.Remove(cart));
    }
}
