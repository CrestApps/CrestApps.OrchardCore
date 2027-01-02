using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// Issue 1853: a store that takes real cards also has Stripe's test keys. Customers see and can use only the real card
/// payment; staff see the test one too, marked as a test, and pay with it against the test account.
/// </summary>
public sealed class TestPaymentsBesideLiveOnesJourneyTests
{
    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";
    private const string ProductPath = "shop/contoso-pocket-tee";
    private const string Customer = "avery";

    private readonly SiteFixture _site;

    public TestPaymentsBesideLiveOnesJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task CustomersPayWithRealCards_WhileStaffPayWithTestCards(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up a store of its own in the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);
        var store = await CreateStoreAsync();

        // Act 1: a signed-in customer reaches the payment step.
        await using var customer = await _site.OpenAsync(store.BaseAddress, viewport);
        await JourneyStripe.RouteScriptAsync(customer.Context);
        await customer.SignInAsync(Customer, TestSiteLogin.Password);
        var customerCheckout = await ReachPaymentAsync(customer);

        // Assert 1: only the real card payment is there.
        await Expect(Method(customer, StripeConstants.ProcessorKey)).ToHaveCountAsync(1);
        await Expect(Method(customer, StripeConstants.TestProcessorKey)).ToHaveCountAsync(0);
        await Expect(customer.Page.Locator("main")).Not.ToContainTextAsync("Test card");
        await CheckAsync(customer, "checkout-live-payment-customer");

        // Act 2: they ask for the test one anyway.
        var refusal = await BeginAsync(customer, customerCheckout, StripeConstants.TestProcessorKey);

        // Assert 2
        Assert.StartsWith("400 ", refusal, StringComparison.Ordinal);
        Assert.Contains("The selected payment method is not available.", refusal, StringComparison.Ordinal);
        Assert.Empty(await GetPaymentsAsync(store, customerCheckout));
        customer.ClearProblems();

        // Act 3: staff reach the same step.
        await using var staff = await _site.OpenAsync(store.BaseAddress, viewport);
        await JourneyStripe.RouteScriptAsync(staff.Context);
        await staff.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        var staffCheckout = await ReachPaymentAsync(staff);

        // Assert 3: both are there, the test one is marked, and the real one stays chosen.
        await Expect(Method(staff, StripeConstants.ProcessorKey)).ToBeCheckedAsync();
        await Expect(staff.Page.Locator($"label[for='{await Method(staff, StripeConstants.TestProcessorKey).GetAttributeAsync("id")}'] .badge")).ToHaveTextAsync("Test");

        // Act 4: they choose it with the keyboard and pay.
        await Method(staff, StripeConstants.ProcessorKey).FocusAsync();

        for (var i = 0; i < 5 && !await Method(staff, StripeConstants.TestProcessorKey).IsCheckedAsync(); i++)
        {
            await staff.Page.Keyboard.PressAsync("ArrowDown");
        }

        await Expect(Method(staff, StripeConstants.TestProcessorKey)).ToBeCheckedAsync();
        await Expect(staff.Page.GetByText("This is a test payment.")).ToBeVisibleAsync();
        await CheckAsync(staff, "checkout-test-payment-staff");
        await staff.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });

        // Colors fade from light to dark, and contrast halfway means nothing.
        await staff.Page.WaitForFunctionAsync("() => matchMedia('(prefers-color-scheme: dark)').matches && document.getAnimations().every(animation => animation.playState !== 'running')");
        await CheckAsync(staff, "checkout-test-payment-staff-dark");
        await staff.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await staff.Page.Locator("#stripetest-checkout-name").FillAsync("Store Staff");
        await staff.Page.Locator("#checkout-submit").ClickAsync();
        await staff.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await staff.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(staff, "checkout-test-payment-confirmation");

        // Assert 4: the payment keeps the provider and the mode, and only the test account was asked.
        var payment = Assert.Single(await GetPaymentsAsync(store, staffCheckout));

        Assert.Equal(StripeConstants.TestProcessorKey, payment.ProviderKey);
        Assert.Equal(GatewayMode.Testing, payment.GatewayMode);
        Assert.Equal(PaymentAttemptState.Succeeded, payment.State);
        Assert.Equal("sk_test_journey", JourneyStripe.Keys[payment.ProviderReference]);

        // Act 5: the customer pays with the real one.
        await customer.Page.Locator("#stripe-checkout-name").FillAsync("Avery Buyer");
        await customer.Page.Locator("#checkout-submit").ClickAsync();
        await customer.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));

        // Assert 5
        var realPayment = Assert.Single(await GetPaymentsAsync(store, customerCheckout));

        Assert.Equal(StripeConstants.ProcessorKey, realPayment.ProviderKey);
        Assert.Equal(GatewayMode.Live, realPayment.GatewayMode);
        Assert.Equal("sk_live_journey", JourneyStripe.Keys[realPayment.ProviderReference]);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Method(SitePage page, string providerKey)
        => page.Page.Locator($"input[name='checkout-payment-method'][value='{providerKey}']");

    private static Task<string> BeginAsync(SitePage page, string checkoutId, string providerKey)
        => page.Page.EvaluateAsync<string>(
            """
            async ([id, providerKey]) => {
                const response = await fetch(location.pathname.split('/Checkout/')[0] + `/checkout/${id}/payment/begin`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ providerKey })
                });

                return `${response.status} ${await response.text()}`;
            }
            """,
            new[] { checkoutId, providerKey });

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private static async Task<string> ReachPaymentAsync(SitePage page)
    {
        var browser = page.Page;

        await page.GotoAsync(ProductPath);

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

    private Task<IReadOnlyCollection<PaymentAttempt>> GetPaymentsAsync(TestTenant store, string checkoutId)
        => _site.Host.InTenantAsync<IReadOnlyCollection<PaymentAttempt>>(store.Name, async services =>
            [.. await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkoutId)]);

    // The sample products in a store that takes real cards and has the test keys too.
    private async Task<TestTenant> CreateStoreAsync()
    {
        var store = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", StripeConstants.Feature.ModuleId, SiteTheme);

        await _site.Host.ConfigureTenantAsync(
            store.Name,
            ("CrestApps_Stripe:IsLive", "true"),
            ("CrestApps_Stripe:Live:PublishableKey", "pk_live_journey"),
            ("CrestApps_Stripe:Live:SecretKey", "sk_live_journey"),
            ("CrestApps_Stripe:Test:PublishableKey", "pk_test_journey"),
            ("CrestApps_Stripe:Test:SecretKey", "sk_test_journey"));
        await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
        await _site.Host.RunRecipeAsync(store.Name, new JsonObject
        {
            ["name"] = "TestPaymentsJourney",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Themes",
                ["Site"] = SiteTheme,
            }),
        });
        await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.CreateUserAsync(services, Customer));

        return store;
    }
}
