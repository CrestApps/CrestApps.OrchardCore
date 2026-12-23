using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Theming;
using CrestApps.OrchardCore.Theming.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// The CrestApps theme end to end: an administrator adds a color scheme, makes it the default and uploads a logo, a
/// visitor sees both and picks a scheme and a color mode, and the picker goes away when one scheme is left.
/// </summary>
public sealed class SiteThemeJourneyTests
{
    private const string BrandColor = "#7b2d8b";

    // The close button of a notification, which is Orchard Core's Bootstrap toast.
    private static readonly string[] _message = ["target-size: button.btn-close.btn-close-white:"];

    // Orchard Core's login form orders its fields with tabindex.
    private static readonly string[] _loginForm = ["tabindex: input#LoginForm_", "tabindex: button.btn.btn-primary \"Log in\""];

    private readonly SiteFixture _site;

    public SiteThemeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task SiteTheme_IsSetUpByAnAdministratorAndPickedByAVisitor(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, SampleSite.Features);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: open the schemes from the card of the theme, whose buttons stay inside it at every width.
        await GotoAsync(admin, "Admin/Themes");
        var card = admin.Page.Locator(".theme-card").Filter(new() { Has = admin.Page.GetByRole(AriaRole.Link, new() { Name = "Theme settings", Exact = true }) }).First;
        var cardBox = await card.BoundingBoxAsync();
        var logoBox = await card.GetByRole(AriaRole.Link, new() { Name = "Theme settings", Exact = true }).BoundingBoxAsync();
        Assert.True(logoBox?.X + logoBox?.Width <= cardBox?.X + cardBox?.Width, "The buttons of the theme leave its card.");
        await card.GetByRole(AriaRole.Link, new() { Name = "Color schemes", Exact = true }).ClickAsync();
        await Assertions.Expect(admin.Page).ToHaveURLAsync(new Regex("/Admin/theming/schemes$"));

        // Act: add a scheme, watching the preview follow the color.
        await Assertions.Expect(admin.Page.GetByRole(AriaRole.Link, new() { Name = "Graphite", Exact = true })).ToBeVisibleAsync();
        await CheckAsync(admin, "Admin/theming/schemes", "site-theme-schemes");

        await GotoAsync(admin, "Admin/theming/schemes/create");
        await admin.Page.Locator("input[name$='.Name']").FillAsync("Brand");
        await admin.Page.Locator("input[type='text'][name$='.Primary']").FillAsync(BrandColor);
        await admin.Page.Locator("input[type='text'][name$='.Deep']").FillAsync("#3b1444");
        await Assertions.Expect(admin.Page.Locator(".cs-scheme-preview[data-bs-theme='light'] .cs-scheme-preview-button")).ToHaveCSSAsync("background-color", "rgb(123, 45, 139)");
        await CheckAsync(admin, "Admin/theming/schemes/create", "site-theme-scheme-create");
        await SaveAsync(admin);

        // Act: make it the default.
        var row = admin.Page.Locator(".item").Filter(new() { HasText = "Brand" });
        await row.Locator("[data-bs-toggle='dropdown']").ClickAsync();
        await admin.Page.Locator(".dropdown-menu.show").GetByText("Make default").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(admin.Page.Locator(".item").Filter(new() { HasText = "Brand" })).ToContainTextAsync("Default");

        // Act: upload a logo; a file that is not a picture is refused first.
        await GotoAsync(admin, "Admin/Settings/" + ThemingConstants.BrandingSettingsGroupId);
        await Assertions.Expect(admin.Page.Locator("input[type='checkbox'][name$='.ShowLogo']")).ToBeCheckedAsync();
        await Assertions.Expect(admin.Page.Locator("input[type='checkbox'][name$='.ShowSiteName']")).ToBeCheckedAsync();
        await UploadAsync(admin, "logo.png", "<html></html>"u8.ToArray());
        await Assertions.Expect(admin.Page.GetByText("The logo must be a JPEG, PNG, GIF or WebP picture.").First).ToBeVisibleAsync();
        await UploadAsync(admin, "logo.png", await DrawLogoAsync(admin));
        await Assertions.Expect(admin.Page.GetByAltText("The current logo")).ToBeVisibleAsync();
        await CheckAsync(admin, "Admin/Settings/site-theme", "site-theme-branding");

        // Assert: a visitor sees the logo, the name and the new default scheme.
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await GotoAsync(visitor, "");
        var html = visitor.Page.Locator("html");
        var brandScheme = await html.GetAttributeAsync(ThemingConstants.SchemeAttribute);
        await Assertions.Expect(visitor.Page.Locator(".cs-brand-logo")).ToBeVisibleAsync();
        await Assertions.Expect(visitor.Page.Locator(".cs-brand-name")).ToHaveTextAsync("Contoso Outdoors");
        Assert.True(await visitor.Page.Locator(".cs-brand-logo").EvaluateAsync<bool>("image => image.naturalWidth > 0"), "The logo did not load.");
        await Assertions.Expect(visitor.Page.Locator("a.btn-primary").First).ToHaveCSSAsync("background-color", "rgb(123, 45, 139)");
        await CheckAsync(visitor, "home page", "site-theme-home-light");

        // Act: the visitor picks another scheme and the dark mode, and the next page keeps both.
        await OpenMenuAsync(visitor);
        await visitor.Page.ScreenshotAsync(new() { Path = ScreenshotArtifacts.PathFor($"site-theme-picker-{viewport.Name}") });
        await visitor.Page.GetByRole(AriaRole.Button, new() { Name = "Ocean" }).ClickAsync();
        await Assertions.Expect(html).Not.ToHaveAttributeAsync(ThemingConstants.SchemeAttribute, brandScheme);
        var oceanScheme = await html.GetAttributeAsync(ThemingConstants.SchemeAttribute);

        await GotoAsync(visitor, "");
        await Assertions.Expect(html).ToHaveAttributeAsync(ThemingConstants.SchemeAttribute, oceanScheme);
        await OpenMenuAsync(visitor);
        await visitor.Page.GetByRole(AriaRole.Button, new() { Name = "Dark" }).ClickAsync();
        await Assertions.Expect(html).ToHaveAttributeAsync("data-bs-theme", "dark");
        await GotoAsync(visitor, "");
        await OpenMenuAsync(visitor);
        await CheckAsync(visitor, "home page with its menu open", "site-theme-menu-dark");
        await GotoAsync(visitor, "");
        await CheckAsync(visitor, "home page", "site-theme-home-dark");
        await GotoAsync(visitor, "Login");
        await CheckAsync(visitor, "Login", "site-theme-login-dark", _loginForm);
        var offCenter = await visitor.Page.EvaluateAsync<double>("""
            () => {
                const main = document.querySelector('.cs-main').getBoundingClientRect();
                const form = document.querySelector('.cs-main > .row').getBoundingClientRect();

                return Math.abs((form.top - main.top) - (main.bottom - form.bottom));
            }
            """);
        Assert.True(offCenter <= 2, $"The login form is {offCenter}px off the middle of the page.");

        // Act: the administrator adds a logo for dark mode.
        await GotoAsync(admin, "Admin/Settings/" + ThemingConstants.BrandingSettingsGroupId);
        await UploadAsync(admin, "logo-dark.png", await DrawLogoAsync(admin), "DarkLogoFile");
        await Assertions.Expect(admin.Page.GetByAltText("The logo for dark mode")).ToBeVisibleAsync();
        await CheckAsync(admin, "Admin/Settings/site-theme", "site-theme-branding-dark-logo");

        // Assert: a visitor loads the logo of their own mode, and the other one once they switch.
        await using var newcomer = await _site.OpenAsync(tenant.BaseAddress, viewport);
        var logos = new ConcurrentBag<string>();
        newcomer.Page.Request += (_, request) =>
        {
            if (request.Url.Contains("/site-theme/logo-", StringComparison.Ordinal))
            {
                logos.Add(request.Url);
            }
        };
        await newcomer.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await GotoAsync(newcomer, "");
        await newcomer.Page.WaitForFunctionAsync("() => document.querySelector('.cs-brand-logo-light').naturalWidth > 0");
        await Assertions.Expect(newcomer.Page.Locator(".cs-brand-logo-dark")).ToBeHiddenAsync();
        await newcomer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.Single(logos.Distinct());

        await OpenMenuAsync(newcomer);
        await newcomer.Page.GetByRole(AriaRole.Button, new() { Name = "Dark" }).ClickAsync();
        await Assertions.Expect(newcomer.Page.Locator(".cs-brand-logo-dark")).ToBeVisibleAsync();
        await Assertions.Expect(newcomer.Page.Locator(".cs-brand-logo-light")).ToBeHiddenAsync();
        await newcomer.Page.WaitForFunctionAsync("() => document.querySelector('.cs-brand-logo-dark').naturalWidth > 0");
        Assert.Equal(2, logos.Distinct().Count());

        // Act: one scheme is left.
        await _site.Host.InTenantAsync(tenant.Name, KeepOnlyTheDefaultSchemeAsync);

        // Assert: the visitor only switches between light and dark, in the scheme that is left.
        await GotoAsync(visitor, "");
        await Assertions.Expect(html).ToHaveAttributeAsync(ThemingConstants.SchemeAttribute, brandScheme);
        await OpenMenuAsync(visitor);
        await Assertions.Expect(visitor.Page.Locator("[data-bs-theme-value='light']")).ToBeVisibleAsync();
        await Assertions.Expect(visitor.Page.Locator("[data-theme-scheme-picker]")).ToHaveCountAsync(0);
        await visitor.Page.ScreenshotAsync(new() { Path = ScreenshotArtifacts.PathFor($"site-theme-single-scheme-{viewport.Name}") });
    }

    private static async Task KeepOnlyTheDefaultSchemeAsync(IServiceProvider services)
    {
        var catalog = services.GetRequiredService<INamedCatalog<ThemeScheme>>();

        foreach (var scheme in (await catalog.GetAllAsync()).Where(scheme => !scheme.IsDefault).ToArray())
        {
            await catalog.DeleteAsync(scheme);
        }
    }

    private static async Task OpenMenuAsync(SitePage page)
    {
        if (page.Viewport.IsMobile)
        {
            await page.Page.Locator(".navbar-toggler").ClickAsync();
            await Assertions.Expect(page.Page.Locator("#navbar.show")).ToBeVisibleAsync();
        }

        await page.Page.Locator("#bd-theme").ClickAsync();
        await Assertions.Expect(page.Page.Locator(".cs-theme-menu.show")).ToBeVisibleAsync();
    }

    private static async Task UploadAsync(SitePage admin, string name, byte[] content, string field = "LogoFile")
    {
        await admin.Page.Locator($"input[type='file'][name$='.{field}']").SetInputFilesAsync(new FilePayload { Name = name, MimeType = "image/png", Buffer = content });
        await SaveAsync(admin);
    }

    private static async Task<byte[]> DrawLogoAsync(SitePage page)
        => Convert.FromBase64String((await page.Page.EvaluateAsync<string>("""
            () => {
                const canvas = document.createElement('canvas');
                canvas.width = 160;
                canvas.height = 160;
                const context = canvas.getContext('2d');
                context.fillStyle = '#f6ad55';
                context.beginPath();
                context.arc(80, 80, 76, 0, 2 * Math.PI);
                context.fill();
                context.fillStyle = '#ffffff';
                context.beginPath();
                context.moveTo(30, 115);
                context.lineTo(80, 40);
                context.lineTo(130, 115);
                context.fill();
                return canvas.toDataURL('image/png').split(',')[1];
            }
            """))!);

    private static async Task SaveAsync(SitePage admin)
    {
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task GotoAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot, string[] upstream = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux, upstream ?? _message);
    }
}
