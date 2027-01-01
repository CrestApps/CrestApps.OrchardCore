using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Shipping.Handlers;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// An order is shipped in one or several parts, each with its carrier and tracking link, and knows how much of it has
/// left.
/// </summary>
public sealed class ShipmentServiceTests
{
    private static readonly DateTime _now = new(2026, 10, 17, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeShipmentStore _shipments = new();
    private readonly List<string> _events = [];
    private readonly Order _order = new()
    {
        ItemId = "order-1",
        OrderNumber = "261017-SHIP01",
        Status = OrderStatus.Paid,
        CustomerName = "Sam Lee",
        CustomerEmail = "sam@example.com",
        Lines =
        [
            Line("cap", "Contoso Cap", 3, ProductType.Good),
            Line("mug", "Mug", 1, ProductType.Good),
            Line("ebook", "Guide", 1, ProductType.Digital),
        ],
    };

    [Fact]
    public async Task AnOrderShippedInTwoParts_ShowsBoth_EachWithItsTrackingLink()
    {
        var service = CreateService();

        var first = await service.CreateAsync(_order, [new("cap", 2)], new ShipmentDetails("UPS", "1Z999"), ship: true, TestContext.Current.CancellationToken);

        Assert.True(first.Succeeded);
        Assert.Equal(OrderFulfillmentStatus.PartiallyFulfilled, _order.FulfillmentStatus);
        Assert.Equal(new Dictionary<string, int> { ["cap"] = 1, ["mug"] = 1 }, await service.GetRemainingAsync(_order, TestContext.Current.CancellationToken));

        var second = await service.CreateAsync(_order, [new("cap", 1), new("mug", 1)], new ShipmentDetails("DHL", "JD0042", "https://track.example.com/JD0042"), ship: true, TestContext.Current.CancellationToken);

        Assert.True(second.Succeeded);
        Assert.Equal(OrderFulfillmentStatus.Fulfilled, _order.FulfillmentStatus);
        Assert.Empty(await service.GetRemainingAsync(_order, TestContext.Current.CancellationToken));

        var shipments = await _shipments.ListByOrderAsync("order-1", TestContext.Current.CancellationToken);

        // The carrier's link from the settings, with the number in it; a link given is kept.
        Assert.Equal([(1, "https://www.ups.com/track?tracknum=1Z999"), (2, "https://track.example.com/JD0042")], shipments.Select(shipment => (shipment.Number, shipment.TrackingUrl)));
        Assert.All(shipments, shipment => Assert.Equal((ShipmentStatus.Shipped, _now), (shipment.Status, shipment.ShippedUtc.Value)));
        Assert.Equal(["Created:1", "Shipped:1", "Created:2", "Shipped:2"], _events);
    }

    /// <summary>
    /// The page that marks a waiting shipment shipped posts its carrier and number, not the link that was stored with them,
    /// so the link a bought label or the shipment's own form had given was lost and the buyer got none.
    /// </summary>
    [Theory]
    [InlineData("DHL", "JD0042", "https://track.example.com/JD0042")]
    [InlineData("DHL", "JD0043", null)]
    [InlineData("UPS", "JD0042", "https://www.ups.com/track?tracknum=JD0042")]
    public async Task ShippingAWaitingShipment_KeepsItsTrackingLink_WhileTheCarrierAndNumberAreTheSame(string carrier, string number, string expected)
    {
        // Arrange
        var service = CreateService();
        var waiting = (await service.CreateAsync(_order, [new("cap", 3)], new ShipmentDetails("DHL", "JD0042", "https://track.example.com/JD0042"), ship: false, TestContext.Current.CancellationToken)).Shipment;

        // Act
        await service.ShipAsync(waiting, new ShipmentDetails(carrier, number), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((ShipmentStatus.Shipped, expected), (waiting.Status, waiting.TrackingUrl));
    }

    [Fact]
    public async Task APendingShipment_SetsItemsAside_ButTheOrderIsntShippedUntilItLeaves()
    {
        var service = CreateService();

        var packing = (await service.CreateAsync(_order, [new("cap", 3), new("mug", 1)], new ShipmentDetails(null, null), ship: false, TestContext.Current.CancellationToken)).Shipment;

        Assert.Equal(ShipmentStatus.Pending, packing.Status);
        Assert.Equal(OrderFulfillmentStatus.Unfulfilled, _order.FulfillmentStatus);
        Assert.Empty(await service.GetRemainingAsync(_order, TestContext.Current.CancellationToken));

        // Delivered only follows shipped.
        Assert.Equal(ShipmentError.InvalidStatus, (await service.DeliverAsync(packing, TestContext.Current.CancellationToken)).Error);

        Assert.True((await service.ShipAsync(packing, new ShipmentDetails("UPS", "1Z111"), TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(OrderFulfillmentStatus.Fulfilled, _order.FulfillmentStatus);
        Assert.Equal("https://www.ups.com/track?tracknum=1Z111", packing.TrackingUrl);

        Assert.True((await service.DeliverAsync(packing, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal((ShipmentStatus.Delivered, _now), (packing.Status, packing.DeliveredUtc.Value));
        Assert.Equal(OrderFulfillmentStatus.Fulfilled, _order.FulfillmentStatus);
    }

    [Fact]
    public async Task RemovingAPendingShipment_OrAReturn_PutsItsItemsBack()
    {
        var service = CreateService();

        var packing = (await service.CreateAsync(_order, [new("mug", 1)], new ShipmentDetails(null, null), ship: false, TestContext.Current.CancellationToken)).Shipment;

        Assert.True((await service.DeleteAsync(packing, cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(1, (await service.GetRemainingAsync(_order, TestContext.Current.CancellationToken))["mug"]);

        var sent = (await service.CreateAsync(_order, [new("cap", 3), new("mug", 1)], new ShipmentDetails("UPS", "1Z222"), ship: true, TestContext.Current.CancellationToken)).Shipment;

        // A shipment that left can't be removed, only returned.
        Assert.Equal(ShipmentError.InvalidStatus, (await service.DeleteAsync(sent, cancellationToken: TestContext.Current.CancellationToken)).Error);
        Assert.True((await service.ReturnAsync(sent, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(OrderFulfillmentStatus.Unfulfilled, _order.FulfillmentStatus);
        Assert.Equal(new Dictionary<string, int> { ["cap"] = 3, ["mug"] = 1 }, await service.GetRemainingAsync(_order, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A label that was paid for goes with its shipment, so removing one takes a caller that says so.
    /// </summary>
    /// <param name="labelUrl">Where the label is printed from, if the carrier said.</param>
    [Theory]
    [InlineData("https://labels.example.com/1.pdf")]
    [InlineData(null)]
    public async Task RemovingAShipmentWithALabel_TakesSayingSo(string labelUrl)
    {
        // Arrange
        var service = CreateService();
        var shipment = (await service.CreateAsync(_order, [new("cap", 2)], details: null, ship: false, TestContext.Current.CancellationToken)).Shipment;

        shipment.LabelUrl = labelUrl;
        shipment.LabelCost = 7.5m;

        // Act
        var refused = await service.DeleteAsync(shipment, cancellationToken: TestContext.Current.CancellationToken);
        var kept = await _shipments.FindByIdAsync(shipment.ItemId, TestContext.Current.CancellationToken);
        var removed = await service.DeleteAsync(shipment, withLabel: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((ShipmentError.HasLabel, ShipmentError.None), (refused.Error, removed.Error));
        Assert.NotNull(kept);
        Assert.Null(await _shipments.FindByIdAsync(shipment.ItemId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OnlyAPaidOrdersGoods_AreShipped_AndNeverMoreThanIsLeft()
    {
        var service = CreateService();

        Assert.Equal(ShipmentError.TooMany, (await service.CreateAsync(_order, [new("cap", 4)], null, ship: true, TestContext.Current.CancellationToken)).Error);
        Assert.Equal(ShipmentError.TooMany, (await service.CreateAsync(_order, [new("ebook", 1)], null, ship: true, TestContext.Current.CancellationToken)).Error);
        Assert.Equal(ShipmentError.NothingToShip, (await service.CreateAsync(_order, [new("cap", 0)], null, ship: true, TestContext.Current.CancellationToken)).Error);

        _order.Status = OrderStatus.AwaitingPayment;

        Assert.Equal(ShipmentError.OrderNotPaid, (await service.CreateAsync(_order, [new("cap", 1)], null, ship: true, TestContext.Current.CancellationToken)).Error);
        Assert.Empty(await _shipments.ListByOrderAsync("order-1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OnlyWebTrackingLinks_AreKept()
    {
        var service = CreateService();

        var shipment = (await service.CreateAsync(_order, [new("mug", 1)], new ShipmentDetails("Courier", "C-1", "javascript:alert(1)"), ship: true, TestContext.Current.CancellationToken)).Shipment;

        Assert.Null(shipment.TrackingUrl);
    }

    [Fact]
    public void AnOrderWithoutGoods_HasNoFulfillmentStatus()
    {
        var order = new Order { Lines = [Line("ebook", "Guide", 1, ProductType.Digital)] };

        Assert.Null(DefaultShipmentService.GetFulfillmentStatus(order, []));
        Assert.Empty(DefaultShipmentService.GetRemaining(order, []));
    }

    [Fact]
    public void AnOrderPickedUp_IsEmailedAsReadyForPickup_WithWhereAndWhatToKnow()
    {
        var order = new Order
        {
            OrderNumber = "261018-PICK01",
            CustomerName = "Sam",
            ShippingAddress = new Address { Name = "Downtown store", AddressLine1 = "1 Main St", City = "Seattle", Country = "US" },
            Shipping = new OrderShipping { ProviderName = OrderShipping.PickupProviderName, Name = "Pick up at Downtown store", Description = "Bring your order number." },
        };
        var shipment = new Shipment { Lines = [new ShipmentLine { LineId = "cap", Title = "Contoso Cap", Quantity = 1 }] };

        var email = new ShipmentEmailBuilder(HtmlEncoder.Default, new PassThroughStringLocalizer<ShipmentEmailBuilder>()).Build(order, shipment);

        Assert.True(order.Shipping.IsPickup);
        Assert.Equal("Your order 261018-PICK01 is ready for pickup", email.Subject);
        Assert.Contains("Collect it from Downtown store, 1 Main St, Seattle.", email.Text);
        Assert.Contains("Bring your order number.", email.Html);
        Assert.DoesNotContain("on its way", email.Text);
    }

    [Fact]
    public async Task TheBuyerIsEmailedOnce_WhenAShipmentLeaves_WithItsTrackingLink()
    {
        var sent = new List<MailMessage>();
        var service = CreateService(EmailHandler(sent));
        var shipment = (await service.CreateAsync(_order, [new("cap", 2)], new ShipmentDetails("UPS", "1Z333"), ship: true, TestContext.Current.CancellationToken)).Shipment;

        var message = Assert.Single(sent);
        Assert.Equal("sam@example.com", message.To);
        Assert.Contains("261017-SHIP01", message.Subject);
        Assert.Contains("2 × Contoso Cap", message.TextBody);
        Assert.Contains("https://www.ups.com/track?tracknum=1Z333", message.TextBody);
        Assert.Contains("https://store.example.com/orders/view/token", message.HtmlBody);
        Assert.Equal(_now, shipment.ShippedEmailSentUtc);

        // Delivered tells the buyer nothing more by email.
        await service.DeliverAsync(shipment, TestContext.Current.CancellationToken);

        Assert.Single(sent);
    }

    /// <summary>
    /// The buyer was emailed, and then the shipping failed, so the shipment is still waiting. They hear again only when it
    /// leaves with another tracking number than the one they were told.
    /// </summary>
    /// <param name="number">The number it leaves with.</param>
    /// <param name="emails">How many emails that sends.</param>
    [Theory]
    [InlineData("94001", 0)]
    [InlineData("1Z999", 1)]
    public async Task ABuyerAlreadyEmailed_IsEmailedAgain_OnlyForAnotherParcel(string number, int emails)
    {
        // Arrange
        var sent = new List<MailMessage>();
        var service = CreateService(EmailHandler(sent));
        var shipment = (await service.CreateAsync(_order, [new("cap", 2)], new ShipmentDetails("USPS", "94001"), ship: false, TestContext.Current.CancellationToken)).Shipment;

        shipment.ShippedEmailSentUtc = _now.AddHours(-1);
        shipment.ShippedEmailTrackingNumber = "94001";

        // Act
        await service.ShipAsync(shipment, new ShipmentDetails("USPS", number), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(emails, sent.Count);
        Assert.Equal(number, shipment.ShippedEmailTrackingNumber);
    }

    /// <summary>
    /// The carrier delivered a parcel whose shipment nobody had marked shipped. The buyer has it, so they aren't told that it is on
    /// its way.
    /// </summary>
    /// <param name="status">What the carrier said last.</param>
    /// <param name="emails">How many emails shipping it sends.</param>
    [Theory]
    [InlineData("Delivered", 0)]
    [InlineData("In transit", 1)]
    public async Task ABuyerWhoseParcelArrived_IsntToldThatItIsOnItsWay(string status, int emails)
    {
        // Arrange
        var sent = new List<MailMessage>();
        var service = CreateService(EmailHandler(sent));
        var shipment = (await service.CreateAsync(_order, [new("cap", 2)], new ShipmentDetails("USPS", "94001"), ship: false, TestContext.Current.CancellationToken)).Shipment;

        shipment.TrackingStatus = status;

        // Act
        await service.ShipAsync(shipment, details: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((ShipmentStatus.Shipped, emails), (shipment.Status, sent.Count));
    }

    /// <summary>
    /// A bought label's parcel is followed while its shipment still waits. When the shipment leaves as another parcel, what the
    /// carrier said about the first one isn't shown beside the new number.
    /// </summary>
    /// <param name="number">The number it leaves with.</param>
    /// <param name="status">The carrier's word that is left on it.</param>
    [Theory]
    [InlineData("94001", "Pre transit")]
    [InlineData("1Z999", null)]
    public async Task WhatTheCarrierSaid_StaysOnlyWithItsParcel(string number, string status)
    {
        // Arrange
        var service = CreateService();
        var shipment = (await service.CreateAsync(_order, [new("cap", 2)], new ShipmentDetails("USPS", "94001"), ship: false, TestContext.Current.CancellationToken)).Shipment;

        shipment.TrackingStatus = "Pre transit";
        shipment.TrackingEvents = [new ShipmentTrackingEvent { Utc = _now, Status = "Pre transit" }];

        // Act
        await service.ShipAsync(shipment, new ShipmentDetails("USPS", number), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((status, status is null ? 0 : 1), (shipment.TrackingStatus, shipment.TrackingEvents.Count));
    }

    private static ShippedEmailShipmentHandler EmailHandler(List<MailMessage> sent)
    {
        var email = new Mock<IEmailService>();
        email.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<MailMessage, string, CancellationToken>((message, _, _) => sent.Add(message))
            .ReturnsAsync(Result.Success());

        var links = new Mock<IOrderLinkService>();
        links.Setup(link => link.CreateUrlAsync(It.IsAny<Order>())).ReturnsAsync("https://store.example.com/orders/view/token");

        return new ShippedEmailShipmentHandler(
            SiteService(),
            new ShipmentEmailBuilder(HtmlEncoder.Default, new PassThroughStringLocalizer<ShipmentEmailBuilder>()),
            links.Object,
            CommerceEmailSenders.Create(new ServiceCollection().AddSingleton(email.Object).BuildServiceProvider()),
            Clock());
    }

    private DefaultShipmentService CreateService(params IShipmentEventHandler[] extra)
    {
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_order);

        return new DefaultShipmentService(_shipments, orders.Object, SiteService(), [new RecordingHandler(_events), .. extra], Clock());
    }

    private static ISiteService SiteService()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<ShippingSettings>()).Returns(new ShippingSettings
        {
            Carriers = [new ShippingCarrier { Name = "UPS", TrackingUrlTemplate = "https://www.ups.com/track?tracknum={0}" }],
        });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }

    private static OrderLine Line(string id, string title, int quantity, ProductType type)
        => new() { LineId = id, ContentItemId = id, Title = title, Quantity = quantity, UnitPrice = 10m, LineTotal = quantity * 10m, ProductType = type };

    private sealed class RecordingHandler : IShipmentEventHandler
    {
        private readonly List<string> _events;

        public RecordingHandler(List<string> events)
        {
            _events = events;
        }

        public Task CreatedAsync(ShipmentContext context)
            => Record("Created", context);

        public Task ShippedAsync(ShipmentContext context)
            => Record("Shipped", context);

        public Task DeliveredAsync(ShipmentContext context)
            => Record("Delivered", context);

        public Task ReturnedAsync(ShipmentContext context)
            => Record("Returned", context);

        private Task Record(string name, ShipmentContext context)
        {
            _events.Add($"{name}:{context.Shipment.Number}");

            return Task.CompletedTask;
        }
    }

    private sealed class FakeShipmentStore : IShipmentStore
    {
        private readonly List<Shipment> _shipments = [];

        public ValueTask<Shipment> FindByIdAsync(string shipmentId, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_shipments.FirstOrDefault(shipment => shipment.ItemId == shipmentId));

        public Task<Shipment> FindByTrackingNumberAsync(string trackingNumber, CancellationToken cancellationToken = default)
            => Task.FromResult(_shipments.FirstOrDefault(shipment => shipment.TrackingNumber == trackingNumber));

        public Task<IReadOnlyList<Shipment>> ListByOrderAsync(string orderId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Shipment>>([.. _shipments.Where(shipment => shipment.OrderId == orderId).OrderBy(shipment => shipment.Number)]);

        public ValueTask CreateAsync(Shipment shipment, CancellationToken cancellationToken = default)
        {
            _shipments.Add(shipment);

            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(Shipment shipment, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public ValueTask<bool> DeleteAsync(Shipment shipment, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_shipments.Remove(shipment));
    }
}
