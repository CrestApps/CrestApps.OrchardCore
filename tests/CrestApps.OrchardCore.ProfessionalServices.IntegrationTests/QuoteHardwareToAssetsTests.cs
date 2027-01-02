using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The procurement workflow end to end on a real tenant: an accepted quote's hardware section
/// becomes a purchase requisition for the quote, the requisition a purchase order, the receipt records the serial
/// numbers, and delivering the requisition makes the customer's assets, linked to the requisition. Converting the
/// section again makes nothing more.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class QuoteHardwareToAssetsTests
{
    private readonly ProfessionalServicesTestHost _host;

    public QuoteHardwareToAssetsTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task QuoteHardware_Requisition_PurchaseOrder_Receipt_Assets()
    {
        // Arrange: a serialized router in stock items and an accepted quote for the account acc-msp with a hardware
        // section of two routers.
        var tenant = await _host.CreateTenantAsync([InvoicingConstants.Features.Estimates, .. ProcurementHost.Features]);
        var (stockItemId, _) = await ProcurementHost.AddRouterAsync(_host, tenant);
        var estimateId = await AcceptedHardwareQuoteAsync(tenant);

        // Act 1: the hardware section becomes a requisition, once.
        var converted = await ConvertAsync(tenant, estimateId);
        var again = await ConvertAsync(tenant, estimateId);

        Assert.True(converted.Succeeded, string.Join(" ", converted.Errors));
        Assert.True(again.AlreadyDone);
        Assert.True(RecordRef.TryParse(converted.Conversion.TargetRef, out var target));
        Assert.Equal(InventoryConstants.RecordKinds.PurchaseRequisition, target.Kind);

        var requisition = await ProcurementHost.RequisitionAsync(_host, tenant, target.Id);
        Assert.Equal((PurchaseRequisitionStatus.Submitted, new RecordRef(InvoicingConstants.EstimateReferenceType, estimateId), "acc-msp"), (requisition.Status, requisition.Demand, requisition.AccountId));
        Assert.Equal((stockItemId, 2, 180m), (requisition.Lines[0].StockItemId, requisition.Lines[0].Quantity, requisition.Lines[0].UnitCost));

        // Act 2: purchasing picks the supplier and orders; the routers arrive with their serial numbers; they are
        // delivered to the customer.
        await _host.InTenantAsync(tenant, async services =>
        {
            var requisitions = services.GetRequiredService<PurchaseRequisitionManager>();
            var stored = await requisitions.FindByIdAsync(target.Id, TestContext.Current.CancellationToken);

            stored.Lines[0].Supplier = "Northwind Traders";
            await requisitions.UpdateAsync(stored, cancellationToken: TestContext.Current.CancellationToken);
        });

        var orderId = await ProcurementHost.OrderAsync(_host, tenant, target.Id);
        await ProcurementHost.ReceiveAsync(_host, tenant, orderId, "RTR-0001", "RTR-0002");
        var received = await ProcurementHost.RequisitionAsync(_host, tenant, target.Id);
        var delivered = await ProcurementHost.DeliverAsync(_host, tenant, target.Id, "RTR-0001", "RTR-0002");

        // Assert
        Assert.Equal(PurchaseRequisitionStatus.Received, received.Status);
        Assert.True(delivered.Errors.Count == 0, string.Join(" ", delivered.Errors));

        var order = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken));
        Assert.Equal((PurchaseOrderStatus.Received, "Northwind Traders", target.Id), (order.Status, order.Supplier, order.Lines[0].RequisitionId));

        var assets = await ProcurementHost.AssetsOfAsync(_host, tenant, "acc-msp");
        Assert.Equal(["RTR-0001", "RTR-0002"], assets.Select(asset => asset.SerialNumber).Order(StringComparer.Ordinal));
        Assert.All(assets, asset => Assert.Equal(AssetLifecycleState.Deployed, asset.LifecycleState));

        var links = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IRecordLinkStore>().ListAsync(target, TestContext.Current.CancellationToken));
        Assert.Equal(assets.Select(asset => asset.ItemId).Order(StringComparer.Ordinal), links.Select(link => link.From.Id).Order(StringComparer.Ordinal));

        var final = await ProcurementHost.RequisitionAsync(_host, tenant, target.Id);
        Assert.Equal(PurchaseRequisitionStatus.Delivered, final.Status);
    }

    private Task<EstimateCommandResult> ConvertAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "hardware", InventoryConstants.RecordKinds.PurchaseRequisition, TestContext.Current.CancellationToken));

    /// <summary>
    /// Creates, sends and accepts a quote for the account <c>acc-msp</c> with a hardware section of two routers
    /// (SKU <c>RTR-100</c>, 249.00 each, costing 180.00) and their installation.
    /// </summary>
    private async Task<string> AcceptedHardwareQuoteAsync(TestTenant tenant)
    {
        var estimateId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-msp"), Contact = new() { Name = "Fabrikam Ltd." } };
            estimate.Lines =
            [
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m },
                new DocumentLine { Id = "router", Kind = DocumentLineKind.Item, Sku = "RTR-100", Name = "Router", Quantity = 2m, UnitPrice = 249m, EstimateOptions = new EstimateLineOptions { UnitCost = 180m } },
                new DocumentLine { Id = "install", Kind = DocumentLineKind.Item, Name = "Installation", Quantity = 1m, UnitPrice = 150m },
            ];

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

        var sent = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(estimateId, TestContext.Current.CancellationToken));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        var accepted = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimateId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        return estimateId;
    }
}
