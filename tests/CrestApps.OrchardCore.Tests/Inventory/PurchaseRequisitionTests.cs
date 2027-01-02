using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Purchase requisitions (WP12-T03, plan M16): a quote's hardware section becomes a requisition for its demand, submitted
/// requisitions become purchase orders, one per supplier, once, receipts move them on, and a purchase order whose total
/// a policy serves waits for approval.
/// </summary>
public sealed class PurchaseRequisitionTests : IAsyncLifetime
{
    private ProcurementTestStore _store;

    public async ValueTask InitializeAsync()
        => _store = await ProcurementTestStore.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task QuoteHardware_ToRequisitions()
    {
        // Arrange: two counted items, one from a preferred supplier, and a quote with a hardware section (two items, one
        // not counted in stock, and a labor line).
        await _store.AddItemAsync("fw", "FW-100", preferredSupplier: "acc-northwind");
        await _store.AddItemAsync("sw", "SW-24");
        var estimate = new Estimate
        {
            ItemId = "est-1",
            Number = "EST-1001",
            Currency = "USD",
            BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-msp") },
            Lines =
            [
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m },
                new DocumentLine { Id = "l1", Kind = DocumentLineKind.Item, Sku = "FW-100", Name = "Firewall", Quantity = 2m, UnitPrice = 900m, EstimateOptions = new EstimateLineOptions { UnitCost = 600m } },
                new DocumentLine { Id = "l2", Kind = DocumentLineKind.Item, ProductId = "product-sw", Name = "Switch", Quantity = 1m, UnitPrice = 300m },
                new DocumentLine { Id = "l3", Kind = DocumentLineKind.Item, Sku = "NOT-COUNTED", Name = "Cable", Quantity = 5m, UnitPrice = 5m },
                new DocumentLine { Id = "l4", Kind = DocumentLineKind.Labor, Name = "Install", Quantity = 2m, UnitPrice = 150m },
            ],
        };
        var section = EstimateSections.Of(estimate).Single(entry => entry.Id == "hardware");
        var suppliers = new Mock<ISupplierDirectory>();
        suppliers.Setup(directory => directory.FindAsync("acc-northwind", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplierInfo("acc-northwind", "Northwind Traders", null, null, 5, "USD"));

        // Act
        string reference;

        await using (var session = _store.Store.CreateSession())
        {
            var services = _store.Open(session);
            var target = new RequisitionEstimateConversionTarget(services.Requisitions, services.Items, new HttpContextAccessor(), suppliers.Object);

            reference = await target.ConvertAsync(estimate, section, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.True(RecordRef.TryParse(reference, out var record));
        Assert.Equal(InventoryConstants.RecordKinds.PurchaseRequisition, record.Kind);

        var requisition = await FindAsync(record.Id);

        Assert.Equal((PurchaseRequisitionStatus.Submitted, new RecordRef("Estimate", "est-1"), "acc-msp", "USD"), (requisition.Status, requisition.Demand, requisition.AccountId, requisition.Currency));
        Assert.Collection(
            requisition.Lines,
            line => Assert.Equal(("fw", 2, 600m, "acc-northwind", "Northwind Traders", "l1"), (line.StockItemId, line.Quantity, line.UnitCost, line.SupplierAccountId, line.Supplier, line.SourceLineId)),
            line => Assert.Equal(("sw", 1, 0m, null, "l2"), (line.StockItemId, line.Quantity, line.UnitCost, line.SupplierAccountId, line.SourceLineId)));
        Assert.StartsWith("PR-", requisition.Number, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requisitions_AggregateIntoPurchaseOrders_BySupplier_Once()
    {
        // Arrange: two submitted requisitions asking for items from two suppliers.
        await _store.AddItemAsync("fw", "FW-100");
        await _store.AddItemAsync("sw", "SW-24");
        var first = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 2, "acc-northwind", "Northwind"), ("sw", 1, "acc-contoso", "Contoso Supply"));
        var second = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 3, "acc-northwind", "Northwind"));

        // Act: twice.
        var result = await OrderAsync(first, second);
        var again = await OrderAsync(first, second);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.PurchaseOrders.Count);
        Assert.Empty(again.PurchaseOrders);

        var northwind = Assert.Single(result.PurchaseOrders, order => order.SupplierAccountId == "acc-northwind");
        Assert.Equal((PurchaseOrderStatus.Draft, 2, 5), (northwind.Status, northwind.Lines.Count, northwind.Ordered));
        Assert.All(northwind.Lines, line => Assert.NotNull(line.RequisitionLineId));
        Assert.Equal(PurchaseRequisitionStatus.Ordered, (await FindAsync(first)).Status);
        Assert.Equal(PurchaseRequisitionStatus.Ordered, (await FindAsync(second)).Status);
    }

    [Fact]
    public async Task LineWithoutSupplier_IsLeftWithAnError()
    {
        // Arrange
        await _store.AddItemAsync("fw", "FW-100");
        var id = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 1, null, null));

        // Act
        var result = await OrderAsync(id);

        // Assert
        Assert.Empty(result.PurchaseOrders);
        Assert.Single(result.Errors);
        Assert.Equal(PurchaseRequisitionStatus.Submitted, (await FindAsync(id)).Status);
    }

    [Fact]
    public async Task Receipt_MovesTheRequisitionToReceived()
    {
        // Arrange: a requisition ordered on a purchase order that was sent.
        await _store.AddItemAsync("fw", "FW-100");
        var id = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 2, "acc-northwind", "Northwind"));
        var order = Assert.Single((await OrderAsync(id)).PurchaseOrders);

        await using (var session = _store.Store.CreateSession())
        {
            var services = _store.Open(session);
            var stored = await services.Orders.FindByIdAsync(order.ItemId, TestContext.Current.CancellationToken);

            stored.Status = PurchaseOrderStatus.Ordered;
            await services.Orders.UpdateAsync(stored, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        await using (var session = _store.Store.CreateSession())
        {
            var services = _store.Open(session);
            var stored = await services.Orders.FindByIdAsync(order.ItemId, TestContext.Current.CancellationToken);
            var receiver = new PurchaseOrderReceiver(services.Inventory, services.Orders, ProcurementTestStore.Clock(), [new RequisitionReceiptHandler(services.Service)]);

            await receiver.ReceiveAsync(stored, new Dictionary<string, int> { [stored.Lines[0].LineId] = 2 }, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        var requisition = await FindAsync(id);

        Assert.Equal((PurchaseRequisitionStatus.Received, 2, 2), (requisition.Status, requisition.Lines[0].Received, requisition.Lines[0].ReadyToDeliver));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PurchaseOrder_CanceledOrDeleted_ReleasesTheRequisitionToBeOrderedAgain(bool cancel)
    {
        // Arrange: a requisition aggregated into a draft purchase order (review should-fix: a canceled or deleted order
        // left its requisition lines marked ordered, so they could never be ordered again).
        await _store.AddItemAsync("fw", "FW-100");
        var id = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 2, "acc-northwind", "Northwind"));
        var order = Assert.Single((await OrderAsync(id)).PurchaseOrders);

        // Act: the page's Cancel or Delete, through the ordering service the page and the AI tools share.
        await using (var session = _store.Store.CreateSession())
        {
            var services = _store.Open(session);
            var ordering = new PurchaseOrderOrdering(services.Orders, [new RequisitionPurchaseOrderHandler(services.Service)], ProcurementTestStore.Clock());
            var stored = await services.Orders.FindByIdAsync(order.ItemId, TestContext.Current.CancellationToken);

            Assert.True(cancel
                ? await ordering.CancelAsync(stored, TestContext.Current.CancellationToken)
                : await ordering.DeleteAsync(stored, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var released = await FindAsync(id);
        var again = await OrderAsync(id);

        // Assert
        Assert.Equal(PurchaseRequisitionStatus.Submitted, released.Status);
        Assert.Null(released.Lines[0].PurchaseOrderId);
        Assert.Equal(2, released.Lines[0].ToOrder);
        Assert.Single(again.PurchaseOrders);
    }

    [Fact]
    public void SubmitToPurchasing_PostsTheRequisitionForm()
    {
        // The Submit to purchasing button posted an empty form of its own, so quantities changed and not yet saved were
        // lost (review should-fix). It posts the requisition's form, which the Submit action saves first.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var view = File.ReadAllText(Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.Inventory", "Views", "PurchaseRequisitionsAdmin", "Edit.cshtml"));
        var button = Assert.Single(view.Split('\n'), line => line.Contains("@T[\"Submit to purchasing\"]", StringComparison.Ordinal));

        Assert.Contains("form=\"purchase-requisition-form\"", button, StringComparison.Ordinal);
        Assert.Contains("formaction=\"@Url.Action(\"Submit\"", button, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PurchaseOrder_OverPolicyAmount_WaitsForApproval()
    {
        // Arrange: a policy serves purchase orders of 1,000.00 and more.
        var resolver = new Mock<IApprovalPolicyResolver>();
        resolver.Setup(policies => policies.ResolveAsync(It.Is<ApprovalSubmission>(submission => submission.SubjectKind == InventoryConstants.PurchaseOrderApprovalType && submission.Amount >= 1000m), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApprovalPolicy { Name = "big-purchases" });
        var handler = new PurchaseOrderApprovalHandler(resolver.Object);
        var big = new PurchaseOrderOrderingContext(new PurchaseOrder { ItemId = "po-big", Currency = "USD", Lines = [new PurchaseOrderLine { Ordered = 2, UnitCost = 600m }] }, new ClaimsPrincipal());
        var small = new PurchaseOrderOrderingContext(new PurchaseOrder { ItemId = "po-small", Currency = "USD", Lines = [new PurchaseOrderLine { Ordered = 1, UnitCost = 300m }] }, new ClaimsPrincipal());

        // Act
        await handler.OrderingAsync(big, TestContext.Current.CancellationToken);
        await handler.OrderingAsync(small, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(big.NeedsApproval);
        Assert.False(small.NeedsApproval);
    }

    [Fact]
    public async Task Requester_SeesOnlyTheirOwnRequisitions()
    {
        // Arrange
        await _store.AddItemAsync("fw", "FW-100");
        await CreateAsync(PurchaseRequisitionStatus.Draft, ownerId: "user-a", ("fw", 1, null, null));
        await CreateAsync(PurchaseRequisitionStatus.Draft, ownerId: "user-b", ("fw", 1, null, null));
        var requester = new PurchaseRequisitionAccessService(TestSecurity.Granting(ProcurementPermissions.RequestPurchases));
        var purchasing = new PurchaseRequisitionAccessService(TestSecurity.Granting(ProcurementPermissions.ManageRequisitions));

        // Act
        var own = await PageAsync(await requester.ApplyScopeAsync(TestSecurity.User("a", "user-a")));
        var all = await PageAsync(await purchasing.ApplyScopeAsync(TestSecurity.User("user-p")));
        var nobody = await new PurchaseRequisitionAccessService(TestSecurity.Granting()).ApplyScopeAsync(TestSecurity.User("user-c"));

        // Assert
        Assert.Equal("user-a", Assert.Single(own).OwnerId);
        Assert.Equal(2, all.Count);
        Assert.Null(nobody);
    }

    [Fact]
    public async Task Recipe_ExportThenImport_GivesTheSameRequisition()
    {
        // Arrange: a requisition on this site, and a second site with the same stock item.
        await _store.AddItemAsync("fw", "FW-100");
        var id = await CreateAsync(PurchaseRequisitionStatus.Submitted, ("fw", 2, "acc-northwind", "Northwind"));
        await using var other = await ProcurementTestStore.CreateAsync();
        await other.AddItemAsync("fw", "FW-100");

        // Act
        System.Text.Json.Nodes.JsonObject step;

        await using (var session = _store.Store.CreateSession())
        {
            step = await RecipeRoundTrip.ExportAsync(new PurchaseRequisitionsDeploymentSource(_store.Open(session).Requisitions), new PurchaseRequisitionsDeploymentStep());
        }

        IList<string> errors;

        await using (var session = other.Store.CreateSession())
        {
            errors = await RecipeRoundTrip.RunAsync(new PurchaseRequisitionsRecipeStep(other.Open(session).Requisitions), step);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Empty(errors);

        var original = await FindAsync(id);
        await using var check = other.Store.CreateSession();
        var imported = await new PurchaseRequisitionStore(check).FindByIdAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(imported);
        Assert.Equal((original.Number, original.Title, original.Status, original.Currency), (imported.Number, imported.Title, imported.Status, imported.Currency));
        Assert.Equal(original.Lines.Select(line => (line.LineId, line.StockItemId, line.Quantity, line.UnitCost, line.SupplierAccountId)), imported.Lines.Select(line => (line.LineId, line.StockItemId, line.Quantity, line.UnitCost, line.SupplierAccountId)));
    }

    private async Task<IReadOnlyList<PurchaseRequisition>> PageAsync(PurchaseRequisitionScope scope)
    {
        await using var session = _store.Store.CreateSession();

        return (await new PurchaseRequisitionStore(session).PageAsync(new PurchaseRequisitionQuery { All = true }, scope, 0, 50, TestContext.Current.CancellationToken)).Items;
    }

    private Task<string> CreateAsync(PurchaseRequisitionStatus status, params (string StockItemId, int Quantity, string SupplierAccountId, string Supplier)[] lines)
        => CreateAsync(status, ownerId: "user-buyer", lines);

    private async Task<string> CreateAsync(PurchaseRequisitionStatus status, string ownerId, params (string StockItemId, int Quantity, string SupplierAccountId, string Supplier)[] lines)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var requisition = await services.Requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        requisition.Title = "Office refresh";
        requisition.Status = status;
        requisition.Currency = "USD";
        requisition.OwnerId = ownerId;
        requisition.Lines = [.. lines.Select(line => new PurchaseRequisitionLine { StockItemId = line.StockItemId, Quantity = line.Quantity, UnitCost = 10m, SupplierAccountId = line.SupplierAccountId, Supplier = line.Supplier })];

        Assert.True((await services.Requisitions.ValidateAsync(requisition, TestContext.Current.CancellationToken)).Succeeded);
        await services.Requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return requisition.ItemId;
    }

    private async Task<PurchaseRequisitionOrderResult> OrderAsync(params string[] ids)
    {
        await using var session = _store.Store.CreateSession();
        var result = await _store.Open(session).Service.CreatePurchaseOrdersAsync(ids, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    private async Task<PurchaseRequisition> FindAsync(string id)
    {
        await using var session = _store.Store.CreateSession();

        return await new PurchaseRequisitionStore(session).FindByIdAsync(id, TestContext.Current.CancellationToken);
    }
}
