using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Mcp;

/// <summary>
/// The editor of an MCP resource that lists the items of a content type: an administrator reads what each variable of the
/// path does, learns how an app gets to page 2 without <c>{page}</c>, and saves the resource.
/// </summary>
public sealed class McpContentTypeResourceJourneyTests
{
    private readonly SiteFixture _site;

    public McpContentTypeResourceJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Administrator_SharesAContentType_AndReadsHowAnAppGetsTheNextPage(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var title = $"Articles {viewportName}";
        await page.GotoAsync("Admin/ai/mcp/resource/create/content-type");

        // Assert: the hint of {page} says it can be left out, and how page 2 is then read.
        var hint = page.Page.Locator("ul.hint li").Filter(new LocatorFilterOptions { HasText = "{page}" });
        await Assertions.Expect(hint).ToContainTextAsync("You can leave it out when the path ends with the content type");
        await Assertions.Expect(hint).ToContainTextAsync("?page=2");
        await CheckAsync(page, "mcp-content-type-resource-new");

        // Act
        await Field(page, "DisplayText").FillAsync(title);
        await Field(page, "Name").FillAsync($"articles-{viewportName}");
        await Field(page, "Path").FillAsync("{contentType}");
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert: it is saved with the path as given, and the editor shows the address an app uses.
        await page.GotoAsync("Admin/ai/mcp/resources");
        var href = await page.Page.Locator(".list-group-item, tr, li, .card").Filter(new LocatorFilterOptions { HasText = title }).Last
            .Locator("a[href*='/ai/mcp/resource/edit/']").First.GetAttributeAsync("href");
        await page.GotoAsync(href.TrimStart('/'));
        await Assertions.Expect(Field(page, "Path")).ToHaveValueAsync("{contentType}");
        await Assertions.Expect(page.Page.GetByText("Full URI: content-type://")).ToBeVisibleAsync();
        await Assertions.Expect(hint).ToBeVisibleAsync();
        await CheckAsync(page, "mcp-content-type-resource");
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[name$='.{name}']").First;

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
