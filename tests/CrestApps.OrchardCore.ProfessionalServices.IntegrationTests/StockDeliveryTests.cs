using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Serialized units delivered for a requisition become the customer's assets on a real tenant: one asset per
/// serial number, of the product's asset type, deployed, keyed by the unit and linked to the requisition; delivering
/// again makes no second asset.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class StockDeliveryTests
{
    private readonly ProfessionalServicesTestHost _host;

    public StockDeliveryTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Delivered_CreatesAssets()
    {
        // Arrange: a submitted requisition for two routers for the account acc-msp, ordered and received.
        var tenant = await _host.CreateTenantAsync(ProcurementHost.Features);
        var (stockItemId, assetTypeId) = await ProcurementHost.AddRouterAsync(_host, tenant);
        var requisitionId = await _host.InTenantAsync(tenant, async services =>
        {
            var requisitions = services.GetRequiredService<CrestApps.OrchardCore.Inventory.Core.Services.PurchaseRequisitionManager>();
            var requisition = await requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            requisition.Title = "Branch office";
            requisition.Status = PurchaseRequisitionStatus.Submitted;
            requisition.AccountId = "acc-msp";
            requisition.Currency = "USD";
            requisition.Lines = [new PurchaseRequisitionLine { StockItemId = stockItemId, Quantity = 2, UnitCost = 250m, Supplier = "Northwind Traders" }];
            await requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);

            return requisition.ItemId;
        });
        var orderId = await ProcurementHost.OrderAsync(_host, tenant, requisitionId);
        await ProcurementHost.ReceiveAsync(_host, tenant, orderId, "SN-1001", "SN-1002");

        // Act: deliver, then try again.
        var delivered = await ProcurementHost.DeliverAsync(_host, tenant, requisitionId, "SN-1001", "SN-1002");
        var again = await ProcurementHost.DeliverAsync(_host, tenant, requisitionId, "SN-1001");

        // Assert
        Assert.True(delivered.Errors.Count == 0, string.Join(" ", delivered.Errors));
        Assert.Equal(2, delivered.Delivered);
        Assert.Equal(0, again.Delivered);

        var assets = await ProcurementHost.AssetsOfAsync(_host, tenant, "acc-msp");
        Assert.Equal(["SN-1001", "SN-1002"], assets.Select(asset => asset.SerialNumber).Order(StringComparer.Ordinal));
        Assert.All(assets, asset => Assert.Equal((assetTypeId, AssetLifecycleState.Deployed, AssetStatus.Active, "product-router"), (asset.AssetTypeId, asset.LifecycleState, asset.Status, asset.ProductId)));
        Assert.All(assets, asset => Assert.Equal(InventoryConstants.AssetKeySource, Assert.Single(asset.ExternalKeys).Source));

        var linked = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IRecordLinkStore>().ListAsync(new RecordRef(InventoryConstants.RecordKinds.PurchaseRequisition, requisitionId), TestContext.Current.CancellationToken)).Count);
        Assert.Equal(2, linked);

        var requisition = await ProcurementHost.RequisitionAsync(_host, tenant, requisitionId);
        var item = await ProcurementHost.ItemAsync(_host, tenant, stockItemId);
        Assert.Equal(PurchaseRequisitionStatus.Delivered, requisition.Status);
        Assert.Equal((0, 0), (item.OnHand, item.Reserved));
    }
}
