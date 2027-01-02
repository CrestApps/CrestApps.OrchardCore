using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The reviewer's double asset: a serialized device delivered to a customer on a work order becomes the
/// customer's asset, and when the device later reports through the RMM tool, the sync finds that asset by its serial
/// number instead of making a second one, so the device is billed once. The other way round, a device the RMM tool
/// reported first is the asset the delivered unit takes.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class SerialDeliveryAssetTests
{
    private static readonly string[] _features =
    [
        .. ProcurementHost.Features,
        WorkOrdersConstants.Features.WorkOrders,
        AssetsConstants.Features.Discovery,
        RmmConstants.Features.Rmm,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public SerialDeliveryAssetTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task DeliveredOnAWorkOrder_ThenSyncedFromRmm_IsOneAsset()
    {
        // Arrange: two routers on the van; a work order of an account with a router line.
        var tenant = await _host.CreateTenantAsync(_features);
        var (stockItemId, assetTypeId) = await ProcurementHost.AddRouterAsync(_host, tenant);
        await StockAsync(tenant, stockItemId, "van", "SN-2001", "SN-2002");
        var (workOrderId, lineId, accountId) = await WorkOrderAsync(tenant, stockItemId);

        // Act: the technician fits SN-2001; then the RMM tool reports the device with that serial number.
        var used = await _host.InTenantAsync(tenant, services => services.GetRequiredService<WorkOrderService>().UsePartAsync(workOrderId, lineId, 1m, "van", ["SN-2001"], "tech", TestContext.Current.CancellationToken));
        var synced = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAssetDiscoveryService>().UpsertAsync(RmmConstants.AssetSourceName, new DiscoveredAsset
        {
            Key = "device-77",
            AssetTypeId = assetTypeId,
            Name = "BRANCH-RTR",
            SerialNumber = "SN-2001",
            OwnerKind = AssetOwnerKind.Account,
            OwnerId = accountId,
        }, TestContext.Current.CancellationToken));

        // Assert: one asset, the account's, known by the unit and the device.
        Assert.True(used.Succeeded, string.Join(" ", used.Errors));
        Assert.Equal(AssetDiscoveryOutcome.Updated, synced.Outcome);

        var asset = Assert.Single(await AssetsWithSerialAsync(tenant, "SN-2001"));
        Assert.Equal(asset.ItemId, synced.AssetId);
        Assert.Equal((AssetOwnerKind.Account, accountId), (asset.OwnerKind, asset.OwnerId));
        Assert.Equal([InventoryConstants.AssetKeySource, RmmConstants.AssetSourceName], asset.ExternalKeys.Select(key => key.Source).Order(StringComparer.Ordinal));

        var workOrder = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<WorkOrderService>().FindAsync(workOrderId, TestContext.Current.CancellationToken));
        Assert.Equal(["SN-2001"], workOrder.Lines[0].SerialNumbers);
        Assert.Contains(asset.ItemId, workOrder.AssetIds);

        var (unit, link) = await _host.InTenantAsync(tenant, async services =>
        {
            var found = await services.GetRequiredService<TrackedUnitStore>().FindSerialAsync(stockItemId, "SN-2001", TestContext.Current.CancellationToken);
            var linked = await services.GetRequiredService<IRecordLinkStore>().FindAsync(new RecordRef(AssetsConstants.RecordKind, asset.ItemId), new RecordRef(WorkOrdersConstants.RecordKind, workOrderId), InventoryConstants.LinkKinds.DeliveredBy, TestContext.Current.CancellationToken);

            return (found, linked);
        });

        Assert.Equal((TrackedUnitStatus.Issued, asset.ItemId), (unit.Status, unit.AssetId));
        Assert.Equal(new RecordRef(WorkOrdersConstants.RecordKind, workOrderId), unit.Issues[^1].IssuedFor);
        Assert.NotNull(link);
    }

    [Fact]
    public async Task SyncedFromRmm_ThenDelivered_IsOneAsset()
    {
        // Arrange: the RMM tool already reported SN-3001 at the account before the unit was fitted.
        var tenant = await _host.CreateTenantAsync(_features);
        var (stockItemId, assetTypeId) = await ProcurementHost.AddRouterAsync(_host, tenant);
        await StockAsync(tenant, stockItemId, "van", "SN-3001");
        var (workOrderId, lineId, accountId) = await WorkOrderAsync(tenant, stockItemId);
        var synced = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAssetDiscoveryService>().UpsertAsync(RmmConstants.AssetSourceName, new DiscoveredAsset
        {
            Key = "device-88",
            AssetTypeId = assetTypeId,
            SerialNumber = "SN-3001",
            OwnerKind = AssetOwnerKind.Account,
            OwnerId = accountId,
        }, TestContext.Current.CancellationToken));

        // Act: the technician fits the units received first, which is SN-3001.
        var used = await _host.InTenantAsync(tenant, services => services.GetRequiredService<WorkOrderService>().UsePartAsync(workOrderId, lineId, 1m, "van", null, "tech", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(AssetDiscoveryOutcome.Created, synced.Outcome);
        Assert.True(used.Succeeded, string.Join(" ", used.Errors));

        var asset = Assert.Single(await AssetsWithSerialAsync(tenant, "SN-3001"));
        Assert.Equal(synced.AssetId, asset.ItemId);
        Assert.Equal([InventoryConstants.AssetKeySource, RmmConstants.AssetSourceName], asset.ExternalKeys.Select(key => key.Source).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task DeliveredWithAnotherCustomersSerialNumber_LeavesTheirAsset_AndMakesItsOwn()
    {
        // Arrange: another customer's device of another maker, entered by hand, has the serial number of a router on the van.
        var tenant = await _host.CreateTenantAsync(_features);
        var (stockItemId, assetTypeId) = await ProcurementHost.AddRouterAsync(_host, tenant);
        await StockAsync(tenant, stockItemId, "van", "12345");
        var (workOrderId, lineId, accountId) = await WorkOrderAsync(tenant, stockItemId);
        var theirs = await _host.InTenantAsync(tenant, async services =>
        {
            var assets = services.GetRequiredService<AssetManager>();
            var asset = await assets.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            asset.Name = "Warehouse printer";
            asset.AssetTypeId = assetTypeId;
            asset.Manufacturer = "Contoso Printers";
            asset.SerialNumber = "12345";
            asset.OwnerKind = AssetOwnerKind.Account;
            asset.OwnerId = "acc-other";
            await assets.CreateAsync(asset, TestContext.Current.CancellationToken);

            return asset.ItemId;
        });

        // Act: the technician fits the router.
        var used = await _host.InTenantAsync(tenant, services => services.GetRequiredService<WorkOrderService>().UsePartAsync(workOrderId, lineId, 1m, "van", ["12345"], "tech", TestContext.Current.CancellationToken));

        // Assert: the other customer still has their printer, and the router is a new asset of the account.
        Assert.True(used.Succeeded, string.Join(" ", used.Errors));

        var assets = await AssetsWithSerialAsync(tenant, "12345");
        var printer = Assert.Single(assets, asset => asset.ItemId == theirs);
        Assert.Equal((AssetOwnerKind.Account, "acc-other"), (printer.OwnerKind, printer.OwnerId));

        var router = Assert.Single(assets, asset => asset.ItemId != theirs);
        Assert.Equal((AssetOwnerKind.Account, accountId), (router.OwnerKind, router.OwnerId));
        Assert.Contains(router.ExternalKeys, key => key.Source == InventoryConstants.AssetKeySource);
    }

    // Receives the serial numbers at a location on a purchase order made for them.
    private Task StockAsync(TestTenant tenant, string stockItemId, string locationId, params string[] serialNumbers)
        => _host.InTenantAsync(tenant, async services =>
        {
            var order = new PurchaseOrder
            {
                ItemId = UniqueId.GenerateId(),
                Number = "PO-SERIALS",
                Supplier = "Northwind Traders",
                LocationId = locationId,
                Currency = "USD",
                Status = PurchaseOrderStatus.Ordered,
                Lines = [new PurchaseOrderLine { LineId = UniqueId.GenerateId(), StockItemId = stockItemId, Title = "Router", Ordered = serialNumbers.Length, UnitCost = 250m }],
            };

            await services.GetRequiredService<IPurchaseOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            var result = await services.GetRequiredService<PurchaseOrderReceiver>().ReceiveAsync(
                order,
                [new PurchaseOrderReceiptLine { LineId = order.Lines[0].LineId, Quantity = serialNumbers.Length, SerialNumbers = serialNumbers }],
                new StockActor(null, "Receiving"),
                TestContext.Current.CancellationToken);

            Assert.False(result.Refused, string.Join(" ", result.Errors));
        });

    // An open work order of a new account with a line for the router.
    private Task<(string WorkOrderId, string LineId, string AccountId)> WorkOrderAsync(TestTenant tenant, string stockItemId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Branch office";
            account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = account.DisplayText);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var types = services.GetRequiredService<ICatalogManager<WorkOrderType>>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "Install";
            type.BillingMode = WorkOrderBillingMode.NotBillable;
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            var lineId = UniqueId.GenerateId();
            var workOrders = services.GetRequiredService<WorkOrderService>();
            var created = await workOrders.CreateAsync(new WorkOrder
            {
                TypeId = type.ItemId,
                AccountId = account.ContentItemId,
                Summary = "Fit the branch router",
                Lines = [new WorkOrderLine { Id = lineId, Kind = WorkOrderLineKind.Product, StockItemId = stockItemId, Description = "Router", QuantityEstimated = 1m }],
            }, "tester", TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var started = await workOrders.ChangeStatusAsync(created.WorkOrder.ItemId, WorkOrderStatus.InProgress, null, null, "tester", TestContext.Current.CancellationToken);

            Assert.True(started.Succeeded, string.Join(" ", started.Errors));

            return (created.WorkOrder.ItemId, created.WorkOrder.Lines[0].Id, account.ContentItemId);
        });

    private Task<IReadOnlyList<Asset>> AssetsWithSerialAsync(TestTenant tenant, string serialNumber)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<AssetStore>().ListBySerialNumberAsync(serialNumber, 10, TestContext.Current.CancellationToken));
}
