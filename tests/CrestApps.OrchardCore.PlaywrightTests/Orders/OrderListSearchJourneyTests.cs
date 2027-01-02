using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Orders;

/// <summary>
/// The searches of the orders, returns and purchase orders lists find a record by words of what is on it and of who it is
/// for, in any order, and their search boxes stay wide enough on a phone to read what was typed.
/// </summary>
public sealed class OrderListSearchJourneyTests
{
    // The least a search box may be wide: about twenty letters.
    private const int ReadableWidth = 180;

    // The filters of an admin list, whose selects Orchard Core's bootstrap-select replaces with buttons that show no focus.
    private static readonly string[] _listFindings = ["focus-visible: button \""];

    private readonly SiteFixture _site;

    public OrderListSearchJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_FindOrdersReturnsAndPurchaseOrders_ByTheWordsOnThem(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up a store of its own in the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            OrderConstants.Features.Returns,
            InventoryConstants.Features.PurchaseOrders);

        await SeedAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act and assert: the words are of the item and of the customer, and not in the order they are stored in.
        await page.GotoAsync("Admin/orders");
        await AssertFindsAsync(page, "mug reyes", "ORD-1001", "ORD-1002");
        await CheckAsync(page, "orders-search");
        await AssertFindsAsync(page, "LANTERN-1", "ORD-1002", "ORD-1001");

        await page.GotoAsync("Admin/returns");
        await AssertFindsAsync(page, "camp dana", "RET-1", "RET-2");
        await CheckAsync(page, "returns-search");

        await page.GotoAsync("Admin/purchase-orders");
        await AssertFindsAsync(page, "mug northwind", "PO-1", "PO-2");
        await CheckAsync(page, "purchase-orders-search");

        // A word on neither of them finds nothing.
        await SearchAsync(page, "mug zebra");
        await Assertions.Expect(page.Page.GetByText("No purchase orders match the current filter.")).ToBeVisibleAsync();

        // The form says what starting with the low items counts.
        await page.GotoAsync("Admin/purchase-orders/create");
        await Assertions.Expect(page.Page.GetByText("counting what is already on its way")).ToBeVisibleAsync();
        await CheckAsync(page, "purchase-order-create");
    }

    private static async Task AssertFindsAsync(SitePage page, string search, string found, string leftOut)
    {
        await SearchAsync(page, search);

        var list = page.Page.Locator(".admin-list");

        await Assertions.Expect(list).ToContainTextAsync(found);
        await Assertions.Expect(list).Not.ToContainTextAsync(leftOut);
    }

    private static async Task SearchAsync(SitePage page, string search)
    {
        var box = page.Page.Locator("input[name='Options.Search']");

        await box.FillAsync(search);
        await box.PressAsync("Enter");
        await page.Page.WaitForURLAsync(url => url.Contains("Search=", StringComparison.OrdinalIgnoreCase));
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(box).ToHaveValueAsync(search);

        var bounds = await box.BoundingBoxAsync();

        Assert.True(bounds.Width >= ReadableWidth, $"The search box is {bounds.Width} pixels wide.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _listFindings);
    }

    private Task SeedAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var orders = services.GetRequiredService<IOrderStore>();
            var returns = services.GetRequiredService<IOrderReturnStore>();
            var purchaseOrders = services.GetRequiredService<IPurchaseOrderStore>();
            var number = 1;

            foreach (var (title, sku, customer, supplier) in new[]
            {
                ("Enamel camp mug", "MUG-1", "Dana Reyes", "Northwind Supply"),
                ("Brass lantern", "LANTERN-1", "Pat Lee", "Contoso Lighting"),
            })
            {
                var email = customer.Split(' ')[0].ToLowerInvariant() + "@example.com";
                var order = new Order
                {
                    ItemId = "order-" + number,
                    OrderNumber = "ORD-100" + number,
                    Status = OrderStatus.Paid,
                    Currency = "USD",
                    Subtotal = 40m,
                    CustomerName = customer,
                    CustomerEmail = email,
                    CreatedUtc = DateTime.UtcNow,
                    ModifiedUtc = DateTime.UtcNow,
                    PaidUtc = DateTime.UtcNow,
                    Lines = [new OrderLine { LineId = "line-1", Title = title, Sku = sku, Quantity = 1, UnitPrice = 40m, LineTotal = 40m }],
                };

                await orders.CreateAsync(order, TestContext.Current.CancellationToken);
                await returns.CreateAsync(new OrderReturn
                {
                    ItemId = "return-" + number,
                    Number = "RET-" + number,
                    OrderId = order.ItemId,
                    OrderNumber = order.OrderNumber,
                    CustomerName = customer,
                    CustomerEmail = email,
                    Currency = "USD",
                    CreatedUtc = DateTime.UtcNow,
                    ModifiedUtc = DateTime.UtcNow,
                    Lines = [new OrderReturnLine { LineId = "line-1", Title = title, Sku = sku, Quantity = 1, UnitPrice = 40m, Reason = "Too small" }],
                }, TestContext.Current.CancellationToken);
                await purchaseOrders.CreateAsync(new PurchaseOrder
                {
                    ItemId = "purchase-order-" + number,
                    Number = "PO-" + number,
                    Supplier = supplier,
                    Currency = "USD",
                    CreatedUtc = DateTime.UtcNow,
                    ModifiedUtc = DateTime.UtcNow,
                    Lines = [new PurchaseOrderLine { LineId = "line-1", StockItemId = "stock-" + number, Title = title, Sku = sku, Ordered = 12, UnitCost = 9m }],
                }, TestContext.Current.CancellationToken);

                number++;
            }
        });
}
