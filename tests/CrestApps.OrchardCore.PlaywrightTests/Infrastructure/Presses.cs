using System.Collections.Concurrent;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Presses a button the way a hurried person does, and says what the browser sent.
/// </summary>
internal static class Presses
{
    /// <summary>
    /// Presses a button twice before the site has answered the first press.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="button">The button, whose post the site answers with a redirect.</param>
    /// <param name="farApart">Whether the second press comes long after the first, on a site that takes long to answer. The page's timers of a second or more run at once, so the test doesn't wait for them.</param>
    /// <returns>The address of each post the browser sent.</returns>
    public static async Task<IReadOnlyList<string>> TwiceAsync(SitePage page, ILocator button, bool farApart = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(button);

        var posts = new ConcurrentQueue<string>();
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pressedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The post is held back until the second press, so the page is still there for it however fast the site is.
        async Task HoldAsync(IRoute route)
        {
            if (route.Request.Method == "POST")
            {
                posts.Enqueue(route.Request.Url);
                sent.TrySetResult();
                await pressedAgain.Task;
            }

            await route.ContinueAsync();
        }

        await button.ScrollIntoViewIfNeededAsync();
        var box = await button.BoundingBoxAsync();
        var (x, y) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));

        if (farApart)
        {
            await page.Page.EvaluateAsync("() => { const later = window.setTimeout; window.setTimeout = (run, delay, ...rest) => later(run, delay >= 1000 ? 0 : delay, ...rest); }");
        }

        await page.Page.RouteAsync("**/*", HoldAsync);

        try
        {
            var answered = page.Page.WaitForResponseAsync(response => response.Request.IsNavigationRequest && response.Request.RedirectedFrom is not null);

            await page.Page.Mouse.ClickAsync(x, y);
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            await page.Page.Mouse.ClickAsync(x, y);
            pressedAgain.SetResult();
            await answered;
            await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
        finally
        {
            pressedAgain.TrySetResult();
            await page.Page.UnrouteAsync("**/*", HoldAsync);
        }

        return [.. posts];
    }
}
