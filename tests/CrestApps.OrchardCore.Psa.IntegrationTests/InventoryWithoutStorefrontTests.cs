using System.Net;
using CrestApps.Core;
using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Inventory and Purchase Orders run on a tenant without the store (WP12-T01, decision D-23): enabling them turns on
/// Products and Commerce Foundation, never the storefront Commerce feature, Orders, Carts or Checkout; stock is received
/// through a purchase order, and the Inventory and Purchase Orders admin pages load.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class InventoryWithoutStorefrontTests
{
    private static readonly string[] _storeFeatures =
    [
        CommerceConstants.Features.Area,
        OrderConstants.Features.Orders,
        CartConstants.Features.Carts,
        CheckoutConstants.Features.Area,
    ];

    private readonly PsaTestHost _host;

    public InventoryWithoutStorefrontTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Inventory_RunsWithoutStorefront()
    {
        // Arrange: a bare tenant (no session policy) with only Inventory and Purchase Orders asked for.
        var tenant = await _host.CreateTenantFromRecipeAsync(PsaTestHost.BlankRecipeName, InventoryConstants.Features.Inventory, InventoryConstants.Features.PurchaseOrders);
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
        var inventoryPage = await GetAdminPageAsync(tenant, "Admin/inventory");
        var purchaseOrdersPage = await GetAdminPageAsync(tenant, "Admin/purchase-orders");

        // Assert
        Assert.Contains(ProductConstants.Feature.ModuleId, enabled);
        Assert.Contains(CommerceConstants.Features.Foundation, enabled);
        Assert.All(_storeFeatures, feature => Assert.DoesNotContain(feature, enabled));
        Assert.Equal((4, 4, PurchaseOrderStatus.Received), (received, onHand, status));
        Assert.Equal(HttpStatusCode.OK, inventoryPage);
        Assert.Equal(HttpStatusCode.OK, purchaseOrdersPage);
    }

    [Fact]
    public async Task PsaTenant_WithInventory_HasNoStorefront()
    {
        // Arrange and act: a tenant from the Psa recipe, which turns Inventory on for procurement.
        var tenant = await _host.CreateTenantAsync(InventoryConstants.Features.Inventory, InventoryConstants.Features.PurchaseOrders);
        var enabled = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal));

        // Assert
        Assert.Contains(InventoryConstants.Features.PurchaseOrders, enabled);
        Assert.All(_storeFeatures, feature => Assert.DoesNotContain(feature, enabled));
    }

    // Signs in as the tenant's administrator with a cookie made as the site makes it, and asks for an admin page.
    private async Task<HttpStatusCode> GetAdminPageAsync(PsaTenant tenant, string path)
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = await _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/{path}");

        request.Headers.Add("Cookie", string.Join("; ", cookies));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }
}
