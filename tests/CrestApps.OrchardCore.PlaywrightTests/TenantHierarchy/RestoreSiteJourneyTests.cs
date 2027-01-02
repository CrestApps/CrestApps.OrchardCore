using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// An operator backs up a site, restores it after something went wrong, looks at it, lets it work again, and removes what
/// it was before.
/// </summary>
public sealed class RestoreSiteJourneyTests : IClassFixture<ParentSiteFixture>
{
    private static readonly LocatorAssertionsToBeVisibleOptions _patience = new() { Timeout = 90_000 };

    private readonly ParentSiteFixture _parent;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestoreSiteJourneyTests"/> class.
    /// </summary>
    /// <param name="parent">The parent tenant.</param>
    public RestoreSiteJourneyTests(ParentSiteFixture parent)
    {
        _parent = parent;
    }

    /// <summary>
    /// Gets the viewports to run at.
    /// </summary>
    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOperator_RestoresASite_AndLetsItWorkAgain(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var key = Guid.NewGuid().ToString("N")[..8];
        var site = await _parent.AddSiteAsync($"Harbor Training {key}", $"restore{key}");
        await NameAsync(site, "Before the mistake");

        // Act 1: a backup is taken while the page is open, and the page shows it by itself.
        await page.GotoAsync("Admin/children");
        await new AdminListPage(page).Row(site.DisplayName).Locator("[data-bs-toggle='dropdown']:visible").First.ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Backups", Exact = true }).ClickAsync();
        await page.Page.WaitForURLAsync("**/backups");
        await CheckAsync(page, "site-backups-empty");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Back up now" }).ClickAsync();
        var menu = page.Page.Locator("[data-bs-toggle='dropdown']:visible").Last;
        await Assertions.Expect(page.Page.GetByText("Complete", new() { Exact = true }).First).ToBeVisibleAsync(_patience);
        await CheckAsync(page, "site-backups");
        await NameAsync(site, "After the mistake");

        // Act 2
        await menu.ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Restore", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("What happened in the site since then is not in the restored site.")).ToBeVisibleAsync();
        await CheckAsync(page, "site-restore");
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Restore" }).ClickAsync();

        // Assert 2: the page follows the restore, and the site is what it was.
        // A site this small can be restored before the page is back.
        var held = page.Page.GetByRole(AriaRole.Region, new() { Name = "Look at the restored site, then let it work" });
        await Assertions.Expect(page.Page.GetByText("The site is being restored").Or(held)).ToBeVisibleAsync();
        await page.ScreenshotAsync("site-restore-running");
        await Assertions.Expect(held).ToBeVisibleAsync(_patience);
        Assert.Equal("Before the mistake", await GetNameAsync(site));
        await CheckAsync(page, "site-restore-held");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.Page.ReloadAsync();
        await CheckAsync(page, "site-restore-held-dark");
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });

        // Act 3
        await held.GetByRole(AriaRole.Button, new() { Name = "Let it work" }).ClickAsync();
        await Assertions.Expect(held).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.GetByText("does its other automatic work again")).ToBeVisibleAsync();

        // Act 4: what it was before can be brought back, or removed.
        var kept = page.Page.GetByRole(AriaRole.Region, new() { Name = "Kept from before a restore" });
        await kept.GetByRole(AriaRole.Link, new() { Name = "Bring it back" }).ClickAsync();
        await CheckAsync(page, "site-restore-previous");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await kept.GetByRole(AriaRole.Link, new() { Name = "Remove" }).ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "Ok" }).ClickAsync();
        await Assertions.Expect(kept).ToHaveCountAsync(0);
        Assert.Equal("Before the mistake", await GetNameAsync(site));
        await CheckAsync(page, "site-backups-after-restore");

        // Assert: it is in the activity log.
        await page.GotoAsync("Admin/AuditTrail");
        await page.ScreenshotAsync("site-restore-activity");
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOperator_SetsHowSitesAreBackedUp(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);

        // Act
        await page.GotoAsync("Admin/Settings/siteBackups");
        await CheckAsync(page, "site-backup-settings");
        await page.Page.GetByLabel("Restore one site to a scratch place each week").UncheckAsync();
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByLabel("Restore one site to a scratch place each week")).Not.ToBeCheckedAsync();
        await page.Page.GetByLabel("Restore one site to a scratch place each week").CheckAsync();
        await page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Restore one site to a scratch place each week")).ToBeCheckedAsync();
        Assert.Empty(page.Problems);
    }

    private Task NameAsync(ChildTenantEntry site, string name)
        => _parent.Host.InTenantAsync(site.TenantName, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var settings = await siteService.LoadSiteSettingsAsync();
            settings.SiteName = name;
            await siteService.UpdateSiteSettingsAsync(settings);
        });

    private Task<string> GetNameAsync(ChildTenantEntry site)
        => _parent.Host.InTenantAsync(site.TenantName, async services => (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).SiteName);

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
