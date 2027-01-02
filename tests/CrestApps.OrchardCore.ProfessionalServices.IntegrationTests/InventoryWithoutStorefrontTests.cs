using CrestApps.Core;
using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Inventory and Purchase Orders run on a tenant without the store: enabling them turns on
/// Products and Commerce Foundation, never the storefront Commerce feature, Orders, Carts or Checkout; stock is received
/// through a purchase order, and the Inventory and Purchase Orders admin pages load.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class InventoryWithoutStorefrontTests
{
    private static readonly string[] _storeFeatures =
    [
        CommerceConstants.Features.Area,
        OrderConstants.Features.Orders,
        CartConstants.Features.Carts,
        CheckoutConstants.Features.Area,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public InventoryWithoutStorefrontTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Inventory_RunsWithoutStorefront()
    {
        // Arrange: a bare tenant with only Inventory and Purchase Orders asked for.
        var tenant = await _host.CreateTenantFromRecipeAsync(OrchardTestHost.BlankRecipe, InventoryConstants.Features.Inventory, InventoryConstants.Features.PurchaseOrders);
        var stockItemId = await _host.InTenantAsync(tenant, async services =>
        {
            var item = new StockItem
            {
                ItemId = UniqueId.GenerateId(),
                ContentItemId = "router",
                Title = "Router",
                Sku = "RTR-1",
                LocationId = InventoryConstants.DefaultLocationId,
            };

            await services.GetRequiredService<IStockItemStore>().CreateAsync(item, TestContext.Current.CancellationToken);

            return item.ItemId;
        });
        var orderId = await _host.InTenantAsync(tenant, async services =>
        {
            var order = new PurchaseOrder
            {
                ItemId = UniqueId.GenerateId(),
                Number = "PO-1",
                Supplier = "Northwind Supply",
                Currency = "USD",
                Status = PurchaseOrderStatus.Ordered,
                Lines = [new PurchaseOrderLine { LineId = "l1", StockItemId = stockItemId, Title = "Router", Ordered = 4, UnitCost = 120m }],
            };

            await services.GetRequiredService<IPurchaseOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            return order.ItemId;
        });

        // Act
        var received = await _host.InTenantAsync(tenant, async services =>
        {
            var order = await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<PurchaseOrderReceiver>().ReceiveAsync(order, new Dictionary<string, int> { ["l1"] = 4 }, new StockActor(null, "Receiving"), TestContext.Current.CancellationToken);
        });
        var (enabled, onHand, status) = await _host.InTenantAsync(tenant, async services =>
        {
            var features = (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
            var item = await services.GetRequiredService<IStockItemStore>().FindByIdAsync(stockItemId, TestContext.Current.CancellationToken);
            var order = await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            return (features, item.OnHand, order.Status);
        });
        var failures = await ProfessionalServicesAdminPages.FindFailuresAsync(_host, tenant, "Admin/inventory", "Admin/purchase-orders");

        // Assert
        Assert.Contains(ProductConstants.Feature.ModuleId, enabled);
        Assert.Contains(CommerceConstants.Features.Foundation, enabled);
        Assert.All(_storeFeatures, feature => Assert.DoesNotContain(feature, enabled));
        Assert.Equal((4, 4, PurchaseOrderStatus.Received), (received, onHand, status));
        Assert.Empty(failures);
    }

    [Fact]
    public async Task ProfessionalServicesTenant_WithInventory_HasNoStorefront()
    {
        // Arrange and act: a tenant from the Professional Services recipe, which turns Inventory on for procurement.
        var tenant = await _host.CreateTenantAsync(InventoryConstants.Features.Inventory, InventoryConstants.Features.PurchaseOrders);
        var enabled = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal));

        // Assert
        Assert.Contains(InventoryConstants.Features.PurchaseOrders, enabled);
        Assert.All(_storeFeatures, feature => Assert.DoesNotContain(feature, enabled));
    }
}
