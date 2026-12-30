using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.RemoteConnections;

/// <summary>
/// The editors of the MCP and A2A connections, which share their sign-in fields: an administrator saves a connection with
/// its credential, points it at another server, is asked for the credential of that server, and saves it.
/// </summary>
public sealed class RemoteConnectionJourneyTests
{
    private readonly SiteFixture _site;

    public RemoteConnectionJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("mcp", "desktop")]
    [InlineData("mcp", "phone")]
    [InlineData("a2a", "desktop")]
    [InlineData("a2a", "phone")]
    public async Task Administrator_MovesAConnectionToAnotherServer_AndIsAskedForItsKey(string kind, string viewportName)
    {
        // Arrange: a stored connection. A server is saved only when its name resolves to an allowed address, and the
        // machine itself is one in Development.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var title = $"Assistant {kind} {viewportName}";

        await page.GotoAsync(kind == "mcp" ? "Admin/ai/mcp/connection/create/sse" : "Admin/ai/a2a/connection/create");
        await Field(page, "DisplayText").FillAsync(title);
        await Field(page, "Endpoint").FillAsync("https://127.0.0.1/api");
        await page.Page.Locator("select[name$='.AuthenticationType']").SelectOptionAsync("ApiKey");
        await Field(page, "ApiKey.Value").FillAsync("first-key");
        await SaveAsync(page);
        await OpenEditorAsync(page, kind, title);
        await Assertions.Expect(page.Page.GetByText("Enter the credentials again when you change").First).ToBeVisibleAsync();
        await CheckAsync(page, $"{kind}-connection");

        // Act: another server without its key is refused, with the reason beside the field.
        await Field(page, "Endpoint").FillAsync("https://localhost/api");
        await SaveAsync(page);

        // Assert
        await Assertions.Expect(page.Page.Locator(".field-validation-error").GetByText("The endpoint is on another server now. Enter 'API key' for that server.")).ToBeVisibleAsync();
        await Assertions.Expect(Field(page, "Endpoint")).ToHaveValueAsync("https://localhost/api");
        await CheckAsync(page, $"{kind}-connection-moved");

        // Act: with the key of that server it is saved.
        await Field(page, "ApiKey.Value").FillAsync("second-key");
        await SaveAsync(page);
        await OpenEditorAsync(page, kind, title);

        // Assert
        await Assertions.Expect(Field(page, "Endpoint")).ToHaveValueAsync("https://localhost/api");

        // Act and assert: another path on the same server keeps the key.
        await Field(page, "Endpoint").FillAsync("https://localhost/v2");
        await SaveAsync(page);
        await OpenEditorAsync(page, kind, title);
        await Assertions.Expect(Field(page, "Endpoint")).ToHaveValueAsync("https://localhost/v2");
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[name$='.{name}']").First;

    private static async Task OpenEditorAsync(SitePage page, string kind, string title)
    {
        await page.GotoAsync(kind == "mcp" ? "Admin/ai/mcp/connections" : "Admin/ai/a2a/connections");
        var href = await page.Page.Locator(".list-group-item, tr, li, .card").Filter(new LocatorFilterOptions { HasText = title }).Last
            .Locator($"a[href*='/ai/{kind}/connection/edit/']").First.GetAttributeAsync("href");
        await page.GotoAsync(href.TrimStart('/'));
    }

    private static async Task SaveAsync(SitePage page)
    {
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
