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
}
