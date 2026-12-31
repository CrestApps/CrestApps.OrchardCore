using System.Text.RegularExpressions;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.AgenticCommerce;

/// <summary>
/// The editor of an AI agent platform. Enter in a field presses the first submit button of the field's form, which was
/// "New API key" and not Save, so an administrator who pressed Enter was asked to replace the platform's key. The buttons
/// that replace a credential do so only when they are pressed themselves.
/// </summary>
public sealed partial class AgentPlatformJourneyTests
{
    private const string Agents = "Admin/commerce/ai-agents";

    private readonly SiteFixture _site;

    public AgentPlatformJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task EnterInAField_SavesThePlatform_AndKeepsItsCredentials(string viewportName)
    {
        // Arrange
        var stored = await AddPlatformAsync($"Enter saves {viewportName}");

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await OpenEditorAsync(page, stored.ItemId);
        await page.ScreenshotAsync("agent-platform-edit");
        PageAssert.NoFindings("agent-platform-edit", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

        // Act: a field above the button of the signing secret.
        await Field(page, "OAuthClientId").FillAsync("contoso-assistant");
        await Field(page, "OAuthClientId").PressAsync("Enter");

        // Assert
        await ExpectSavedAsync(page);
        await page.ScreenshotAsync("agent-platform-saved-with-enter");

        // Act: a field below both buttons.
        await OpenEditorAsync(page, stored.ItemId);
        await Field(page, "AcpOrderUpdatedEvent").FillAsync("order_changed");
        await Field(page, "AcpOrderUpdatedEvent").PressAsync("Enter");

        // Assert
        await ExpectSavedAsync(page);

        var saved = await FindPlatformAsync(stored.ItemId);

        Assert.Equal("contoso-assistant", saved.OAuthClientId);
        Assert.Equal("order_changed", saved.AcpOrderUpdatedEvent);
        Assert.Equal(stored.ApiKeyHash, saved.ApiKeyHash);
        Assert.Equal(stored.ProtectedWebhookSecret, saved.ProtectedWebhookSecret);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheCredentialButtons_ReplaceOnlyTheirOwnCredential_AndTheKeyAsksFirst(string viewportName)
    {
        // Arrange
        var stored = await AddPlatformAsync($"New credentials {viewportName}");

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await OpenEditorAsync(page, stored.ItemId);

        var newKey = page.Page.GetByRole(AriaRole.Button, new() { Name = "New API key", Exact = true });
        var dialog = page.Page.Locator(".modal.show");

        // Act: the button is pressed with the keyboard, and the question is answered with Cancel.
        await newKey.PressAsync("Enter");

        // Assert
        await Assertions.Expect(dialog.Locator(".modal-body")).ToContainTextAsync("The old key stops working at once. Continue?");
        await page.ScreenshotAsync("agent-platform-new-key-question");
        await dialog.Locator("#modalCancelButton").ClickAsync();
        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        Assert.Equal(stored.ApiKeyHash, (await FindPlatformAsync(stored.ItemId)).ApiKeyHash);

        // Act: the question is answered with OK.
        await newKey.PressAsync("Space");
        await dialog.Locator("#modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("The platform's new API key is")).ToBeVisibleAsync();

        var withNewKey = await FindPlatformAsync(stored.ItemId);

        Assert.NotEqual(stored.ApiKeyHash, withNewKey.ApiKeyHash);
        Assert.Equal(stored.ProtectedWebhookSecret, withNewKey.ProtectedWebhookSecret);

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "New secret", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("The platform's order updates are signed with")).ToBeVisibleAsync();

        var withNewSecret = await FindPlatformAsync(stored.ItemId);

        Assert.NotEqual(stored.ProtectedWebhookSecret, withNewSecret.ProtectedWebhookSecret);
        Assert.Equal(withNewKey.ApiKeyHash, withNewSecret.ApiKeyHash);
        Assert.Empty(page.Problems);
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[name$='{name}']");

    private static async Task OpenEditorAsync(SitePage page, string id)
    {
        var response = await page.GotoAsync($"{Agents}/edit/{id}");

        Assert.True(response?.Ok, $"The editor answered {response?.Status}.");
    }

    private static async Task ExpectSavedAsync(SitePage page)
    {
        await Assertions.Expect(page.Page).ToHaveURLAsync(ListAddress());
        await Assertions.Expect(page.Page.GetByText("The platform has been updated.")).ToBeVisibleAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private async Task<AgentPlatform> AddPlatformAsync(string name)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its platform on the hosted site.");
        }

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IAgentPlatformManager>();
            var platform = await manager.NewAsync();
            var key = AgentPlatformApiKeys.Create();

            platform.Name = name;
            platform.Protocols = [AgenticCommerceConstants.Protocols.Acp];
            platform.ApiKeyHash = AgentPlatformApiKeys.Hash(key);
            platform.ApiKeyHint = AgentPlatformApiKeys.Hint(key);
            platform.ProtectedWebhookSecret = "a stored secret";
            await manager.CreateAsync(platform);

            return platform;
        });
    }

    private Task<AgentPlatform> FindPlatformAsync(string id)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            await services.GetRequiredService<IAgentPlatformManager>().FindByIdAsync(id));

    [GeneratedRegex("/commerce/ai-agents/?$", RegexOptions.IgnoreCase)]
    private static partial Regex ListAddress();
}
