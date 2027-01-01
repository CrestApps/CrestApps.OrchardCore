using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PayLater;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// Issue 1798, items 1 and 8: a guest whose payment was declined keeps the checkout, whoever asks about it before the next
/// payment, and one whose payment method the store turned off is told so instead of to wait for a payment nothing finishes.
/// </summary>
public sealed class OpenCheckoutAfterPaymentProblemJourneyTests
{
    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";

    // Two products of the sample store. With 6.00 shipping, the test provider declines a total that ends in .02 and leaves
    // one that ends in .05 pending.
    private const string DeclinedProductId = "4sm00g7339vy25z47w5yks5cye";
    private const string PendingProductId = "4rmmtdqd6c7wakegn68pf30jhg";
    private const string DeclinedProductPath = "shop/contoso-pocket-tee";
    private const string PendingProductPath = "shop/northwind-everyday-crew-tee";

    private const string Unavailable = "was started with a payment method that isn't available right now";

    private static readonly string[] _features =
    [
        "OrchardCore.Recipes",
        CheckoutConstants.Features.TestProvider,
        PayLaterConstants.Features.Area,
        SiteTheme,
    ];

    private readonly SiteFixture _site;

    public OpenCheckoutAfterPaymentProblemJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ADeclinedPayment_FollowedByAStatusCheck_LeavesTheCheckoutOpen_AndTheBuyerPaysAnotherWay(string viewportName)
    {
        // Arrange
        var (page, store) = await OpenStoreAsync(viewportName);
        await using var _ = page;
        var checkoutId = await ReachPaymentAsync(page, DeclinedProductPath);

        // Act 1: the card is declined, and the page answers 400 to say so.
        await ChooseAsync(page, "test");
        await page.Page.RunAndWaitForResponseAsync(() => PayButton(page).ClickAsync(), response => response.Url.Contains("/payment/begin", StringComparison.Ordinal));
        await Expect(Error(page)).ToContainTextAsync("The payment was declined.");
        page.ClearProblems();
        await CheckAsync(page, "checkout-payment-declined");

        // Act 2: something asks how the payment stands before the buyer pays again, such as another tab or an app.
        var status = await page.Page.EvaluateAsync<string>(
            "async id => (await fetch(location.pathname.split('/Checkout/')[0] + `/checkout/${id}/payment/status`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' })).text()",
            checkoutId);

        // Assert: the checkout is still the buyer's.
        Assert.Contains("\"Blocked\"", status, StringComparison.Ordinal);
        await page.GotoAsync($"Checkout/{checkoutId}/Payment");
        await Expect(PayButton(page)).ToBeVisibleAsync();
        await CheckAsync(page, "checkout-open-after-status-check");

        // Act 3: the buyer pays another way, with the keyboard.
        await page.Page.Locator("input[name='checkout-payment-method']:checked").FocusAsync();
        await page.Page.Keyboard.PressAsync("ArrowDown");
        await Expect(page.Page.Locator("input[name='checkout-payment-method']:checked")).ToHaveValueAsync("cash-on-delivery");
        await PayButton(page).FocusAsync();
        await page.Page.Keyboard.PressAsync("Enter");

        // Assert
        await page.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(page, "checkout-confirmation-after-decline");
        Assert.NotNull(store);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APaymentEndedWhileThePageWaits_ShowsThePaymentStepAgain_WithTheReason(string viewportName)
    {
        // Arrange
        var (page, store) = await OpenStoreAsync(viewportName);
        await using var _ = page;
        var checkoutId = await ReachPaymentAsync(page, PendingProductPath);
        await ChooseAsync(page, "test");

        // Act: the page waits for the payment, which the card-testing protection ends meanwhile, as it does after too many
        // declined cards.
        await page.Page.RunAndWaitForResponseAsync(() => PayButton(page).ClickAsync(), response => response.Url.Contains("/payment/status", StringComparison.Ordinal));
        await _site.Host.InTenantAsync(store.Name, async services =>
        {
            var attempts = services.GetRequiredService<IPaymentAttemptStore>();
            var attempt = (await attempts.GetBySessionAsync(checkoutId)).Single();
            attempt.State = PaymentAttemptState.Failed;
            await attempts.UpdateAsync(attempt);
        });

        // Assert
        await Expect(Error(page)).ToContainTextAsync("The payment was declined. Please try again or choose another payment method.", new() { Timeout = 20_000 });
        await Expect(PayButton(page)).ToBeEnabledAsync();
        await CheckAsync(page, "checkout-payment-ended-while-waiting");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACheckoutWhosePaymentMethodWasTurnedOff_SaysSo(string viewportName)
    {
        // Arrange: a payment is open when the store turns its method off.
        var (page, store) = await OpenStoreAsync(viewportName);
        await using var _ = page;
        var checkoutId = await ReachPaymentAsync(page, PendingProductPath);
        await ChooseAsync(page, "test");
        await page.Page.RunAndWaitForResponseAsync(() => PayButton(page).ClickAsync(), response => response.Url.Contains("/payment/status", StringComparison.Ordinal));
        await TurnTestPaymentsOffAsync(store);
        page.ClearProblems();

        // Act 1: the buyer applies a code.
        await page.GotoAsync($"Checkout/{checkoutId}/Payment");
        await page.Page.Locator("[name='CheckoutFlow.Code']").FillAsync("WELCOME10");
        await page.Page.Locator("button[value='apply-coupon']").ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert 1
        await Expect(page.Page.Locator("body")).ToContainTextAsync(Unavailable);
        await Expect(page.Page.Locator("body")).Not.ToContainTextAsync("Wait for it to finish");
        await CheckAsync(page, "checkout-edit-while-method-is-off");

        // Act 2: the buyer pays another way.
        await page.Page.RunAndWaitForResponseAsync(() => PayButton(page).ClickAsync(), response => response.Url.Contains("/payment/begin", StringComparison.Ordinal));

        // Assert 2
        await Expect(Error(page)).ToContainTextAsync(Unavailable);
        page.ClearProblems();
        await CheckAsync(page, "checkout-pay-while-method-is-off");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator PayButton(SitePage page)
        => page.Page.Locator("#checkout-submit");

    private static ILocator Error(SitePage page)
        => page.Page.Locator("#checkout-payment-error");

    private static Task ChooseAsync(SitePage page, string method)
        => page.Page.Locator($"input[name='checkout-payment-method'][value='{method}']").CheckAsync(new() { Force = true });

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    // Buys one product as a guest, up to the payment step, and returns the checkout's id.
    private static async Task<string> ReachPaymentAsync(SitePage page, string productPath)
    {
        var browser = page.Page;

        await page.GotoAsync(productPath);

        // The page shows the small cart again after it added the product, and leaving before that would cut it off.
        await browser.RunAndWaitForRequestFinishedAsync(
            () => browser.GetByRole(AriaRole.Button, new() { Name = "Add to cart" }).First.ClickAsync(),
            new() { Predicate = request => request.Url.Contains("/cart/mini", StringComparison.Ordinal) });
        await page.GotoAsync("cart");
        await browser.Locator("main").GetByRole(AriaRole.Button, new() { Name = "Checkout" }).ClickAsync();
        await browser.WaitForURLAsync(url => url.EndsWith("/Contact", StringComparison.OrdinalIgnoreCase));
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // The country lays the address out again, with its own regions, so it is chosen first and the region waited for.
        await browser.Locator("[name='Contact.BillingAddress.Country']").SelectOptionAsync("US");
        await browser.Locator("select[name='Contact.BillingAddress.Region']").SelectOptionAsync("WA");
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.Locator("[name='Contact.Name']").FillAsync("Avery Buyer");
        await browser.Locator("[name='Contact.Email']").FillAsync("avery.buyer@example.test");
        await browser.Locator("[name='Contact.BillingAddress.AddressLine1']").FillAsync("1200 Pine Street");
        await browser.Locator("[name='Contact.BillingAddress.City']").FillAsync("Seattle");
        await browser.Locator("[name='Contact.BillingAddress.PostalCode']").FillAsync("98101");
        await ContinueAsync(browser, "/Shipping");

        // The rates follow the address, so the step may still be asking for them when it is shown.
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.Locator("main input[type='radio']").First.CheckAsync();
        await ContinueAsync(browser, "/Payment");
        await browser.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return new Uri(browser.Url).Segments[^2].Trim('/');
    }

    private static async Task ContinueAsync(IPage browser, string nextStep)
    {
        await browser.Locator("main form button[type='submit']").Filter(new() { HasText = "Continue" }).Last.ClickAsync();
        await browser.WaitForURLAsync(url => url.EndsWith(nextStep, StringComparison.OrdinalIgnoreCase));
    }

    // A store of this test only, because it turns a payment method off: the sample products, two with a total the test
    // provider declines or leaves pending, and cash on delivery beside it.
    private async Task<(SitePage Page, TestTenant Store)> OpenStoreAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up a store of its own in the hosted site.");
        }

        var store = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);

        await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
        await _site.Host.RunRecipeAsync(store.Name, new JsonObject
        {
            ["name"] = "OpenCheckoutJourney",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = SiteTheme,
                },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["CashOnDeliverySettings"] = new JsonObject { ["Enabled"] = true },
                }),
        });
        await _site.Host.InTenantAsync(store.Name, async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();

            foreach (var (id, price) in new[] { (DeclinedProductId, 22.02m), (PendingProductId, 18.05m) })
            {
                var product = await contents.GetAsync(id, VersionOptions.DraftRequired);
                product.Alter<ProductPart>(part => part.Price = price);
                await contents.PublishAsync(product);
            }
        });

        return (await _site.OpenAsync(store.BaseAddress, Viewport.Named(viewportName)), store);
    }

    private Task TurnTestPaymentsOffAsync(TestTenant store)
        => _site.Host.InTenantAsync(store.Name, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var testPayments = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == CheckoutConstants.Features.TestProvider);

            await features.DisableFeaturesAsync(testPayments, force: true);
        });
}
