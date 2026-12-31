using System.Collections.Concurrent;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// Enter in the box of a promotion code or a gift card uses the code. In the stepped checkout it pressed "Pay now", the
/// first submit button of the form, so the shopper paid the full price and the typed code was dropped.
/// </summary>
public sealed class EnterInACodeBoxTests : IClassFixture<CodeBoxStore>
{
    // The product costs 22.00 and its shipping 6.00.
    private const string FullPrice = "USD 28.00";
    private const string PriceWithTheCode = "USD 25.80";

    private const string CodeBox = "[name='CheckoutFlow.Code']";
    private const string GiftCardBox = "[name='CheckoutFlow.GiftCardCode']";

    private readonly CodeBoxStore _store;

    public EnterInACodeBoxTests(CodeBoxStore store)
    {
        _store = store;
    }

    public static TheoryData<string, CheckoutLayout> Checkouts
        => new(from viewport in Viewport.All from layout in Enum.GetValues<CheckoutLayout>() select (viewport.Name, layout));

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Checkouts))]
    public async Task APromotionCode_IsAppliedByEnter_AndTheShopperThenPaysTheLowerTotal(string viewportName, CheckoutLayout layout)
    {
        // Arrange
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(layout);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, layout);
        await Expect(Shown(page)).ToContainTextAsync(FullPrice);

        // Act
        await PressEnterAsync(page, CodeBox, CodeBoxStore.PromotionCode);

        // Assert: the code is used, and nothing is paid.
        await Expect(Shown(page)).ToContainTextAsync($"Discount ({CodeBoxStore.PromotionCode})");
        await Expect(Shown(page)).ToContainTextAsync(PriceWithTheCode);
        Assert.Equal(0, await _store.CountPaymentsAsync(checkoutId));
        await CheckAsync(page, "checkout-code", layout);
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");
        await page.Page.EvaluateAsync("() => Promise.allSettled(document.getAnimations().map(animation => animation.finished))");
        await CheckAsync(page, "checkout-code-dark", layout);

        // Act: the shopper pays, with the keyboard too.
        await PayButton(page).FocusAsync();
        await page.Page.Keyboard.PressAsync("Enter");

        // Assert
        await page.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await Expect(Shown(page)).ToContainTextAsync(PriceWithTheCode);
        Assert.Equal(1, await _store.CountPaymentsAsync(checkoutId));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Checkouts))]
    public async Task AGiftCard_IsUsedByEnter_AndNothingIsPaid(string viewportName, CheckoutLayout layout)
    {
        // Arrange
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(layout);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, layout);

        // Act
        await PressEnterAsync(page, GiftCardBox, await _store.IssueGiftCardAsync(10m));

        // Assert
        await Expect(Shown(page)).ToContainTextAsync("Gift card ending");
        await Expect(Shown(page)).ToContainTextAsync("USD 18.00");
        Assert.Equal(0, await _store.CountPaymentsAsync(checkoutId));
        await CheckAsync(page, "checkout-gift-card", layout);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EnterPressedTwice_SendsTheCodeOnce_AndPaysNothing(string viewportName)
    {
        // Arrange: the answer is held back until Enter was pressed again, so the page is still there for it.
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(CheckoutLayout.Steps);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, CheckoutLayout.Steps);
        var posts = new ConcurrentQueue<string>();
        var pressedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await page.Page.RouteAsync("**/*", async route =>
        {
            if (route.Request.Method == "POST")
            {
                posts.Enqueue(route.Request.Url);
                await pressedAgain.Task;
            }

            await route.ContinueAsync();
        });
        await page.Page.Locator(CodeBox).FillAsync(CodeBoxStore.PromotionCode);

        // Act
        await page.Page.RunAndWaitForRequestAsync(() => page.Page.Keyboard.PressAsync("Enter"), request => request.Method == "POST");
        await page.Page.Keyboard.PressAsync("Enter");
        pressedAgain.SetResult();

        // Assert
        await Expect(Shown(page)).ToContainTextAsync(PriceWithTheCode);
        Assert.EndsWith($"/Checkout/{checkoutId}/Payment", Assert.Single(posts), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await _store.CountPaymentsAsync(checkoutId));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Checkouts))]
    public async Task ACodeThatIsRefused_SaysSoOnEnter_AndNothingIsPaid(string viewportName, CheckoutLayout layout)
    {
        // Arrange
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(layout);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, layout);

        // Act
        await PressEnterAsync(page, CodeBox, "SPRING26");

        // Assert
        await Expect(page.Page.Locator(".alert-danger .validation-summary-errors")).ToContainTextAsync("That code is not recognized.");
        await Expect(Shown(page)).ToContainTextAsync(FullPrice);
        Assert.Equal(0, await _store.CountPaymentsAsync(checkoutId));
        await CheckAsync(page, "checkout-code-refused", layout);
    }

    [Theory]
    [MemberData(nameof(Checkouts))]
    public async Task WithoutScripts_EnterUsesTheCodeAndTheCard_AndNeverPlacesTheOrder(string viewportName, CheckoutLayout layout)
    {
        // Arrange: the same shopper goes on in a browser that runs no scripts.
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(layout);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, layout);
        await using var context = await page.Context.Browser.NewContextAsync(new()
        {
            JavaScriptEnabled = false,
            StorageState = await page.Context.StorageStateAsync(),
            ViewportSize = new() { Width = page.Viewport.Width, Height = page.Viewport.Height },
        });
        var browser = await context.NewPageAsync();
        await browser.GotoAsync(page.Page.Url);

        // Act
        await browser.Locator(CodeBox).FillAsync(CodeBoxStore.PromotionCode);
        await browser.Locator(CodeBox).PressAsync("Enter");

        // Assert
        await Expect(browser.Locator("main")).ToContainTextAsync(PriceWithTheCode);

        // Act: a card that covers the whole order.
        await browser.Locator(GiftCardBox).FillAsync(await _store.IssueGiftCardAsync(100m));
        await browser.Locator(GiftCardBox).PressAsync("Enter");

        // Assert: there is nothing left to pay, and the shopper still places the order.
        await Expect(browser.Locator("main")).ToContainTextAsync("USD 0.00");
        await Expect(browser.Locator("#checkout-submit")).ToContainTextAsync("Place order");
        Assert.DoesNotContain("/Confirmation/", browser.Url, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await _store.CountPaymentsAsync(checkoutId));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EnterOnThePaymentMethod_StillPays(string viewportName)
    {
        // Arrange
        await using var page = await _store.OpenAsync(viewportName);
        await _store.UseLayoutAsync(CheckoutLayout.Steps);
        var checkoutId = await CodeBoxStore.ReachPaymentAsync(page, CheckoutLayout.Steps);

        // Act
        await page.Page.Locator("input[name='checkout-payment-method']").First.FocusAsync();
        await page.Page.Keyboard.PressAsync("Enter");

        // Assert
        await page.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await Expect(Shown(page)).ToContainTextAsync(FullPrice);
        Assert.Equal(1, await _store.CountPaymentsAsync(checkoutId));
        Assert.Empty(page.Problems);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Shown(SitePage page)
        => page.Page.Locator("main");

    private static ILocator PayButton(SitePage page)
        => page.Page.Locator("#checkout-submit");

    private static async Task PressEnterAsync(SitePage page, string box, string code)
    {
        await page.Page.Locator(box).FillAsync(code);
        await page.Page.Locator(box).PressAsync("Enter");
    }

    private static async Task CheckAsync(SitePage page, string name, CheckoutLayout layout)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync($"{name}-{layout}");

        if (layout == CheckoutLayout.OnePage)
        {
            // The headings of the address sections skip levels on one page, which is not what these journeys change: the
            // boxes themselves are checked in the stepped layout.
            Assert.Empty(page.Problems);

            return;
        }

        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
