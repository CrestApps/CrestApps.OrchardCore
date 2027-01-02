using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// The sample store in the CrestApps Theme, paid with test payments, and a guest who takes a product to the payment step.
/// </summary>
public sealed class CodeBoxStore : IAsyncLifetime
{
    /// <summary>
    /// The sample store's promotion code: 10% off.
    /// </summary>
    public const string PromotionCode = "WELCOME10";

    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";
    private const string ProductPath = "shop/contoso-pocket-tee";

    private readonly SiteFixture _site;

    private TestTenant _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeBoxStore"/> class.
    /// </summary>
    /// <param name="site">The shared fixture, for its host and its browser.</param>
    public CodeBoxStore(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the address of the store, or <see langword="null"/> when the tests drive a running site.
    /// </summary>
    public Uri BaseAddress => _store?.BaseAddress;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.Host is null)
        {
            return;
        }

        _store = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", CheckoutConstants.Features.TestProvider, OrderConstants.Features.GiftCards, SiteTheme);

        await _site.Host.InTenantAsync(_store.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
        await _site.Host.RunRecipeAsync(_store.Name, new JsonObject
        {
            ["name"] = "CodeBoxStore",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Themes", ["Site"] = SiteTheme }),
        });
    }

    /// <summary>
    /// Sets how the store lays its checkout out.
    /// </summary>
    /// <param name="layout">The layout.</param>
    public Task UseLayoutAsync(CheckoutLayout layout)
        => _site.Host.RunRecipeAsync(_store.Name, new JsonObject
        {
            ["name"] = "CheckoutLayout",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                [nameof(CheckoutSettings)] = new JsonObject { [nameof(CheckoutSettings.Layout)] = layout.ToString() },
            }),
        });

    /// <summary>
    /// Issues a gift card.
    /// </summary>
    /// <param name="value">What is on it.</param>
    /// <returns>Its code.</returns>
    public Task<string> IssueGiftCardAsync(decimal value)
        => _site.Host.InTenantAsync(_store.Name, async services => (await services.GetRequiredService<GiftCardService>().IssueAsync(value, "USD", "journey")).Code);

    /// <summary>
    /// Counts the payments started for a checkout.
    /// </summary>
    /// <param name="checkoutId">The checkout.</param>
    /// <returns>How many.</returns>
    public Task<int> CountPaymentsAsync(string checkoutId)
        => _site.Host.InTenantAsync(_store.Name, async services => (await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkoutId)).Count());

    /// <summary>
    /// Opens the store as a guest. Skips the calling test when there is no browser or no hosted site.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(string viewportName)
    {
        if (_store is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a store on the hosted site.");
        }

        return await _site.OpenAsync(_store.BaseAddress, Viewport.Named(viewportName));
    }

    /// <summary>
    /// Takes a product to the payment step, or to the payment section of a checkout on one page.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="layout">How the store lays its checkout out.</param>
    /// <returns>The id of the checkout.</returns>
    public static async Task<string> ReachPaymentAsync(SitePage page, CheckoutLayout layout)
    {
        ArgumentNullException.ThrowIfNull(page);

        var browser = page.Page;

        await page.GotoAsync(ProductPath);

        // The page shows the small cart again after it added the product, and leaving before that would cut it off.
        await browser.RunAndWaitForRequestFinishedAsync(
            () => browser.GetByRole(AriaRole.Button, new() { Name = "Add to cart" }).First.ClickAsync(),
            new() { Predicate = request => request.Url.Contains("/cart/mini", StringComparison.Ordinal) });
        await page.GotoAsync("cart");
        await browser.Locator("main").GetByRole(AriaRole.Button, new() { Name = "Checkout" }).ClickAsync();
        await browser.WaitForURLAsync(url => url.Contains("/Checkout/", StringComparison.OrdinalIgnoreCase));
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // The country lays the address out again, with its own regions, so it is chosen first and the region waited for.
        await browser.Locator("[name='Contact.BillingAddress.Country']").SelectOptionAsync("US");
        await browser.Locator("select[name='Contact.BillingAddress.Region']").SelectOptionAsync("WA");
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.Locator("[name='Contact.Name']").FillAsync("Avery Buyer");

        // The promotion code works once for each buyer.
        await browser.Locator("[name='Contact.Email']").FillAsync($"avery.{Guid.NewGuid():n}@example.test");
        await browser.Locator("[name='Contact.BillingAddress.AddressLine1']").FillAsync("1200 Pine Street");
        await browser.Locator("[name='Contact.BillingAddress.City']").FillAsync("Seattle");
        await browser.Locator("[name='Contact.BillingAddress.PostalCode']").FillAsync("98101");

        if (layout == CheckoutLayout.OnePage)
        {
            // On one page the delivery address isn't filled in from the billing address of a step before.
            await browser.Locator("[name='Shipping.Address.Country']").SelectOptionAsync("US");
            await browser.Locator("select[name='Shipping.Address.Region']").SelectOptionAsync("WA");
            await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await browser.Locator("[name='Shipping.Address.Name']").FillAsync("Avery Buyer");
            await browser.Locator("[name='Shipping.Address.AddressLine1']").FillAsync("1200 Pine Street");
            await browser.Locator("[name='Shipping.Address.City']").FillAsync("Seattle");
            await browser.Locator("[name='Shipping.Address.PostalCode']").FillAsync("98101");
        }

        await ContinueAsync(browser);

        // The rates follow the address, so the step may still be asking for them when it is shown.
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.Locator("main input[type='radio']").First.CheckAsync();
        await ContinueAsync(browser);

        await browser.Locator("input[name='checkout-payment-method']").First.WaitForAsync(new() { State = WaitForSelectorState.Attached });

        return await browser.Locator("#checkout-form input[name='SessionId']").InputValueAsync();
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private static async Task ContinueAsync(IPage browser)
    {
        await browser.Locator("#checkout-submit").ClickAsync();
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }
}
