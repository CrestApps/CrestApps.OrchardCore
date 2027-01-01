using CrestApps.OrchardCore.Testing.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// The shared accessibility check reports what a visitor meets on the page: not what a closed <c>details</c> element
/// holds, but the same markup once it is open.
/// </summary>
public sealed class AccessibilityCheckerTests
{
    private const string Folded = """
        <!DOCTYPE html>
        <html lang="en"><head><title>Folded</title></head><body>
        <h1>Folded</h1>
        <details id="outer">
          <summary>More</summary>
          <label for="reason">Why</label><textarea id="reason"></textarea>
          <button type="button" style="width: 60px; height: 30px">Send</button>
          <textarea id="nameless"></textarea>
        </details>
        </body></html>
        """;

    private readonly SiteFixture _site;

    public AccessibilityCheckerTests(SiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task WhatAClosedDetailsElementHolds_IsCheckedOnceItIsOpen()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync(Folded);

        // Act
        var closed = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 0);
        await page.Page.Locator("summary").ClickAsync();
        var open = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 0);

        // Assert
        Assert.Empty(closed);
        Assert.Equal(["control-name: textarea#nameless: no label"], open);
    }

    /// <summary>
    /// A click outside an open dialog closes it, and the test that goes on in the dialog then fails now and then.
    /// </summary>
    [Fact]
    public async Task WithoutTabPresses_ThePageIsNotClicked()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync(Folded);
        await page.Page.EvaluateAsync("() => { window.clicks = 0; document.addEventListener('click', () => window.clicks++); }");

        // Act
        await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 0);

        // Assert
        Assert.Equal(0, await page.Page.EvaluateAsync<int>("() => window.clicks"));
    }

    [Fact]
    public async Task ASummaryWithoutAName_IsStillChecked_WhileItsDetailsAreClosed()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync("""
            <!DOCTYPE html>
            <html lang="en"><head><title>Summary</title></head><body>
            <h1>Summary</h1>
            <details><summary>More <button type="button" style="width: 30px; height: 30px"></button></summary>Text</details>
            </body></html>
            """);

        // Act
        var findings = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 0);

        // Assert
        Assert.Equal(["button-link-name: button: no accessible name"], findings);
    }

    [Fact]
    public async Task AnOpenDialog_StaysOpen_WhileTheFocusOfItsControlsIsChecked()
    {
        // Arrange: a click beside the dialog closes it, as Bootstrap's do, and the dialog's button hides its focus.
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync("""
            <!DOCTYPE html>
            <html lang="en"><head><title>Dialog</title></head><body style="margin: 0; height: 400px">
            <h1>Dialog</h1>
            <div class="modal show" role="dialog" aria-label="Pick one" style="margin: 100px; padding: 10px">
              <button type="button" style="width: 60px; height: 30px; outline: none">Start</button>
            </div>
            <script>
              document.addEventListener('click', event => event.target.closest('.modal') ?? document.querySelector('.modal').remove());
            </script>
            </body></html>
            """);

        // Act
        var findings = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 1);

        // Assert
        Assert.Equal(["focus-visible: button \"Start\": no outline or shadow when focused"], findings);
        Assert.Equal(1, await page.Page.Locator(".modal.show").CountAsync());
    }

    [Fact]
    public async Task ACardsStretchedLink_ShowsTheFocusOnTheCard_AndOneThatDrawsNothingIsStillFound()
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync("""
            <!DOCTYPE html>
            <html lang="en">
              <head><title>Cards</title><style>
                div { position: relative; padding: 20px; }
                a:focus-visible { outline: none; }
                a::after { position: absolute; inset: 0; content: ""; }
                a.ring:focus-visible::after { outline: 2px solid blue; }
              </style></head>
              <body><h1>Cards</h1><div><a class="ring" href="#lamp">Lamp</a></div><div><a href="#tent">Tent</a></div></body>
            </html>
            """);

        // Act
        var findings = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 2);

        // Assert
        Assert.Equal(["focus-visible: a \"Tent\": no outline or shadow when focused"], findings);
    }

    [Fact]
    public async Task TheCloseButtonOfOrchardCoresNotification_IsUpstream_AndASmallOneOfOursIsNot()
    {
        // Arrange: the notification of an Orchard Core theme, and a toast and an alert as this repository makes them.
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        await page.Page.SetContentAsync("""
            <!DOCTYPE html>
            <html lang="en">
              <head><title>Notifications</title><style>button { width: 17px; height: 21px; padding: 0; }</style></head>
              <body>
                <h1>Notifications</h1>
                <div class="toast-container oc-notify-toast-container"><div class="toast">Saved <button type="button" class="btn-close btn-close-white me-2" aria-label="Close"></button></div></div>
                <div class="toast-container"><div class="toast">A reminder <button type="button" class="btn-close btn-close-white" aria-label="Close"></button></div></div>
                <div class="alert">A notice <button type="button" class="btn-close" aria-label="Close"></button></div>
              </body>
            </html>
            """);

        // Act
        var findings = await AccessibilityChecker.CheckAsync(page.Page, tabPresses: 0);
        var ours = findings.Where(finding => !AccessibilityChecker.IsUpstream(finding, [PageAssert.NotificationClose]));

        // Assert
        Assert.Equal(3, findings.Count);
        Assert.Equal(["target-size: button.btn-close.btn-close-white: 17 x 21 px", "target-size: button.btn-close: 17 x 21 px"], ours);
    }
}
