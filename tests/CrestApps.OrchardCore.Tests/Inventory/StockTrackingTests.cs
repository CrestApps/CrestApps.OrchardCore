using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Serial and lot tracking and holds for a demand (WP12-T04, plan M16): serialized units are received with their serial
/// numbers and each is issued once, lots are issued oldest first, what arrives for a requisition is held for it, and
/// delivering it issues the held units to its customer.
/// </summary>
public sealed class StockTrackingTests : IAsyncLifetime
{
    private ProcurementTestStore _store;

    public async ValueTask InitializeAsync()
        => _store = await ProcurementTestStore.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task SerialIssuedTwice_Refused()
    {
        // Arrange: two serialized routers received with their serial numbers.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);
        await ReceiveAsync("router", 2, serials: ["SN-1", "SN-2"]);

        // Act
        var first = await IssueAsync("router", ["SN-1"]);
        var second = await IssueAsync("router", ["sn-1"]);

        // Assert
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.Equal("SN-1", Assert.Single(first.Units).Number);
        Assert.Contains(second.Errors, error => error.Contains("already issued", StringComparison.Ordinal));

        await using var session = _store.Store.CreateSession();
        var units = _store.Open(session).Units;
        var item = await _store.Open(session).Items.FindByIdAsync("router", TestContext.Current.CancellationToken);

        Assert.Equal(TrackedUnitStatus.Issued, (await units.FindSerialAsync("router", "SN-1", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(TrackedUnitStatus.InStock, (await units.FindSerialAsync("router", "SN-2", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(1, item.OnHand);
    }

    [Fact]
    public async Task Receipt_OfSerializedItem_WithoutItsSerialNumbers_IsRefused()
    {
        // Arrange
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial);

        // Act
        var result = await ReceiveAsync("router", 2, serials: ["SN-1"]);

        // Assert
        Assert.True(result.Refused);
        Assert.Equal(0, result.Received);

        await using var session = _store.Store.CreateSession();
        Assert.Equal(0, (await _store.Open(session).Items.FindByIdAsync("router", TestContext.Current.CancellationToken)).OnHand);
    }

    [Fact]
    public async Task Lots_AreIssuedOldestFirst()
    {
        // Arrange: two lots of cable.
        await _store.AddItemAsync("cable", "CBL", tracking: StockTracking.Lot);
        await ReceiveAsync("cable", 5, lot: "L-OLD");
        await ReceiveAsync("cable", 5, lot: "L-NEW");

        // Act
        var result = await IssueAsync("cable", [], quantity: 7);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal([("L-OLD", 5), ("L-NEW", 2)], result.Units.Select(unit => (unit.Number, unit.Issued)));
    }

    [Fact]
    public async Task Requisition_ReceivedUnitsAreHeld_AndDeliveredToTheCustomer()
    {
        // Arrange: a requisition for two serialized routers for a customer, ordered and received.
        await _store.AddItemAsync("router", "RTR", tracking: StockTracking.Serial, assetTypeId: "type-router");
        var requisitionId = await CreateRequisitionAsync("router", 2);
        var orderId = await OrderAndSendAsync(requisitionId);
        var observer = new RecordingIssueObserver();

        await using (var session = _store.Store.CreateSession())
        {
            var services = _store.Open(session);
            var order = await services.Orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);
            var result = await services.Receiver.ReceiveAsync(order, [new PurchaseOrderReceiptLine { LineId = order.Lines[0].LineId, Quantity = 2, SerialNumbers = ["SN-A", "SN-B"] }], ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

            Assert.False(result.Refused, string.Join(" ", result.Errors));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var held = await ItemAsync("router");

        // Act
        PurchaseRequisitionDeliveryResult delivered;

        await using (var session = _store.Store.CreateSession())
        {
            delivered = await _store.Open(session, issueObservers: [observer]).Delivery.DeliverAsync(requisitionId, new Dictionary<string, IReadOnlyList<string>> { [await LineIdAsync(requisitionId)] = ["SN-A", "SN-B"] }, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal((2, 2, 0), (held.OnHand, held.Reserved, held.Available));
        Assert.Empty(delivered.Errors);
        Assert.Equal(2, delivered.Delivered);

        var after = await ItemAsync("router");
        Assert.Equal((0, 0), (after.OnHand, after.Reserved));

        var context = Assert.Single(observer.Issues);
        Assert.Equal(("acc-msp", new RecordRef(InventoryConstants.RecordKinds.PurchaseRequisition, requisitionId)), (context.Issue.AccountId, context.Issue.IssuedFor));
        Assert.Equal(["SN-A", "SN-B"], context.Units.Select(unit => unit.Number).Order(StringComparer.Ordinal));

        await using var check = _store.Store.CreateSession();
        var requisition = await new PurchaseRequisitionStore(check).FindByIdAsync(requisitionId, TestContext.Current.CancellationToken);
        Assert.Equal((PurchaseRequisitionStatus.Delivered, 2), (requisition.Status, requisition.Lines[0].Delivered));
    }

    [Fact]
    public async Task TakeFromStock_HoldsWhatIsAvailable_AndCancelLetsItGo()
    {
        // Arrange: three switches in stock, a requisition for five.
        await _store.AddItemAsync("switch", "SW", onHand: 3);
        var requisitionId = await CreateRequisitionAsync("switch", 5);

        // Act
        await using (var session = _store.Store.CreateSession())
        {
            var result = await _store.Open(session).Service.ReserveFromStockAsync(requisitionId, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var held = await ItemAsync("switch");
        PurchaseRequisition requisition;

        await using (var session = _store.Store.CreateSession())
        {
            requisition = await new PurchaseRequisitionStore(session).FindByIdAsync(requisitionId, TestContext.Current.CancellationToken);
        }

        await using (var session = _store.Store.CreateSession())
        {
            await _store.Open(session).Service.CancelAsync(requisitionId, "No longer needed.", TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var released = await ItemAsync("switch");

        // Assert
        Assert.Equal((3, 0), (held.Reserved, held.Available));
        Assert.Equal((3, 2), (requisition.Lines[0].FromStock, requisition.Lines[0].ToOrder));
        Assert.Equal((0, 3), (released.Reserved, released.Available));
    }

    private async Task<PurchaseOrderReceiptResult> ReceiveAsync(string stockItemId, int quantity, IReadOnlyList<string> serials = null, string lot = null)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var order = new PurchaseOrder
        {
            ItemId = Guid.NewGuid().ToString("N")[..26],
            Number = "PO-TEST",
            Status = PurchaseOrderStatus.Ordered,
            Lines = [new PurchaseOrderLine { LineId = "line-1", StockItemId = stockItemId, Title = stockItemId, Ordered = quantity }],
        };

        await services.Orders.CreateAsync(order, TestContext.Current.CancellationToken);

        var result = await services.Receiver.ReceiveAsync(order, [new PurchaseOrderReceiptLine { LineId = "line-1", Quantity = quantity, SerialNumbers = serials ?? [], LotNumber = lot }], ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        if (result.Refused)
        {
            await session.CancelAsync();
        }
        else
        {
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return result;
    }

    private async Task<StockIssueResult> IssueAsync(string stockItemId, IReadOnlyList<string> serials, int? quantity = null)
    {
        await using var session = _store.Store.CreateSession();
        var result = await _store.Open(session).Issues.IssueAsync(new StockIssue
        {
            StockItemId = stockItemId,
            Quantity = quantity ?? serials.Count,
            SerialNumbers = serials,
            AccountId = "acc-msp",
        }, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        if (result.Succeeded)
        {
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return result;
    }

    private async Task<string> CreateRequisitionAsync(string stockItemId, int quantity)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var requisition = await services.Requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        requisition.Title = "Customer rollout";
        requisition.Status = PurchaseRequisitionStatus.Submitted;
        requisition.AccountId = "acc-msp";
        requisition.Currency = "USD";
        requisition.Lines = [new PurchaseRequisitionLine { StockItemId = stockItemId, Quantity = quantity, UnitCost = 100m, SupplierAccountId = "acc-northwind", Supplier = "Northwind" }];

        await services.Requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return requisition.ItemId;
    }

    private async Task<string> OrderAndSendAsync(string requisitionId)
    {
        string orderId;

        await using (var session = _store.Store.CreateSession())
        {
            var result = await _store.Open(session).Service.CreatePurchaseOrdersAsync([requisitionId], ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

            orderId = Assert.Single(result.PurchaseOrders).ItemId;
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.Store.CreateSession())
        {
            var orders = new PurchaseOrderStore(session);
            var order = await orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            order.Status = PurchaseOrderStatus.Ordered;
            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return orderId;
    }

    private async Task<string> LineIdAsync(string requisitionId)
    {
        await using var session = _store.Store.CreateSession();

        return (await new PurchaseRequisitionStore(session).FindByIdAsync(requisitionId, TestContext.Current.CancellationToken)).Lines[0].LineId;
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
