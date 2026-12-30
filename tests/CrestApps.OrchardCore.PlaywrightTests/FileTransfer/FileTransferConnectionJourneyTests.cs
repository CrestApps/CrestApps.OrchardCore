using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.FileTransfer;

/// <summary>
/// The FTP and SFTP connection editors, which the AI file sources and the MCP resources share: an administrator saves a
/// connection with its password, points it at another server, is asked for the password of that server, and saves it.
/// </summary>
public sealed class FileTransferConnectionJourneyTests
{
    private readonly SiteFixture _site;

    public FileTransferConnectionJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("ftp", "desktop", "The host or the port changed.")]
    [InlineData("ftp", "phone", "The host or the port changed.")]
    [InlineData("sftp", "desktop", "The server or its proxy changed.")]
    [InlineData("sftp", "phone", "The server or its proxy changed.")]
    public async Task Administrator_MovesAConnectionToAnotherServer_AndIsAskedForItsPassword(string type, string viewportName, string expectedError)
    {
        // Arrange: a stored connection. A server is saved only when its name resolves to an allowed address, and the
        // machine itself is one in Development.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var title = $"Handbooks {type} {viewportName}";

        await page.GotoAsync($"Admin/ai/mcp/resource/create/{type}");
        await Field(page, "DisplayText").FillAsync(title);
        await Field(page, "Name").FillAsync($"handbooks-{type}-{viewportName}");
        await Field(page, "Host").FillAsync("127.0.0.1");
        await Field(page, "Username").FillAsync("reader");
        await Field(page, "Password.Value").FillAsync("first-password");

        if (type == "sftp")
        {
            await Field(page, "HostKeyFingerprint").FillAsync("SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU");
        }
        else
        {
            // A user name is never sent without TLS.
            await page.Page.Locator("select[name$='.EncryptionMode']").SelectOptionAsync("Explicit");
        }

        await SaveAsync(page);
        await OpenEditorAsync(page, title);
        await Assertions.Expect(page.Page.GetByText("Enter the password again when you change").First).ToBeVisibleAsync();
        await CheckAsync(page, $"{type}-connection");

        // Act: another server without its password is refused, with the reason beside the field.
        await Field(page, "Host").FillAsync("localhost");
        await SaveAsync(page);

        // Assert
        await Assertions.Expect(page.Page.Locator(".field-validation-error").GetByText(expectedError)).ToBeVisibleAsync();
        await Assertions.Expect(Field(page, "Host")).ToHaveValueAsync("localhost");
        await Assertions.Expect(page.Page.GetByLabel("Remove the saved password").First).ToBeVisibleAsync();
        await CheckAsync(page, $"{type}-connection-moved");

        // Act: with the password of that server it is saved.
        await Field(page, "Password.Value").FillAsync("second-password");
        await SaveAsync(page);
        await OpenEditorAsync(page, title);

        // Assert
        await Assertions.Expect(Field(page, "Host")).ToHaveValueAsync("localhost");

        // Act and assert: with nothing moved, the password can stay blank.
        await Field(page, "Username").FillAsync("writer");
        await SaveAsync(page);
        await OpenEditorAsync(page, title);
        await Assertions.Expect(Field(page, "Username")).ToHaveValueAsync("writer");
        await Assertions.Expect(page.Page.GetByLabel("Remove the saved password").First).ToBeVisibleAsync();
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[name$='.{name}']").First;

    private static async Task OpenEditorAsync(SitePage page, string title)
    {
        await page.GotoAsync("Admin/ai/mcp/resources");
        var href = await page.Page.Locator(".list-group-item, tr, li, .card").Filter(new LocatorFilterOptions { HasText = title }).Last
            .Locator("a[href*='/ai/mcp/resource/edit/']").First.GetAttributeAsync("href");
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
