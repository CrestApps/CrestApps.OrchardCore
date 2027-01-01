using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.PlaywrightTests.Orders;

/// <summary>
/// An order staff put together for a buyer is in the currency its products are priced in, from the form it is made on to
/// the page the buyer paid it from. It used to be stored without one: its pages showed <c>¤20</c>, its checkout billed a
/// product priced in euros in the store's dollars, and a shipping rate in a currency never matched it.
/// </summary>
public sealed class AdminOrderCurrencyJourneyTests
{
    private const string OnlineStoreRecipe = "OnlineStore";
    private const string ProductName = "Wool blanket";
    private const string OtherProductName = "Trail map";
    private const string CustomerName = "pat";

    // The sign .NET's invariant culture writes for a currency it doesn't know.
    private const string UnknownCurrency = "¤";

    // The filters of an admin list, whose selects Orchard Core's bootstrap-select replaces with buttons that show no focus.
    private static readonly string[] _listFindings = ["focus-visible: button \"Every channel\"", "focus-visible: button \"Placed\""];

    private readonly SiteFixture _site;

    public AdminOrderCurrencyJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOrderMadeForABuyer_IsInItsProductsCurrency_UntilItIsPaid(string viewportName)
    {
        // Arrange: a store that sells in dollars, with a product priced in euros and a shipping rate in euros.
        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up a store of its own in the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(OnlineStoreRecipe, CheckoutConstants.Features.TestProvider);
        await SeedAsync(tenant);

        await using var staff = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await staff.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act 1: staff put the order together, then add a product priced in the store's dollars.
        await OpenAsync(staff, "Admin/orders/drafts/create");
        await staff.Page.Locator("input[name='CustomerEmail']").FillAsync(CustomerName + "@example.com");
        await AddProductAsync(staff, ProductName);
        await SubmitAsync(staff, "Update prices");
        await AddProductAsync(staff, OtherProductName);
        await SubmitAsync(staff, "Update prices");

        // Assert 1: the order is in the first product's currency, and the other product isn't added to it as if it were too.
        await Expect(staff.Page.Locator("tfoot")).ToContainTextAsync("€20");
        await Expect(staff.Page.Locator("tfoot")).Not.ToContainTextAsync("32.50");
        await Expect(Row(staff, OtherProductName)).ToContainTextAsync($"{OtherProductName} is priced in USD, and this order is in EUR.");
        await Expect(Row(staff, OtherProductName)).ToContainTextAsync("—");
        await CheckAsync(staff, "admin-order-form");

        // Act 2: they set a price for the other product and take the first one out, so the order moves to dollars.
        await staff.Page.GetByLabel($"Price each of {OtherProductName}").FillAsync("45");
        await staff.Page.GetByLabel($"Remove {ProductName}").CheckAsync();
        await SubmitAsync(staff, "Save draft");

        // Assert 2: 45 euros isn't saved as 45 dollars without asking.
        await Expect(staff.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("This order was in EUR and is now in USD.");
        await Expect(staff.Page.Locator("tfoot")).ToContainTextAsync("$45");
        await CheckAsync(staff, "admin-order-form-moved");

        // Act 3: they put the first product in its place, see the order in euros again, and save.
        await staff.Page.GetByLabel($"Remove {OtherProductName}").CheckAsync();
        await AddProductAsync(staff, ProductName);
        await SubmitAsync(staff, "Update prices");
        await SubmitAsync(staff, "Save draft");

        // Assert 3: the order's page shows the currency.
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("A draft made by admin");
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("€20");
        await CheckAsync(staff, "admin-order-draft");
        var orderPath = new Uri(staff.Page.Url).AbsolutePath;
        var payLink = await staff.Page.Locator("#order-pay-link").InputValueAsync();

        // Act 4: the buyer opens the pay link.
        await using var buyer = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await buyer.SignInAsync(CustomerName, TestSiteLogin.Password);
        await OpenAsync(buyer, payLink);

        // Assert 4: they are billed what the product costs, not the same number in the store's currency.
        await Expect(buyer.Page.Locator("body")).ToContainTextAsync("EUR 20.00");
        await OpenAsync(buyer, "account/orders/" + orderPath[(orderPath.LastIndexOf('/') + 1)..]);
        await Expect(buyer.Page.Locator("table tfoot, table").First).ToContainTextAsync("€20");
        await CheckAsync(buyer, "buyer-order-to-pay");

        // Act 5: they check out. The shipping rate in the order's currency is offered, so they can pay.
        await OpenAsync(buyer, payLink);
        await PayAsync(buyer);

        // Assert 5
        await Expect(buyer.Page.Locator("body")).ToContainTextAsync("EUR 25.00");
        await staff.Page.GotoAsync(orderPath);
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("€25");
        await CheckAsync(staff, "admin-order-paid");

        await OpenAsync(staff, "Admin/orders");
        await Expect(staff.Page.Locator(".admin-list")).ToContainTextAsync("€25");
        await CheckAsync(staff, "admin-orders", _listFindings);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Row(SitePage page, string product)
        => page.Page.Locator("tbody tr").Filter(new LocatorFilterOptions { HasText = product });

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task SubmitAsync(SitePage page, string button)
    {
        await page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = button, Exact = true }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // Picks a product, and waits until the picker's searches are over: it may ask again after it showed the product, and a form
    // sent meanwhile would cut that request off, which the page's checks report as a failed one.
    private static async Task AddProductAsync(SitePage page, string product)
    {
        var searches = 0;

        void Began(object sender, IRequest request) => Interlocked.Add(ref searches, IsSearch(request) ? 1 : 0);
        void Ended(object sender, IRequest request) => Interlocked.Add(ref searches, IsSearch(request) ? -1 : 0);

        page.Page.Request += Began;
        page.Page.RequestFinished += Ended;
        page.Page.RequestFailed += Ended;

        try
        {
            await page.Page.Locator("button.dropdown-toggle").Filter(new LocatorFilterOptions { HasText = "products" }).Or(page.Page.Locator(".bootstrap-select button.dropdown-toggle")).First.ClickAsync();
            await page.Page.Locator(".dropdown-menu.show input[type=search]").First.FillAsync(product);
            await page.Page.Locator(".dropdown-menu.show [role=option]").Filter(new LocatorFilterOptions { HasText = product }).First.ClickAsync();
            await page.Page.Keyboard.PressAsync("Escape");

            do
            {
                await page.Page.WaitForTimeoutAsync(500);
            }
            while (Volatile.Read(ref searches) > 0);
        }
        finally
        {
            page.Page.Request -= Began;
            page.Page.RequestFinished -= Ended;
            page.Page.RequestFailed -= Ended;
        }
    }

    private static bool IsSearch(IRequest request)
        => request.Url.Contains("/coupon-products/search", StringComparison.Ordinal);

    private static async Task PayAsync(SitePage page)
    {
        await page.Page.Locator("input[name='Contact.Name']").FillAsync("Pat Lee");
        await SubmitAsync(page, "Continue");
        await page.Page.WaitForURLAsync("**/Shipping");

        // The states are listed once the fields are laid out for the country, which takes the focus from the one being typed in.
        await page.Page.Locator("select[name='Shipping.Address.Country']").SelectOptionAsync("US");
        await page.Page.Locator("select[name='Shipping.Address.Region']").SelectOptionAsync("IL");
        await page.Page.Locator("input[name='Shipping.Address.Name']").FillAsync("Pat Lee");
        await page.Page.Locator("input[name='Shipping.Address.AddressLine1']").FillAsync("1 Main St");
        await page.Page.Locator("input[name='Shipping.Address.City']").FillAsync("Springfield");
        await page.Page.Locator("input[name='Shipping.Address.PostalCode']").FillAsync("62701");
        await SubmitAsync(page, "Continue");
        await page.Page.WaitForURLAsync("**/Payment");

        await page.Page.Locator("label[for='payment-method-test']").ClickAsync();
        await SubmitAsync(page, "Pay now");
        await page.Page.WaitForURLAsync("**/Checkout/Confirmation/**");
    }

    private static async Task CheckAsync(SitePage page, string name, params string[] upstreamFindings)
    {
        await Expect(page.Page.Locator("body")).Not.ToContainTextAsync(UnknownCurrency);

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private async Task SeedAsync(TestTenant tenant)
    {
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            await OrchardTestHost.CreateUserAsync(services, CustomerName);

            var contentManager = services.GetRequiredService<IContentManager>();

            foreach (var (name, price, currency) in new[] { (ProductName, 20m, "EUR"), (OtherProductName, 12.5m, "USD") })
            {
                var product = await contentManager.NewAsync("Product");

                product.DisplayText = name;
                product.Alter<ProductPart>(part =>
                {
                    part.Price = price;
                    part.Currency = currency;
                });

                await contentManager.CreateAsync(product, VersionOptions.Published);
            }
        });

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "AdminOrderCurrencyJourney",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "ShippingZones",
                ["Zones"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "Everywhere",
                    ["RestOfWorld"] = true,
                    ["Methods"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "Standard shipping",
                        ["ProviderName"] = "Flat",
                        ["Enabled"] = true,
                        ["Currency"] = "EUR",
                        ["Properties"] = new JsonObject
                        {
                            ["FlatRateSettings"] = new JsonObject
                            {
                                ["Amount"] = 5,
                            },
                        },
                    }),
                }),
            }),
        });
    }
}
