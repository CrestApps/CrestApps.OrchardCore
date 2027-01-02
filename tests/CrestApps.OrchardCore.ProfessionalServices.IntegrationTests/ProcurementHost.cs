using CrestApps.Core;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The procurement steps of the professional services integration tests, each in its own unit of work on a real tenant: a
/// serialized stock item with an asset type, purchase orders made from requisitions and sent, receipts with serial
/// numbers and deliveries.
/// </summary>
internal static class ProcurementHost
{
    /// <summary>
    /// The features procurement needs beside the Professional Services recipe's.
    /// </summary>
    public static readonly string[] Features =
    [
        InventoryConstants.Features.Inventory,
        InventoryConstants.Features.PurchaseOrders,
        InventoryConstants.Features.Requisitions,
        InventoryConstants.Features.Tracking,
    ];

    /// <summary>
    /// Adds an asset type and a serialized stock item, for the product <c>product-router</c> with the SKU
    /// <c>RTR-100</c>, whose delivered units become assets of the type.
    /// </summary>
    public static Task<(string StockItemId, string AssetTypeId)> AddRouterAsync(ProfessionalServicesTestHost host, TestTenant tenant)
        => host.InTenantAsync(tenant, async services =>
        {
            var types = services.GetRequiredService<AssetTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "Router";
            type.Category = AssetCategory.CustomerUnit;
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            var item = new StockItem
            {
                ItemId = UniqueId.GenerateId(),
                ContentItemId = "product-router",
                Title = "Router",
                Sku = "RTR-100",
                Tracking = StockTracking.Serial,
                AssetTypeId = type.ItemId,
            };

            await services.GetRequiredService<IStockItemStore>().CreateAsync(item, TestContext.Current.CancellationToken);

            return (item.ItemId, type.ItemId);
        });

    /// <summary>
    /// Turns a requisition into its purchase order, then marks it ordered as the purchase order page does.
    /// </summary>
    public static async Task<string> OrderAsync(ProfessionalServicesTestHost host, TestTenant tenant, string requisitionId)
    {
        var orderId = await host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<IPurchaseRequisitionService>().CreatePurchaseOrdersAsync([requisitionId], new StockActor(null, "Purchasing"), TestContext.Current.CancellationToken);

            Assert.True(result.Errors.Count == 0, string.Join(" ", result.Errors));

            return Assert.Single(result.PurchaseOrders).ItemId;
        });

        await host.InTenantAsync(tenant, async services =>
        {
            var orders = services.GetRequiredService<IPurchaseOrderStore>();
            var order = await orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);
            var ordering = new PurchaseOrderOrderingContext(order, new System.Security.Claims.ClaimsPrincipal());

            foreach (var handler in services.GetServices<IPurchaseOrderHandler>())
            {
                await handler.OrderingAsync(ordering, TestContext.Current.CancellationToken);
            }

            Assert.False(ordering.NeedsApproval);

            order.Status = PurchaseOrderStatus.Ordered;
            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
        });

        return orderId;
    }

    /// <summary>
    /// Receives every line of a purchase order with the serial numbers given.
    /// </summary>
    public static Task ReceiveAsync(ProfessionalServicesTestHost host, TestTenant tenant, string orderId, params string[] serialNumbers)
        => host.InTenantAsync(tenant, async services =>
        {
            var order = await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken);
            var result = await services.GetRequiredService<PurchaseOrderReceiver>().ReceiveAsync(
                order,
                [new PurchaseOrderReceiptLine { LineId = order.Lines[0].LineId, Quantity = order.Lines[0].Outstanding, SerialNumbers = serialNumbers }],
                new StockActor(null, "Receiving"),
                TestContext.Current.CancellationToken);

            Assert.False(result.Refused, string.Join(" ", result.Errors));
        });

    /// <summary>
    /// Delivers a requisition's first line with the serial numbers given.
    /// </summary>
    public static async Task<PurchaseRequisitionDeliveryResult> DeliverAsync(ProfessionalServicesTestHost host, TestTenant tenant, string requisitionId, params string[] serialNumbers)
    {
        var lineId = await host.InTenantAsync(tenant, async services => (await services.GetRequiredService<PurchaseRequisitionManager>().FindByIdAsync(requisitionId, TestContext.Current.CancellationToken)).Lines[0].LineId);

        return await host.InTenantAsync(tenant, services => services.GetRequiredService<IPurchaseRequisitionDelivery>().DeliverAsync(
            requisitionId,
            new Dictionary<string, IReadOnlyList<string>> { [lineId] = serialNumbers },
            new StockActor(null, "Delivery"),
            TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Lists an account's assets.
    /// </summary>
    public static Task<IReadOnlyList<CrestApps.OrchardCore.Assets.Models.Asset>> AssetsOfAsync(ProfessionalServicesTestHost host, TestTenant tenant, string accountId)
        => host.InTenantAsync(tenant, services => services.GetRequiredService<AssetStore>().ListByOwnerAsync(AssetOwnerKind.Account, accountId, 50, TestContext.Current.CancellationToken));

    /// <summary>
    /// Reads a stock item.
    /// </summary>
    public static Task<StockItem> ItemAsync(ProfessionalServicesTestHost host, TestTenant tenant, string stockItemId)
        => host.InTenantAsync(tenant, async services => await services.GetRequiredService<IStockItemStore>().FindByIdAsync(stockItemId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Reads a requisition.
    /// </summary>
    public static Task<PurchaseRequisition> RequisitionAsync(ProfessionalServicesTestHost host, TestTenant tenant, string requisitionId)
        => host.InTenantAsync(tenant, async services => await services.GetRequiredService<PurchaseRequisitionManager>().FindByIdAsync(requisitionId, TestContext.Current.CancellationToken));

}
