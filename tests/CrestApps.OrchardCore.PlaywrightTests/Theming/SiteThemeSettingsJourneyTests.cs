using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// The settings of a color scheme reach the public site, and the menus of its header work on every size of screen.
/// </summary>
public sealed class SiteThemeSettingsJourneyTests
{
    private readonly SiteFixture _site;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteThemeSettingsJourneyTests"/> class.
    /// </summary>
    /// <param name="site">The shared site and browser.</param>
    public SiteThemeSettingsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SchemeSettings_AreAppliedToThePublicSite()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await using var admin = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync("Admin/theming/schemes");
        await admin.Page.Locator(".item").Filter(new() { HasText = "Gray" }).GetByRole(AriaRole.Link, new() { Name = "Edit" }).First.ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act: a color that is still being typed is no error, and the preview waits for the rest of it.
        await Field(admin, "Primary").FillAsync("#7b2d");
        await admin.Page.WaitForResponseAsync(response => response.Url.Contains("/preview", StringComparison.Ordinal) && response.Status == 204);
        await Field(admin, "Primary").FillAsync("#7b2d8b");
        await Field(admin, "Deep").FillAsync("#3b1444");
        await Field(admin, "Accent").FillAsync("#ffb347");
        await Field(admin, "FontFamily").FillAsync("Georgia, serif");
        await Field(admin, "HeadingFontFamily").FillAsync("Verdana");
        await admin.Page.Locator("select[name$='.FontScale']").SelectOptionAsync(new SelectOptionValue { Label = "18 px" });
        await admin.Page.Locator("select[name$='.RadiusScale']").SelectOptionAsync(new SelectOptionValue { Label = "Square" });
        await admin.Page.Locator("select[name$='.Density']").SelectOptionAsync(new SelectOptionValue { Label = "Compact" });
        await admin.Page.Locator("select[name$='.ContentWidth']").SelectOptionAsync("1440");
        await Field(admin, "OnPrimary").FillAsync("#ffe08a");
        await Field(admin, "Page").FillAsync("#fff7e0");
        await Field(admin, "Tint").FillAsync("#ffcc00");
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.EndsWith("/schemes", new Uri(admin.Page.Url).AbsolutePath, StringComparison.Ordinal);

        // Assert
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, new Viewport("wide", 1920, 1080, IsMobile: false));
        await visitor.GotoAsync("");
        var page = visitor.Page;
        var body = page.Locator("body");
        var button = page.Locator("a.btn-primary").First;
        await Assertions.Expect(button).ToHaveCSSAsync("background-color", "rgb(123, 45, 139)");
        await Assertions.Expect(button).ToHaveCSSAsync("color", "rgb(255, 224, 138)");
        await Assertions.Expect(button).ToHaveCSSAsync("border-top-left-radius", "0px");
        await Assertions.Expect(button).ToHaveCSSAsync("padding-top", "5.0625px");
        await Assertions.Expect(page.Locator(".cs-navbar")).ToHaveCSSAsync("background-color", "rgb(59, 20, 68)");
        await Assertions.Expect(body).ToHaveCSSAsync("background-color", "rgb(255, 247, 224)");
        await Assertions.Expect(body).ToHaveCSSAsync("background-image", new Regex("^linear-gradient"));
        await Assertions.Expect(body).ToHaveCSSAsync("font-size", "18px");
        await Assertions.Expect(body).ToHaveCSSAsync("font-family", new Regex("^Georgia"));
        await Assertions.Expect(page.Locator("#guides h2")).ToHaveCSSAsync("font-family", new Regex("^\"?Verdana"));
        Assert.Equal(1440, (await page.Locator("main").BoundingBoxAsync())!.Width);

        await page.Locator("#bd-theme").ClickAsync();
        await page.Locator("[data-bs-theme-value='dark']").ClickAsync();
        await Assertions.Expect(page.Locator("main p > a").First).ToHaveCSSAsync("color", "rgb(255, 179, 71)");
        await Assertions.Expect(body).ToHaveCSSAsync("background-image", "none");
    }

    [Theory]
    [InlineData(320, 568, true)]
    [InlineData(734, 343, true)]
    [InlineData(768, 1024, true)]
    [InlineData(1366, 500, false)]
    public async Task HeaderMenus_OpenAndCanBeReachedToTheirEnd(int width, int height, bool isMobile)
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await using var member = await _site.OpenAsync(tenant.BaseAddress, new Viewport($"{width}x{height}", width, height, isMobile));
        await member.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await member.GotoAsync("");
        var page = member.Page;
        var toggler = page.Locator(".navbar-toggler");
        var hasHamburger = width < 768;

        // Act and assert: the hamburger menu.
        Assert.Equal(hasHamburger, await toggler.IsVisibleAsync());

        if (hasHamburger)
        {
            await Assertions.Expect(toggler).ToHaveAttributeAsync("aria-expanded", "false");
            await Assertions.Expect(page.Locator("#navbar")).ToBeHiddenAsync();
            await toggler.ClickAsync();
            await Assertions.Expect(page.Locator("#navbar.collapse.show")).ToBeVisibleAsync();
            await Assertions.Expect(toggler).ToHaveAttributeAsync("aria-expanded", "true");
        }

        // The site's own menu, which opens over the page: the header keeps its height.
        var header = await page.Locator(".cs-navbar").BoundingBoxAsync();
        await page.Locator("#navbar .dropdown-toggle").Filter(new() { HasText = "Tours" }).ClickAsync();
        await Assertions.Expect(page.Locator("#navbar .dropdown-menu.show").GetByText("Lake shore")).ToBeVisibleAsync();
        Assert.Equal(header?.Height, (await page.Locator(".cs-navbar").BoundingBoxAsync())?.Height);
        await page.Keyboard.PressAsync("Escape");

        // The theme menu, to its last scheme.
        await page.Locator("#bd-theme").ClickAsync();
        await ExpectReachableAsync(page.Locator("[data-theme-scheme-value]").Last, height);
        await page.Locator("[data-theme-scheme-value]").Last.ClickAsync();
        await page.Keyboard.PressAsync("Escape");

        // The user menu, to its last item, which signs the member out.
        var userMenu = page.Locator("#navbar .dropdown-toggle").Last;
        await userMenu.ClickAsync();
        var logOff = page.Locator("#navbar .dropdown-menu.show").GetByText("Log off");
        await ExpectReachableAsync(logOff, height);
        await logOff.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await member.GotoAsync("");
        await Assertions.Expect(page.Locator("#navbar a[href*='Login']")).ToHaveCountAsync(1);
    }

    private static async Task ExpectReachableAsync(ILocator item, int height)
    {
        await item.ScrollIntoViewIfNeededAsync();
        var box = await item.BoundingBoxAsync();

        Assert.NotNull(box);
        Assert.True(box.Y >= 0 && box.Y + box.Height <= height, $"The item is at {box.Y} to {box.Y + box.Height} on a screen {height} pixels high.");
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"input[type='text'][name$='.{name}']");

    private async Task<TestTenant> CreateSiteAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, SampleSite.Features);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        return tenant;
    }
}
