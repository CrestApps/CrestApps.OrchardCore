using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Integrations;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Serial numbers move with stock (plan M16): a transfer moves the chosen serial numbers and records the move, a
/// shipment issues its serial numbers (chosen, or the units received first) to the order line and its buyer and a
/// returned shipment puts them back, an order paid at the counter hands over the units received first and a canceled
/// one puts them back, a work order's serialized part leaves with its serial numbers, and a serial number is never
/// issued or moved from a location it isn't at.
/// </summary>
public sealed class SerialMovesTests : IAsyncLifetime
{
    private ProcurementTestStore _store;

    public async ValueTask InitializeAsync()
        => _store = await ProcurementTestStore.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task Transfer_MovesTheChosenSerialNumbers_AndRecordsTheMove()
    {
        // Arrange: three routers received at the warehouse.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1", "SN-2", "SN-3"]);

        // Act: two of them go on the van.
        var result = await TransferAsync("router", "van", ["SN-2", "sn-3"]);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        var units = await UnitsAsync("router");
        Assert.Equal([("SN-1", InventoryConstants.DefaultLocationId), ("SN-2", "van"), ("SN-3", "van")], units.Select(unit => (unit.Number, unit.LocationId)));

        var move = Assert.Single(units[1].Moves);
        Assert.Equal((TrackedUnitMoveKind.Transferred, InventoryConstants.DefaultLocationId, "van"), (move.Kind, move.FromLocationId, move.ToLocationId));
        Assert.Empty(units[0].Moves);

        var item = await ItemAsync("router");
        Assert.Equal((1, 2), (item.FindLevel(InventoryConstants.DefaultLocationId).OnHand, item.FindLevel("van").OnHand));
    }

    [Fact]
    public async Task Transfer_RefusesSerialNumbersMissingOrNotAtTheSource_AndChangesNothing()
    {
        // Arrange: one router at the warehouse, one on the van.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1", "SN-2"]);
        Assert.True((await TransferAsync("router", "van", ["SN-2"])).Succeeded);

        // Act
        var withoutSerials = await TransferAsync("router", "shop", [], quantity: 1);
        var notAtTheSource = await TransferAsync("router", "shop", ["SN-2"]);
        var unknown = await TransferAsync("router", "shop", ["SN-404"]);

        // Assert
        Assert.NotEmpty(withoutSerials.Errors);
        Assert.Contains(notAtTheSource.Errors, error => error.Contains("SN-2", StringComparison.Ordinal));
        Assert.Contains(unknown.Errors, error => error.Contains("SN-404", StringComparison.Ordinal));

        var units = await UnitsAsync("router");
        Assert.Equal([InventoryConstants.DefaultLocationId, "van"], units.Select(unit => unit.LocationId));

        var item = await ItemAsync("router");
        Assert.Null(item.FindLevel("shop"));
    }

    [Fact]
    public async Task Issue_RefusesASerialNumberAtAnotherLocation()
    {
        // Arrange: the router SN-2 is on the van.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1", "SN-2"]);
        Assert.True((await TransferAsync("router", "van", ["SN-2"])).Succeeded);

        // Act: issue it from the warehouse.
        StockIssueResult result;

        await using (var session = _store.Store.CreateSession())
        {
            result = await _store.Open(session).Issues.IssueAsync(new StockIssue { StockItemId = "router", Quantity = 1, SerialNumbers = ["SN-2"], AccountId = "acc-msp" }, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(TrackedUnitStatus.InStock, (await UnitsAsync("router"))[1].Status);
    }

    [Fact]
    public async Task Shipment_TakesTheUnitsReceivedFirst_IssuesThemToTheOrderLineAndBuyer_AndAReturnPutsThemBack()
    {
        // Arrange: three routers, an order for two.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1"]);
        await ReceiveAsync("router", ["SN-2"]);
        await ReceiveAsync("router", ["SN-3"]);
        var order = Order(quantity: 2);
        var shipment = new Shipment { OrderId = order.ItemId, Number = 1, Status = ShipmentStatus.Pending, Lines = [new ShipmentLine { LineId = "line-1", Title = "Router", Quantity = 2 }] };
        var observer = new RecordingIssueObserver();

        // Act: the shipment is made with no serial numbers chosen, then ships.
        IReadOnlyList<string> errors;

        await using (var session = _store.Store.CreateSession())
        {
            var handler = Shipments(session, observer);

            errors = await handler.PrepareAsync(order, shipment, [], TestContext.Current.CancellationToken);
            await handler.ShippedAsync(new ShipmentContext(order, shipment));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert: the oldest two left, issued for the order line and the buyer.
        Assert.Empty(errors);
        Assert.Equal(["SN-1", "SN-2"], shipment.Lines[0].SerialNumbers);

        var context = Assert.Single(observer.Issues);
        Assert.Equal((new RecordRef("Order", "order-1"), "line-1", "acc-buyer", "user-buyer"), (context.Issue.IssuedFor, context.Issue.LineId, context.Issue.AccountId, context.Issue.UserId));

        var units = await UnitsAsync("router");
        Assert.Equal([TrackedUnitStatus.Issued, TrackedUnitStatus.Issued, TrackedUnitStatus.InStock], units.Select(unit => unit.Status));
        // The count left when the order was paid; only the serial numbers moved.
        Assert.Equal(3, (await ItemAsync("router")).OnHand);

        // Act: the shipment comes back.
        await using (var session = _store.Store.CreateSession())
        {
            await Shipments(session).ReturnedAsync(new ShipmentContext(order, shipment));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        units = await UnitsAsync("router");
        Assert.All(units, unit => Assert.Equal(TrackedUnitStatus.InStock, unit.Status));
        Assert.Equal(TrackedUnitMoveKind.Returned, Assert.Single(units[0].Moves).Kind);
        Assert.Equal(1, units[0].Issues[^1].Returned);
    }

    [Fact]
    public async Task Shipment_RefusesASerialNumberNotInStock_OrInAnotherShipment()
    {
        // Arrange: two routers; SN-1 already set aside for another shipment of the order.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1", "SN-2"]);
        var order = Order(quantity: 2);
        var other = new Shipment { Number = 1, Status = ShipmentStatus.Pending, Lines = [new ShipmentLine { LineId = "line-1", Quantity = 1, SerialNumbers = ["SN-1"] }] };

        // Act
        IReadOnlyList<string> taken;
        IReadOnlyList<string> unknown;
        IReadOnlyList<string> tooFew;

        await using (var session = _store.Store.CreateSession())
        {
            var handler = Shipments(session);

            taken = await handler.PrepareAsync(order, Shipment(1, "SN-1"), [other], TestContext.Current.CancellationToken);
            unknown = await handler.PrepareAsync(order, Shipment(1, "SN-404"), [], TestContext.Current.CancellationToken);
            tooFew = await handler.PrepareAsync(order, Shipment(2, "SN-2"), [], TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Contains(taken, error => error.Contains("another shipment", StringComparison.Ordinal));
        Assert.Contains(unknown, error => error.Contains("wasn't received", StringComparison.Ordinal));
        Assert.NotEmpty(tooFew);
    }

    [Fact]
    public async Task WithoutSerialAndLotTracking_ShipmentsAndOrdersLeaveSerialNumbersAlone()
    {
        // Arrange: Orders and Shipping on, Serial and Lot Tracking off; a serialized router in stock all the same.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1"]);
        var order = Order(quantity: 1);
        order.RegisterId = "register-1";
        var shipment = Shipment(1);
        var none = new ServiceCollection().BuildServiceProvider();
        var shipments = new SerialShipmentHandler(none, Mock.Of<LinkGenerator>(), Mock.Of<IHttpContextAccessor>(), new PassThroughStringLocalizer<SerialShipmentHandler>());

        // Act
        var errors = await shipments.PrepareAsync(order, shipment, [], TestContext.Current.CancellationToken);
        await shipments.ShippedAsync(new ShipmentContext(order, shipment));
        await new SerialOrderEventHandler(none, new PassThroughStringLocalizer<SerialOrderEventHandler>()).PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        Assert.Empty(shipment.Lines[0].SerialNumbers);
        Assert.Equal(TrackedUnitStatus.InStock, Assert.Single(await UnitsAsync("router")).Status);
    }

    [Fact]
    public async Task CounterSale_HandsOverTheUnitsReceivedFirst_AndACanceledOrderPutsThemBack()
    {
        // Arrange: two routers, an order paid at the register for one.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1"]);
        await ReceiveAsync("router", ["SN-2"]);
        var order = Order(quantity: 1);
        order.RegisterId = "register-1";

        // Act
        await using (var session = _store.Store.CreateSession())
        {
            await Orders(session).PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var sold = await UnitsAsync("router");

        await using (var session = _store.Store.CreateSession())
        {
            await Orders(session).CanceledAsync(new OrderCanceledContext(order, default) { Restock = true }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal([TrackedUnitStatus.Issued, TrackedUnitStatus.InStock], sold.Select(unit => unit.Status));
        Assert.Equal(("line-1", "user-buyer"), (sold[0].Issues[^1].LineId, sold[0].Issues[^1].UserId));
        Assert.All(await UnitsAsync("router"), unit => Assert.Equal(TrackedUnitStatus.InStock, unit.Status));
    }

    [Fact]
    public async Task WorkOrder_SerializedPart_LeavesTheVanWithItsSerialNumber_ForTheWorkOrderAndItsCustomer()
    {
        // Arrange: two routers on the van; a work order for an account with a router line.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", ["SN-1", "SN-2"], locationId: "van");
        var workOrder = new WorkOrder { ItemId = "wo-1", Number = "WO-00001", AccountId = "acc-msp", CustomerId = "user-contact" };
        var line = new WorkOrderLine { Id = "wo-line-1", Kind = WorkOrderLineKind.Product, StockItemId = "router", LocationId = "van", Description = "Router" };
        var observer = new RecordingIssueObserver();

        // Act
        string chosenRefusal;
        string refused;

        await using (var session = _store.Store.CreateSession())
        {
            var parts = WorkOrderParts(session, observer);

            chosenRefusal = await parts.UseAsync(workOrder, line, 2m, ["SN-2"], "tech", TestContext.Current.CancellationToken);
            refused = await parts.UseAsync(workOrder, line, 1m, ["SN-404"], "tech", TestContext.Current.CancellationToken);
            Assert.Null(await parts.UseAsync(workOrder, line, 1m, ["SN-2"], "tech", TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.NotNull(chosenRefusal);
        Assert.NotNull(refused);
        Assert.Equal(["SN-2"], line.SerialNumbers);

        var context = Assert.Single(observer.Issues);
        Assert.Equal((new RecordRef(WorkOrdersConstants.RecordKind, "wo-1"), "wo-line-1", "acc-msp", "user-contact"), (context.Issue.IssuedFor, context.Issue.LineId, context.Issue.AccountId, context.Issue.UserId));

        var units = await UnitsAsync("router");
        Assert.Equal([TrackedUnitStatus.InStock, TrackedUnitStatus.Issued], units.Select(unit => unit.Status));
        Assert.Equal(1, (await ItemAsync("router")).FindLevel("van").OnHand);
    }

    private static Order Order(int quantity)
        => new()
        {
            ItemId = "order-1",
            OrderNumber = "1001",
            AccountId = "acc-buyer",
            UserId = "user-buyer",
            Lines = [new OrderLine { LineId = "line-1", ContentItemId = "product-router", Title = "Router", Quantity = quantity, ProductType = ProductType.Good }],
        };

    private static Shipment Shipment(int quantity, params string[] serials)
        => new() { Number = 2, Status = ShipmentStatus.Pending, Lines = [new ShipmentLine { LineId = "line-1", Quantity = quantity, SerialNumbers = [.. serials] }] };

    // The services of a site with Serial and Lot Tracking on.
    private ServiceProvider Tracking(ISession session, IStockIssueObserver observer = null)
    {
        var services = _store.Open(session, issueObservers: observer is null ? [] : [observer]);
        var sales = new SerialOrderSales(services.Items, services.Units, services.Tracker, services.Issues, session, NullLogger<SerialOrderSales>.Instance, new PassThroughStringLocalizer<SerialOrderSales>());

        return new ServiceCollection()
            .AddSingleton(sales)
            .AddSingleton(services.Tracker)
            .BuildServiceProvider();
    }

    private SerialShipmentHandler Shipments(ISession session, IStockIssueObserver observer = null)
        => new(Tracking(session, observer), Mock.Of<LinkGenerator>(), Mock.Of<IHttpContextAccessor>(), new PassThroughStringLocalizer<SerialShipmentHandler>());

    // An order of a site without Shipping: nobody ships it.
    private SerialOrderEventHandler Orders(ISession session)
        => new(Tracking(session), new PassThroughStringLocalizer<SerialOrderEventHandler>());

    private InventoryWorkOrderParts WorkOrderParts(ISession session, IStockIssueObserver observer)
    {
        var services = _store.Open(session, issueObservers: [observer]);
        var provider = new ServiceCollection()
            .AddSingleton<IStockIssueService>(services.Issues)
            .AddSingleton<IStockUnitTracker>(services.Tracker)
            .BuildServiceProvider();

        return new InventoryWorkOrderParts(services.Inventory, services.Items, provider, Mock.Of<LinkGenerator>(), Mock.Of<IHttpContextAccessor>(), new PassThroughStringLocalizer<InventoryWorkOrderParts>());
    }

    private async Task ReceiveAsync(string stockItemId, IReadOnlyList<string> serials, string locationId = InventoryConstants.DefaultLocationId)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var order = new PurchaseOrder
        {
            ItemId = Guid.NewGuid().ToString("N")[..26],
            Number = "PO-TEST",
            LocationId = locationId,
            Status = PurchaseOrderStatus.Ordered,
            Lines = [new PurchaseOrderLine { LineId = "line-1", StockItemId = stockItemId, Title = stockItemId, Ordered = serials.Count }],
        };

        await services.Orders.CreateAsync(order, TestContext.Current.CancellationToken);

        var result = await services.Receiver.ReceiveAsync(order, [new PurchaseOrderReceiptLine { LineId = "line-1", Quantity = serials.Count, SerialNumbers = serials }], ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        Assert.False(result.Refused, string.Join(" ", result.Errors));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<StockTransferResult> TransferAsync(string stockItemId, string toLocationId, IReadOnlyList<string> serials, int? quantity = null, string fromLocationId = InventoryConstants.DefaultLocationId)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var transfers = new StockTransferService(services.Inventory, services.Items, [services.Tracker]);
        var result = await transfers.TransferAsync(new StockTransfer
        {
            StockItemId = stockItemId,
            FromLocationId = fromLocationId,
            ToLocationId = toLocationId,
            Quantity = quantity ?? serials.Count,
            SerialNumbers = serials,
            Reason = "Restock the van",
        }, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        if (result.Succeeded)
        {
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return result;
    }

    private async Task<IReadOnlyList<TrackedUnit>> UnitsAsync(string stockItemId)
    {
        await using var session = _store.Store.CreateSession();
        var units = _store.Open(session).Units;
        var found = new List<TrackedUnit>();

        foreach (var number in new[] { "SN-1", "SN-2", "SN-3" })
        {
            if (await units.FindSerialAsync(stockItemId, number, TestContext.Current.CancellationToken) is { } unit)
            {
                found.Add(unit);
            }
        }

        return found;
    }

    private async Task<StockItem> ItemAsync(string stockItemId)
    {
        await using var session = _store.Store.CreateSession();

        return await new StockItemStore(session).FindByIdAsync(stockItemId, TestContext.Current.CancellationToken);
    }

    private sealed class RecordingIssueObserver : IStockIssueObserver
    {
        public List<StockIssueContext> Issues { get; } = [];

        public Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default)
        {
            Issues.Add(context);

            return Task.CompletedTask;
        }
    }
}
