using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Shipping.AI;

/// <summary>
/// The shipment, label and rate tools run for whoever may chat with the AI without checking permissions, report a
/// missing shipment, and buy a label only for a rate quoted for that shipment, at the quoted price.
/// </summary>
public sealed class ShippingToolTests
{
    private readonly Shipment _shipment = new()
    {
        ItemId = "shipment-1",
        OrderId = "order-1",
        OrderNumber = "1051",
        Number = 1,
        Status = ShipmentStatus.Pending,
        Lines = [new ShipmentLine { LineId = "line-1", Title = "Mug", Quantity = 2 }],
    };

    private readonly Mock<IShipmentStore> _shipments = new();
    private readonly Mock<IShipmentService> _shipmentService = new();
    private readonly Mock<IOrderStore> _orders = new();
    private readonly Mock<ICarrierProviderResolver> _carriers = new();
    private readonly Mock<ICarrierProvider> _carrier = new();
    private readonly FakeDistributedLock _locks = new();
    private readonly Address _shipFrom = new() { AddressLine1 = "1 Store Street", City = "Reno", Country = "US" };
    private readonly Order _order = new() { ItemId = "order-1", ShippingAddress = new Address { AddressLine1 = "1 Main Street", City = "Reno", Country = "US" } };

    public ShippingToolTests()
    {
        _shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(_shipment);
        _orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_order);
        _carrier.SetupGet(carrier => carrier.Name).Returns("EasyPost");
    }

    public static TheoryData<string> Tools => new()
    {
        GetOrderFulfillmentTool.TheName,
        CreateShipmentTool.TheName,
        ShipShipmentTool.TheName,
        UpdateShipmentStatusTool.TheName,
        DeleteShipmentTool.TheName,
        GetShipmentLabelRatesTool.TheName,
        BuyShipmentLabelTool.TheName,
        TestShippingRatesTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RunsForACallerHoldingNoPermission_AndChecksNone(string toolName)
    {
        // Arrange
        var services = Build(authorize: (_, _) => false);

        // Act
        var result = await InvokeAsync(toolName, services, []);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task DeleteShipment_RunsForACallerWhoIsNotSignedIn()
    {
        // Act
        var result = await InvokeAsync(DeleteShipmentTool.TheName, Build(signedIn: false), new() { ["shipmentId"] = "missing" });

        // Assert
        Assert.Equal("Nothing was done: no shipment has the id 'missing'. Use getOrderFulfillment to find it.", result);
        Assert.NotEmpty(_shipments.Invocations);
    }

    [Fact]
    public async Task DeleteShipment_SaysWhenTheShipmentIsMissing()
    {
        // Act
        var result = await InvokeAsync(DeleteShipmentTool.TheName, Build(), new() { ["shipmentId"] = "missing" });

        // Assert
        Assert.Equal("Nothing was done: no shipment has the id 'missing'. Use getOrderFulfillment to find it.", result);
        Assert.Empty(_shipmentService.Invocations);
    }

    /// <summary>
    /// Removing a shipment removes the label that was paid for it, which only a person on the order's page decides.
    /// </summary>
    [Fact]
    public async Task DeleteShipment_ThatHasALabel_IsLeftToAPerson()
    {
        // Arrange
        _shipmentService.Setup(service => service.DeleteAsync(_shipment, false, It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Fail(ShipmentError.HasLabel));

        // Act
        var result = await InvokeAsync(DeleteShipmentTool.TheName, Build(), new() { ["shipmentId"] = "shipment-1" });

        // Assert
        Assert.StartsWith("Nothing was done: the shipment has a label that was paid for", result, StringComparison.Ordinal);
        _shipmentService.Verify(service => service.DeleteAsync(It.IsAny<Shipment>(), true, It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A shipment with a label isn't quoted or sold another, and the answer says where the label it has is printed.
    /// </summary>
    /// <param name="labelUrl">The label's link, if it has one.</param>
    /// <param name="where">Where it is printed.</param>
    [Theory]
    [InlineData("https://labels.example.com/1.pdf", "Print it from the shipment.")]
    [InlineData(null, "Print it in the carrier account.")]
    public async Task AShipmentWithALabel_IsNotSoldAnother_AndTheAnswerSaysWhereToPrint(string labelUrl, string where)
    {
        // Arrange
        var services = await BuildWithQuoteAsync();

        _shipment.LabelUrl = labelUrl;
        _shipment.LabelCost = 7.5m;

        // Act
        var rates = await InvokeAsync(GetShipmentLabelRatesTool.TheName, services, new() { ["shipmentId"] = "shipment-1", ["weight"] = 2m });
        var purchase = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.Equal($"Nothing was quoted: shipment 1 already has its label. {where}", rates);
        Assert.Equal($"Nothing was bought: shipment 1 already has its label. {where}", purchase);
        _carrier.Verify(carrier => carrier.BuyLabelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheApprovalCard_NamesTheOrderTheItemsAndThePriceOfTheLabel()
    {
        // Arrange
        var services = await BuildWithQuoteAsync();

        _order.OrderNumber = "1051";
        _shipmentService.Setup(service => service.GetRemainingAsync(_order, It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, int> { ["line-1"] = 2, ["line-2"] = 1 });

        Task<string> SayAsync(string tool, Dictionary<string, object> arguments)
            => AgentToolTestContext.InvokeAsync(new ToolCallSentence<ShipmentCallDescriber>(tool), services, arguments);

        // Act
        var ship = await SayAsync(ShipShipmentTool.TheName, new() { ["shipmentId"] = "shipment-1", ["carrier"] = "UPS", ["trackingNumber"] = "1Z999" });
        var rest = await SayAsync(ShipShipmentTool.TheName, new() { ["orderId"] = "order-1" });
        var label = await SayAsync(BuyShipmentLabelTool.TheName, Buy("quote-1", "rate-1", 9.85m));
        var otherPrice = await SayAsync(BuyShipmentLabelTool.TheName, Buy("quote-1", "rate-1", 5m));
        var delete = await SayAsync(DeleteShipmentTool.TheName, new() { ["shipmentId"] = "shipment-1" });
        var unknown = await SayAsync(DeleteShipmentTool.TheName, new() { ["shipmentId"] = "missing" });
        _shipment.Status = ShipmentStatus.Shipped;
        var left = await SayAsync(DeleteShipmentTool.TheName, new() { ["shipmentId"] = "shipment-1" });

        // Assert
        Assert.Equal("Mark shipment 1 of order 1051 as shipped with UPS, tracking number 1Z999. The buyer is told when shipped e-mails are on.", ship);
        Assert.Equal("Ship the 3 items left of order 1051. The buyer is told when shipped e-mails are on.", rest);
        Assert.Equal("Buy a UPS Ground label for shipment 1 of order 1051, for $9.85 USD.", label);
        Assert.Equal("This will be refused: the price given for the label of shipment 1 is not one the carrier quoted.", otherPrice);
        Assert.Equal("Remove shipment 1 of order 1051. Its items are again among those to ship.", delete);
        Assert.Equal("This will be refused: the shipment was not found.", unknown);
        Assert.Equal("This will be refused: shipment 1 of order 1051 has already left.", left);
    }

    [Fact]
    public async Task DeleteShipment_RefusesWhileALabelIsBeingBought()
    {
        // Arrange
        _locks.Available = false;

        // Act
        var result = await InvokeAsync(DeleteShipmentTool.TheName, Build(), new() { ["shipmentId"] = "shipment-1" });

        // Assert
        Assert.StartsWith("Nothing was done: a label is being bought for shipment 1 right now.", result, StringComparison.Ordinal);
        Assert.Empty(_shipmentService.Invocations);
    }

    /// <summary>
    /// A chat message makes its tool calls with one session. YesSql cancels it when a commit fails and then drops every save without
    /// a word, so a call after one that collided said that it was done, or bought a label, and nothing was saved.
    /// </summary>
    [Fact]
    public async Task ACallAfterOneThatCollided_ChangesAndBuysNothing()
    {
        // Arrange
        var session = new Mock<YesSqlSession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyException(new Document()));

        var services = Build(configure: collection => collection.AddSingleton(session.Object));

        await KeepQuoteAsync(services);
        _shipment.Status = ShipmentStatus.Shipped;
        _shipmentService.Setup(service => service.DeliverAsync(_shipment, It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Success(_shipment));

        // Act
        var collided = await InvokeAsync(UpdateShipmentStatusTool.TheName, services, new() { ["shipmentId"] = "shipment-1", ["status"] = "delivered" });
        var change = await InvokeAsync(UpdateShipmentStatusTool.TheName, services, new() { ["shipmentId"] = "shipment-1", ["status"] = "delivered" });
        var purchase = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.StartsWith("Nothing was saved: the order or the shipment changed at the same moment.", collided, StringComparison.Ordinal);
        Assert.All([change, purchase], answer => Assert.StartsWith("Nothing was done: an earlier change in this message was refused", answer, StringComparison.Ordinal));
        _shipmentService.Verify(service => service.DeliverAsync(_shipment, It.IsAny<CancellationToken>()), Times.Once);
        _carrier.Verify(carrier => carrier.BuyLabelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BuyShipmentLabel_RefusesARateThatWasNotQuoted_OrAnotherPrice()
    {
        // Arrange
        var services = Build();

        await KeepQuoteAsync(services);

        // Act
        var unquoted = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-2", "rate-1", 9.85m));
        var otherPrice = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 5m));

        // Assert
        Assert.StartsWith("Nothing was bought: that quote is not one getShipmentLabelRates gave for this shipment", unquoted, StringComparison.Ordinal);
        Assert.Equal("Nothing was bought: the UPS Ground rate costs 9.85 USD, not what was given. Confirm that price.", otherPrice);
        Assert.Empty(_carriers.Invocations);
    }

    [Fact]
    public async Task BuyShipmentLabel_BuysUnderTheLabelPagesLock_AndKeepsTheLabelOnTheShipment()
    {
        // Arrange
        var services = await BuildWithQuoteAsync();
        _shipmentService.Setup(service => service.ShipAsync(It.IsAny<Shipment>(), It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Fail(ShipmentError.InvalidStatus));

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));
        var again = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m, key: "another-key"));

        // Assert: the shipment couldn't be shipped, but it has its label, so nobody buys it a second one.
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("bought").GetBoolean());
        Assert.Equal("SHIPMENT_LABEL_shipment-1", _locks.Keys[0]);
        Assert.Equal("https://labels.example.com/1.pdf", _shipment.LabelUrl);
        Assert.Equal("Nothing was bought: shipment 1 already has its label. Print it from the shipment.", again);
        _shipments.Verify(store => store.UpdateAsync(_shipment, It.IsAny<CancellationToken>()), Times.Once);
        _carrier.Verify(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BuyShipmentLabel_WhenShippingStopsWithAnError_KeepsTheLabelAndItsTracking_AndSaysItDidntShip()
    {
        // Arrange: what was committed before shipping is what stays.
        var services = await BuildWithQuoteAsync();
        (string LabelUrl, string TrackingNumber)? committed = null;
        Mock.Get(services.GetRequiredService<YesSqlSession>())
            .Setup(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => committed = (_shipment.LabelUrl, _shipment.TrackingNumber))
            .Returns(Task.CompletedTask);
        _shipmentService.Setup(service => service.ShipAsync(It.IsAny<Shipment>(), It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("A handler of the shipment failed."));

        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m)));

        // Assert
        Assert.Equal(("https://labels.example.com/1.pdf", "1Z999"), committed);
        Assert.True(result.GetProperty("bought").GetBoolean());
        Assert.False(result.GetProperty("shipmentShipped").GetBoolean());
        Assert.Contains("could not be marked shipped", result.GetProperty("message").GetString(), StringComparison.Ordinal);

        // The tool calls of a message share a session that may save nothing more, so the next step waits for the next message.
        Assert.Contains("in your next message", result.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A shipment whose label was bought, but that couldn't be marked shipped, has its carrier and tracking number. The chat
    /// then ships it by its id alone, which cleared them: the buyer got an email with no tracking.
    /// </summary>
    [Theory]
    [InlineData(null, null, "UPS", "1Z999")]
    [InlineData(null, "94001", null, "94001")]
    [InlineData("DHL", null, "DHL", null)]
    [InlineData("DHL", "JD0042", "DHL", "JD0042")]
    public async Task ShipShipment_KeepsTheTrackingTheShipmentHas_UnlessItIsGiven(string carrier, string number, string expectedCarrier, string expectedNumber)
    {
        // Arrange
        _shipment.Carrier = "UPS";
        _shipment.TrackingNumber = "1Z999";
        _shipment.Note = "Fragile";
        ShipmentDetails details = null;
        _shipmentService.Setup(service => service.ShipAsync(_shipment, It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>()))
            .Callback((Shipment _, ShipmentDetails given, CancellationToken _) => details = given)
            .ReturnsAsync(ShipmentResult.Success(_shipment));

        // Act
        await InvokeAsync(ShipShipmentTool.TheName, Build(), new() { ["shipmentId"] = "shipment-1", ["carrier"] = carrier, ["trackingNumber"] = number });

        // Assert
        Assert.Equal((expectedCarrier, expectedNumber, "Fragile"), (details.Carrier, details.TrackingNumber, details.Note));
    }

    [Fact]
    public async Task BuyShipmentLabel_SeesALabelBoughtSinceTheShipmentWasRead()
    {
        // Arrange: the chat message's session still holds the shipment as it was; the store returns it as it is now.
        var services = await BuildWithQuoteAsync();
        _shipments.SetupSequence(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(_shipment)
            .ReturnsAsync(new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, Status = ShipmentStatus.Pending, LabelUrl = "https://labels.example.com/page.pdf" });

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.Equal("Nothing was bought: shipment 1 already has its label. Print it from the shipment.", result);
        Mock.Get(services.GetRequiredService<YesSqlSession>()).Verify(session => session.Detach(_shipment, It.IsAny<string>()), Times.Once);
        _carrier.Verify(carrier => carrier.BuyLabelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BuyShipmentLabel_RefusesWhileTheLabelPageIsBuyingOne()
    {
        // Arrange
        var services = await BuildWithQuoteAsync();
        _locks.Available = false;

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.StartsWith("Nothing was bought: a label is being bought for shipment 1 right now.", result, StringComparison.Ordinal);
        _carrier.Verify(carrier => carrier.BuyLabelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BuyShipmentLabel_UsesUpTheKey_WhenTheCarrierTimesOut()
    {
        // Arrange: an HTTP timeout is a canceled task, and the carrier may have sold the label before it.
        var services = await BuildWithQuoteAsync();
        _carrier.Setup(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>())).ThrowsAsync(new TaskCanceledException());

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));
        var retried = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.StartsWith("Buying the label stopped with an error, and whether it was bought is unknown.", result, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was bought again", retried, StringComparison.Ordinal);
        _carrier.Verify(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BuyShipmentLabel_UsesUpTheKey_WhenTheCarrierDoesntConfirmThePurchase()
    {
        // Arrange: EasyPost's provider answers a timeout with an error rather than an exception.
        var services = await BuildWithQuoteAsync();
        _carrier.Setup(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>())).ReturnsAsync(new CarrierLabel { Error = "EasyPost didn't confirm the purchase.", IsUnconfirmed = true });

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));
        var retried = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.StartsWith("Buying the label stopped with an error, and whether it was bought is unknown.", result, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was bought again", retried, StringComparison.Ordinal);
        _carrier.Verify(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("shipment")]
    [InlineData("address")]
    [InlineData("provider")]
    public async Task BuyShipmentLabel_RefusesAQuoteMadeForAnotherShipmentAddressOrProvider(string changed)
    {
        // Arrange: what the label page refuses. The shipment id alone used to be checked here.
        var services = await BuildWithQuoteAsync(quotedFor: changed == "shipment" ? new Shipment { ItemId = "shipment-2", OrderId = "order-1" } : _shipment);

        if (changed == "address")
        {
            _order.ShippingAddress = new Address { AddressLine1 = "2 Other Street", City = "Reno", Country = "US" };
        }
        else if (changed == "provider")
        {
            _carrier.SetupGet(carrier => carrier.Name).Returns("AnotherProvider");
        }

        // Act
        var result = await InvokeAsync(BuyShipmentLabelTool.TheName, services, Buy("quote-1", "rate-1", 9.85m));

        // Assert
        Assert.StartsWith("Nothing was bought: that quote is not one getShipmentLabelRates gave for this shipment", result, StringComparison.Ordinal);
        _carrier.Verify(carrier => carrier.BuyLabelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private Task<bool> KeepQuoteAsync(IServiceProvider services, Shipment quotedFor = null)
        => QuotedLabelCache.KeepAsync(services, new QuotedLabel
        {
            QuoteId = "quote-1",
            Token = ShipmentLabelQuotes.Protect(
                services.GetRequiredService<SignedTokenService>(),
                quotedFor ?? _shipment,
                _carrier.Object,
                new CarrierQuote { QuoteId = "quote-1", Rates = [new CarrierRate { RateId = "rate-1" }] },
                _shipFrom,
                _order.ShippingAddress),
            Rates = [new QuotedLabelRate { RateId = "rate-1", Carrier = "UPS", Service = "Ground", Amount = 9.85m, Currency = "USD" }],
        }, TestContext.Current.CancellationToken);

    private async Task<ServiceProvider> BuildWithQuoteAsync(Shipment quotedFor = null)
    {
        var services = Build();

        _carriers.Setup(resolver => resolver.GetDefaultAsync()).ReturnsAsync(_carrier.Object);
        _carrier.Setup(carrier => carrier.BuyLabelAsync("quote-1", "rate-1", It.IsAny<CancellationToken>())).ReturnsAsync(new CarrierLabel
        {
            Carrier = "UPS",
            Service = "Ground",
            TrackingNumber = "1Z999",
            LabelUrl = "https://labels.example.com/1.pdf",
            Amount = 9.85m,
            Currency = "USD",
        });

        await KeepQuoteAsync(services, quotedFor);

        return services;
    }

    private ISiteService CreateSiteService()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<ShippingSettings>()).Returns(new ShippingSettings { ShipFrom = _shipFrom });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }

    private static Dictionary<string, object> Buy(string quoteId, string rateId, decimal amount, string key = null)
        => new()
        {
            ["shipmentId"] = "shipment-1",
            ["quoteId"] = quoteId,
            ["rateId"] = rateId,
            ["amount"] = amount,
            ["currency"] = "USD",
            ["idempotencyKey"] = key ?? $"label-{quoteId}-{amount}",
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, Action<IServiceCollection> configure = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(_shipments.Object);
        services.AddSingleton(_shipmentService.Object);
        services.AddSingleton(Mock.Of<global::YesSql.IStore>());
        services.AddSingleton<ShipmentSaver>();
        services.AddSingleton<ShipmentLabelRecorder>();
        services.AddSingleton(_orders.Object);
        services.AddSingleton(_carriers.Object);
        services.AddSingleton<ICountryService, DefaultCountryService>();
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton<IDistributedLock>(_locks);
        services.AddSingleton(new SignedTokenService(new EphemeralDataProtectionProvider(), Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc))));
        services.AddSingleton(CreateSiteService());
        services.AddSingleton<IDistributedCache>(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            GetOrderFulfillmentTool.TheName => new GetOrderFulfillmentTool(),
            CreateShipmentTool.TheName => new CreateShipmentTool(),
            ShipShipmentTool.TheName => new ShipShipmentTool(),
            UpdateShipmentStatusTool.TheName => new UpdateShipmentStatusTool(),
            DeleteShipmentTool.TheName => new DeleteShipmentTool(),
            GetShipmentLabelRatesTool.TheName => new GetShipmentLabelRatesTool(),
            BuyShipmentLabelTool.TheName => new BuyShipmentLabelTool(),
            _ => new TestShippingRatesTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
