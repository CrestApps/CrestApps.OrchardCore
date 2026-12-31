using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// A store whose shoppers all come from one address, as they do behind a reverse proxy on its own machine whose forwarded
/// address no one applied (#1798): the browser reaches the site from its own machine. One guest who uses up a limit is
/// refused, and the next one still uses their code, their gift card, their account and their links.
/// </summary>
public sealed class SharedLimitsJourneyTests
{
    private const string TooManyCodes = "Too many codes were tried. Wait a few minutes, then try again.";
    private const string TooManyAttempts = "Too many attempts. Wait a few minutes, then try again.";

    private readonly SiteFixture _site;

    public SharedLimitsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task OneGuestTriesTooMuch_AndAnotherStillGetsTheirDiscountTheirGiftCardAndTheirAccount(string viewportName)
    {
        // Arrange
        var store = await GetStoreAsync();
        var viewport = Viewport.Named(viewportName);

        await using var guest = await _site.OpenAsync(store.BaseAddress, viewport);
        await using var other = await _site.OpenAsync(store.BaseAddress, viewport);
        await GoToPaymentAsync(guest, "ana");
        await GoToPaymentAsync(other, "ben");

        // Act 1: a guest tries discount codes and gift card codes until each is refused.
        for (var i = 0; i < 10; i++)
        {
            await ApplyAsync(guest, "#CheckoutFlow_Code", "GUESS" + i);
            await Expect(Card(guest, "#CheckoutFlow_Code")).ToContainTextAsync("That code is not recognized.");
        }

        await ApplyAsync(guest, "#CheckoutFlow_Code", SharedLimitsStore.CouponCode);
        await Expect(Card(guest, "#CheckoutFlow_Code")).ToContainTextAsync(TooManyCodes);
        await CheckInBothColorsAsync(guest, "shared-limits-code-refused");

        for (var i = 0; i < 5; i++)
        {
            await ApplyAsync(guest, "#CheckoutFlow_GiftCardCode", "AAAA-BBBB-CCCC-000" + i);
            await Expect(Card(guest, "#CheckoutFlow_GiftCardCode")).ToContainTextAsync("That gift card code is not recognized.");
        }

        await ApplyAsync(guest, "#CheckoutFlow_GiftCardCode", await store.CreateGiftCardAsync(10m));
        await Expect(Card(guest, "#CheckoutFlow_GiftCardCode")).ToContainTextAsync(TooManyCodes);
        await CheckInBothColorsAsync(guest, "shared-limits-gift-card-refused");

        // Assert 1: the other guest's code and gift card are taken.
        await ApplyAsync(other, "#CheckoutFlow_Code", SharedLimitsStore.CouponCode);
        await Expect(other.Page.GetByRole(AriaRole.Button, new() { Name = "Remove the code " + SharedLimitsStore.CouponCode })).ToBeVisibleAsync();
        await ApplyAsync(other, "#CheckoutFlow_GiftCardCode", await store.CreateGiftCardAsync(10m));
        await Expect(other.Page.GetByRole(AriaRole.Button, new() { NameString = "Remove the gift card ending" })).ToBeVisibleAsync();
        await CheckInBothColorsAsync(other, "shared-limits-other-guest-payment");

        // Act 2: both pay, and the first guest asks for an account until that is refused.
        await PayAsync(guest);
        await PayAsync(other);

        for (var i = 0; i < 5; i++)
        {
            await CreateAccountAsync(guest);
            await Expect(Notice(guest)).ToContainTextAsync("Open it to choose your password");
        }

        await CreateAccountAsync(guest);
        await Expect(Notice(guest)).ToContainTextAsync(TooManyAttempts);
        await CheckInBothColorsAsync(guest, "shared-limits-account-refused");

        // Assert 2: the other guest's account is made.
        await CreateAccountAsync(other);
        await Expect(Notice(other)).ToContainTextAsync("Open it to choose your password");
        await CheckInBothColorsAsync(other, "shared-limits-other-guest-account");
    }

    /// <summary>
    /// The limits of Orchard Core's Rate Limits, which refuse a request before its page is made.
    /// </summary>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task OneGuestOpensAPayLinkAndJoinsAWaitlistOverAndOver_AndAnotherStillDoes(string viewportName)
    {
        // Arrange
        var store = await GetStoreAsync();
        var viewport = Viewport.Named(viewportName);

        await using var guest = await _site.OpenAsync(store.BaseAddress, viewport);
        await using var other = await _site.OpenAsync(store.BaseAddress, viewport);
        var payLink = await store.CreatePayLinkAsync("Workshop on 12 May");
        var otherPayLink = await store.CreatePayLinkAsync("Workshop on 13 May");

        // Act 1: as many times as one network may in a minute.
        for (var i = 0; i < 120; i++)
        {
            await guest.Context.APIRequest.GetAsync(payLink);
        }

        // Assert 1
        var answer = await other.GotoAsync(otherPayLink);

        Assert.Equal(200, answer.Status);
        await Expect(other.Page.Locator("main")).ToContainTextAsync("Workshop on 13 May");
        await CheckAsync(other, "shared-limits-other-guest-pay-link");

        // Act 2: as many times as one network may in ten minutes.
        for (var i = 0; i < 10; i++)
        {
            await JoinWaitlistAsync(guest, "ana");
        }

        // Assert 2
        await JoinWaitlistAsync(other, "ben");
        await CheckAsync(other, "shared-limits-other-guest-waitlist");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Card(SitePage page, string input)
        => page.Page.Locator(".card").Filter(new() { Has = page.Page.Locator(input) });

    private static ILocator Notice(SitePage page)
        => page.Page.Locator(".toast");

    private async Task<SharedLimitsStore> GetStoreAsync()
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up its store on the hosted site.");
        }

        return await SharedLimitsStore.GetAsync(_site.Host);
    }

    // Puts a product in the cart and fills in the checkout up to its Payment step, as somebody of their own.
    private static async Task GoToPaymentAsync(SitePage page, string name)
    {
        await page.GotoAsync(SharedLimitsStore.ProductPath);

        // The page's script adds the product and then loads the mini cart. Leaving before that ends cancels the request.
        await page.Page.RunAndWaitForRequestFinishedAsync(
            () => page.Page.Locator("form.product-add-to-cart button[type=submit]").First.ClickAsync(),
            new() { Predicate = request => request.Url.EndsWith("/cart/mini", StringComparison.Ordinal) });
        await page.GotoAsync("cart");
        await PostAsync(page, page.Page.GetByRole(AriaRole.Button, new() { Name = "Checkout", Exact = true }));

        await page.Page.Locator("#Contact_Name").FillAsync("Ana Reyes");
        await page.Page.Locator("#Contact_Email").FillAsync($"{name}-{Guid.NewGuid():N}@example.com");
        await FillAddressAsync(page, "Contact_BillingAddress");
        await ContinueAsync(page);

        await FillAddressAsync(page, await page.Page.Locator("[id$='_AddressLine1']").First.EvaluateAsync<string>("input => input.id.replace('_AddressLine1', '')"));

        // The ways to ship there are shown once the address is known.
        while (await page.Page.Locator("#CheckoutFlow_Code").CountAsync() == 0)
        {
            var rate = page.Page.Locator("input[type=radio][name$='RateId']").First;

            if (await rate.CountAsync() > 0)
            {
                await rate.CheckAsync();
            }

            await ContinueAsync(page);
        }
    }

    private static async Task FillAddressAsync(SitePage page, string prefix)
    {
        await page.Page.Locator($"#{prefix}_Country").SelectOptionAsync("US");
        await page.Page.Locator($"#{prefix}_AddressLine1").FillAsync("500 Pine St");
        await page.Page.Locator($"#{prefix}_City").FillAsync("Seattle");
        await page.Page.Locator($"#{prefix}_Region").SelectOptionAsync("WA");
        await page.Page.Locator($"#{prefix}_PostalCode").FillAsync("98101");
    }

    // Presses a button that posts a form, and waits for the page that answers it.
    private static async Task PostAsync(SitePage page, ILocator button)
    {
        await page.Page.RunAndWaitForResponseAsync(() => button.ClickAsync(), response => response.Request.Method == "POST");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static Task ContinueAsync(SitePage page)
        => PostAsync(page, page.Page.Locator("#checkout-submit"));

    private static async Task ApplyAsync(SitePage page, string input, string code)
    {
        await page.Page.Locator(input).FillAsync(code);
        await PostAsync(page, Card(page, input).GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }));
    }

    private static async Task PayAsync(SitePage page)
    {
        await page.Page.Locator("#checkout-submit").ClickAsync();
        await Expect(page.Page.GetByRole(AriaRole.Button, new() { Name = "Create account" })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static Task CreateAccountAsync(SitePage page)
        => PostAsync(page, page.Page.GetByRole(AriaRole.Button, new() { Name = "Create account" }));

    private static async Task JoinWaitlistAsync(SitePage page, string name)
    {
        await page.GotoAsync(SharedLimitsStore.TourPath);

        var form = page.Page.Locator("form.booking-waitlist");
        await form.Locator("[name=name]").FillAsync("Ana Reyes");
        await form.Locator("[name=email]").FillAsync($"{name}-{Guid.NewGuid():N}@example.com");
        await form.GetByRole(AriaRole.Button, new() { Name = "Join the waitlist" }).ClickAsync();
        await Expect(form.Locator("[data-booking-waitlist-message]")).ToContainTextAsync("You're on the waitlist");
    }

    private static async Task CheckInBothColorsAsync(SitePage page, string name)
    {
        await CheckAsync(page, name);

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");

        // Colors change over a moment; they are read once that ended.
        await page.Page.WaitForFunctionAsync("() => document.getAnimations().every(animation => animation.playState !== 'running')");
        await CheckAsync(page, name + "-dark");

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "light");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}
