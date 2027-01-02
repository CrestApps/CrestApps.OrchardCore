using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// Walks a customer of <see cref="CheckoutLimitStore"/> to a limit, and checks the page that says they reached it.
/// </summary>
internal static class RefusedPage
{
    /// <summary>
    /// Presses a button that posts a form, and waits for the page that answers it.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="button">The button.</param>
    /// <returns>The answer to the post.</returns>
    public static async Task<IResponse> PostAsync(SitePage page, ILocator button)
    {
        var answer = await page.Page.RunAndWaitForResponseAsync(() => button.ClickAsync(), response => response.Request.Method == "POST");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return answer;
    }

    /// <summary>
    /// Finds a button of the page by its text.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="name">The button's text.</param>
    public static ILocator Button(SitePage page, string name)
        => page.Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    /// <summary>
    /// Starts the one checkout an hour the customer has.
    /// </summary>
    /// <param name="page">The page.</param>
    public static async Task StartTheOnlyCheckoutAsync(SitePage page)
    {
        await page.GotoAsync(CheckoutLimitStore.PlanPath);
        await PostAsync(page, Button(page, "Continue to checkout"));
        await Assertions.Expect(page.Page.Locator("#checkout-submit")).ToBeVisibleAsync();
    }

    /// <summary>
    /// Checks that a refused request answered with a page of the site that says so and when to try again, in light and in
    /// dark mode, and that the refusal is the page's only problem.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="answer">The answer to the refused request.</param>
    /// <param name="message">How the message starts, before when to try again.</param>
    /// <param name="name">The name of the screenshots.</param>
    public static async Task CheckAsync(SitePage page, IResponse answer, string message, string name)
    {
        Assert.Equal(429, answer.Status);
        Assert.True(await answer.HeaderValueAsync("retry-after") is { } seconds && int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture) is > 0 and <= 3600);
        Assert.StartsWith("text/html", await answer.HeaderValueAsync("content-type"), StringComparison.Ordinal);

        var alert = page.Page.Locator("[role=alert]").Filter(new() { HasText = message });
        await Assertions.Expect(alert).ToHaveCountAsync(1);
        await Assertions.Expect(alert).ToContainTextAsync(new System.Text.RegularExpressions.Regex("Try again in (1 minute|\\d+ minutes)\\."));

        Assert.True(page.Problems is [var problem] && problem == $"response: {answer.Request.Method} {answer.Url}: 429", string.Join(Environment.NewLine, page.Problems));
        page.ClearProblems();
        await CheckInBothColorsAsync(page, name);
    }

    /// <summary>
    /// Checks a page's accessibility and layout, and takes its picture, in light and in dark mode.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="name">The name of the screenshots.</param>
    public static async Task CheckInBothColorsAsync(SitePage page, string name)
    {
        await CheckAsync(page, name);

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");
        await CheckAsync(page, name + "-dark");

        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "light");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        // Colors change over a moment, as on a button its script enables again; they are read once that ended.
        await page.Page.WaitForFunctionAsync("() => document.getAnimations().every(animation => animation.playState !== 'running')");

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}
