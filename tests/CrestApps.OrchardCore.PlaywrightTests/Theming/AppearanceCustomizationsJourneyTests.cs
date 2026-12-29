using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Templates.Models;
using OrchardCore.Templates.Services;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// The appearance customizations end to end: a designer adds a stylesheet and a template by hand, is stopped from saving
/// a template that would break the site, publishes the template with the stylesheet it needs, is warned before
/// overwriting a newer edit, whether on publish or on save, and goes back to an earlier version and to the theme's own
/// file, unless their draft would break without what is live.
/// </summary>
public sealed class AppearanceCustomizationsJourneyTests
{
    private const string TemplateName = "Content__Page";

    // The list's filters are Orchard Core's select picker, whose style sheet takes the focus outline away.
    private static readonly string[] _filters =
    [
        "focus-visible: button \"All types\":",
        "focus-visible: button \"Live and draft\":",
        "focus-visible: button \"In my draft\":",
    ];

    // Monaco draws the caret itself, on top of the text area it types in.
    private static readonly string[] _codeEditor = ["focus-visible: textarea \"{% style name:"];
    private static readonly string[] _stylesheetEditor = ["focus-visible: textarea \".designed {"];

    private readonly SiteFixture _site;

    public AppearanceCustomizationsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_AddsPublishesAndRestoresATemplate(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync();

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: add a stylesheet from the empty list.
        await admin.GotoAsync("Admin/appearance-customizations");
        await Expect(admin.Page.GetByText("Nothing here!")).ToBeVisibleAsync();
        await CheckAsync(admin, "appearance-empty", _filters);
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("site-colors");
        await TypeAsync(admin, ".designed { color: rgb(1, 2, 3); }");
        await SaveAsync(admin);
        await Expect(Row(admin, "site-colors")).ToContainTextAsync("Added in your draft");
        await Expect(Row(admin, "site-colors")).ToContainTextAsync("Front end, every page");
        await Expect(admin.Page.Locator("a[href*='/site-resources']")).ToHaveCountAsync(0);

        // Act: a template that asks for a stylesheet nothing defines would fail every page, so it is not saved.
        await AddAsync(admin, "Front-end template");
        await admin.Page.Locator("#Name").FillAsync(TemplateName);
        await TypeAsync(admin, "{% style name: \"site-colours\" %}<h1 class=\"designed\">First design</h1>");
        await SaveAsync(admin);
        await Expect(admin.Page.Locator(".validation-summary-errors")).ToContainTextAsync("site-colours");
        await CheckAsync(admin, "appearance-template-refused", _codeEditor);

        // Act: with the right name it is.
        await TypeAsync(admin, "{% style name: \"site-colors\" %}<h1 class=\"designed\">First design</h1>");
        await SaveAsync(admin);
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Not live");
        await CheckAsync(admin, "appearance-list", _filters);

        // Assert: only the designer sees the draft.
        await admin.GotoAsync("");
        await Expect(admin.Page.Locator("h1.designed")).ToHaveCSSAsync("color", "rgb(1, 2, 3)");
        await Expect(admin.Page.Locator("link[href*='/appearance-customizations/resources/site-colors']")).ToHaveCountAsync(1);
        Assert.DoesNotContain("theme-designer", await admin.Page.ContentAsync(), StringComparison.Ordinal);
        await AsVisitorAsync(admin, () => Expect(admin.Page.Locator("h1.designed")).ToHaveCountAsync(0));

        // Act: publishing the template takes the stylesheet it asks for along.
        await admin.GotoAsync("Admin/appearance-customizations");
        await ActAsync(admin, TemplateName, "Publish");
        await Expect(admin.Page.Locator("[data-appearance-publish-required]")).ToContainTextAsync("site-colors");
        await CheckAsync(admin, "appearance-publish");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Live");

        // Assert: the list keeps people in its own editors, because Orchard Core's save straight to the live site.
        await Expect(Row(admin, TemplateName).Locator("a[href*='/appearance-customizations/history']")).ToHaveCountAsync(1);
        await Expect(Row(admin, TemplateName).Locator("a[href*='/Templates/']")).ToHaveCountAsync(0);
        Assert.DoesNotContain("theme-designer", await admin.Page.ContentAsync(), StringComparison.Ordinal);

        // Assert
        await AsVisitorAsync(admin, async () =>
        {
            await Expect(admin.Page.Locator("h1.designed")).ToHaveTextAsync("First design");
            await Expect(admin.Page.Locator("h1.designed")).ToHaveCSSAsync("color", "rgb(1, 2, 3)");
        });

        // Act: someone changes the live template elsewhere while the designer drafts another change.
        await ActAsync(admin, TemplateName, "Edit");
        await TypeAsync(admin, "<h1 class=\"designed\">Second design</h1>");
        await SaveAsync(admin);
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            await services.GetRequiredService<TemplatesManager>().UpdateTemplateAsync(TemplateName, new Template { Content = "<h1 class=\"designed\">Made elsewhere</h1>" });

            return true;
        });
        await admin.GotoAsync("Admin/appearance-customizations");
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Newer version live");
        await ActAsync(admin, TemplateName, "Compare with live");
        await Expect(admin.Page.GetByText("Made elsewhere")).ToBeVisibleAsync();
        await CheckAsync(admin, "appearance-compare");
        await ClickAsync(admin, ".action-bar-bottom a.btn-primary");

        // Assert: the newer version is only overwritten after the warning.
        await Expect(admin.Page.Locator(".alert-warning")).ToContainTextAsync(TemplateName);
        await CheckAsync(admin, "appearance-publish-conflict");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Overwrite and publish" }).ClickAsync();
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Live");
        await AsVisitorAsync(admin, () => Expect(admin.Page.Locator("h1.designed")).ToHaveTextAsync("Second design"));

        // Act: go back to the first version.
        await ActAsync(admin, TemplateName, "History");
        await Expect(admin.Page.Locator(".item")).ToHaveCountAsync(4);
        await Expect(admin.Page.Locator(".item").Nth(1)).ToContainTextAsync("Changed elsewhere");
        await CheckAsync(admin, "appearance-history");
        var recordedAt = (await admin.Page.Locator(".item").Nth(2).GetByRole(AriaRole.Link).First.InnerTextAsync()).Trim();
        await admin.Page.Locator(".item").Nth(2).GetByRole(AriaRole.Link, new() { Name = "View" }).ClickAsync();
        await Expect(admin.Page.GetByText("First design")).ToBeVisibleAsync();

        // The list and the version show the same time, in the site's time zone.
        await Expect(admin.Page.GetByText("Kept " + recordedAt)).ToBeVisibleAsync();
        await CheckAsync(admin, "appearance-version");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await ConfirmAsync(admin);
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Restored");
        await AsVisitorAsync(admin, () => Expect(admin.Page.Locator("h1.designed")).ToHaveTextAsync("First design"));

        // Act: go back to the theme's own file.
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Use the theme's own file" }).ClickAsync();
        await ConfirmAsync(admin);
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Removed");
        await AsVisitorAsync(admin, async () =>
        {
            await Expect(admin.Page.Locator("h1.designed")).ToHaveCountAsync(0);
            await Expect(admin.Page.GetByText("Find your next trail")).ToBeVisibleAsync();
        });
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_IsStoppedFromReplacingANewerVersionAndFromTakingAwayWhatTheirDraftNeeds(string viewportName)
    {
        // Arrange: a stylesheet that is live, and a template in the draft that asks for it.
        var tenant = await CreateTenantAsync();

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync("Admin/appearance-customizations");
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("site-colors");
        await TypeAsync(admin, ".designed { color: rgb(1, 2, 3); }");
        await SaveAsync(admin);
        await ActAsync(admin, "site-colors", "Publish");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await AddAsync(admin, "Front-end template");
        await admin.Page.Locator("#Name").FillAsync(TemplateName);
        await TypeAsync(admin, Design("First design"));
        await SaveAsync(admin);

        // Act: the live stylesheet is saved elsewhere while its page is open. The change is dropped again.
        await SaveAfterAnotherSaveAsync(admin, "site-colors", ".designed { color: rgb(4, 5, 6); }", ".designed { color: rgb(7, 8, 9); }");
        await CheckAsync(admin, "appearance-stale-stylesheet", _stylesheetEditor);
        await ClickAsync(admin, ".action-bar-bottom .cancel");
        await ActAsync(admin, "site-colors", "Drop from draft");
        await ConfirmAsync(admin);

        // Act: the same with the template, which the draft has already.
        await SaveAfterAnotherSaveAsync(admin, TemplateName, Design("Saved elsewhere"), Design("Typed here"));
        await CheckAsync(admin, "appearance-stale-edit", _codeEditor);
        var preview = await admin.Context.APIRequest.GetAsync(tenant.BaseAddress.ToString());
        Assert.Contains("Saved elsewhere</h1>", await preview.TextAsync(), StringComparison.Ordinal);

        // Act: saving again is a choice.
        await SaveAsync(admin);
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Not live");

        // Act: the published site is one click away while previewing.
        await admin.GotoAsync("");
        await Expect(admin.Page.Locator("h1.designed")).ToHaveTextAsync("Typed here");
        await admin.ScreenshotAsync("appearance-preview");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Stop preview" }).ClickAsync();
        await Expect(admin.Page.Locator("h1.designed")).ToHaveCountAsync(0);

        // Act: nothing live asks for the stylesheet, but the draft does, so it can be neither removed nor restored to
        // when there was none.
        await admin.GotoAsync("Admin/appearance-customizations");
        await ActAsync(admin, "site-colors", "History");
        await RemoveLiveAsync(admin);
        await ExpectDraftNeedsItAsync(admin);
        await CheckAsync(admin, "appearance-remove-refused");
        await CloseMessagesAsync(admin);
        await admin.Page.Locator(".item").Last.GetByRole(AriaRole.Link, new() { Name = "View" }).ClickAsync();
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await ConfirmAsync(admin);
        await ExpectDraftNeedsItAsync(admin);
        await CheckAsync(admin, "appearance-restore-refused");

        // Act: without the change in the draft, it can.
        await admin.GotoAsync("Admin/appearance-customizations");
        await ActAsync(admin, TemplateName, "Drop from draft");
        await ConfirmAsync(admin);
        await ActAsync(admin, "site-colors", "History");
        await RemoveLiveAsync(admin);

        // Assert
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Removed");

        static string Design(string title) => $"{{% style name: \"site-colors\" %}}<h1 class=\"designed\">{title}</h1>";

        // The page says that the item was changed, keeps what was typed and saves nothing.
        static async Task SaveAfterAnotherSaveAsync(SitePage admin, string name, string elsewhere, string here)
        {
            await ActAsync(admin, name, "Edit");
            await SaveElsewhereAsync(admin, elsewhere);
            await TypeAsync(admin, here);
            await SaveAsync(admin);
            await Expect(admin.Page.Locator(".validation-summary-errors")).ToContainTextAsync($"'{name}' was changed on the site or in your draft after you opened this page.");
            await Expect(admin.Page.Locator("textarea[name$='Content']")).ToHaveValueAsync(here);
        }

        // Sends the open form with another text and stays on the page, as saving it in a second tab would. The tests keep
        // to one tab, because more of them can lock the tenant's SQLite database.
        static async Task SaveElsewhereAsync(SitePage admin, string text)
        {
            var landedOn = await admin.Page.EvaluateAsync<string>(
                """
                async text => {
                    const content = document.querySelector("textarea[name$='Content']");
                    const data = new FormData(content.form);
                    data.set(content.name, text);
                    data.set('submit', 'Save');

                    // Reading it to the end keeps the browser from reporting it as aborted when the page is left.
                    const response = await fetch(content.form.action, { method: 'POST', body: data });
                    await response.text();

                    return response.url;
                }
                """,
                text);

            Assert.EndsWith("/Admin/appearance-customizations", landedOn, StringComparison.OrdinalIgnoreCase);
        }

        static async Task RemoveLiveAsync(SitePage admin)
        {
            await CloseMessagesAsync(admin);
            await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true }).ClickAsync();
            await ConfirmAsync(admin);
        }

        static async Task ExpectDraftNeedsItAsync(SitePage admin)
        {
            await Expect(admin.Page.Locator(".oc-notify-toast-container .toast.show")).ToContainTextAsync($"Your draft needs what is live now. The template '{TemplateName}' in your draft asks for the stylesheet 'site-colors'. Edit that template so it no longer asks for it, or drop it from your draft first.");
            await Expect(admin.Page.Locator(".item")).ToHaveCountAsync(2);
        }
    }

    private async Task<TestTenant> CreateTenantAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, ThemeDesignerConstants.Features.ThemeDesigner, OrchardCoreFeatureIds.AdminTemplates]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        return tenant;
    }

    // Opens the site as someone who is not signed in, then goes back to where the designer was. It is the designer's own
    // tab, because more of them can lock the tenant's SQLite database.
    private static async Task AsVisitorAsync(SitePage admin, Func<Task> look)
    {
        // Leaving a page that still loads would cut off its requests.
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var address = admin.Page.Url;
        var cookies = await admin.Context.CookiesAsync();
        var problems = admin.Problems.Count;

        await admin.Context.ClearCookiesAsync();
        await admin.GotoAsync("");
        await look();
        Assert.Empty(admin.Problems.Skip(problems));

        await admin.Context.ClearCookiesAsync();
        await admin.Context.AddCookiesAsync(cookies.Select(cookie => new Cookie
        {
            Name = cookie.Name,
            Value = cookie.Value,
            Domain = cookie.Domain,
            Path = cookie.Path,
            Expires = cookie.Expires,
            HttpOnly = cookie.HttpOnly,
            Secure = cookie.Secure,
            SameSite = cookie.SameSite,
        }));
        await admin.GotoAsync(address);
    }

    // A notification covers the buttons at the top of the page until it is closed.
    private static async Task CloseMessagesAsync(SitePage admin)
    {
        var messages = admin.Page.Locator(".oc-notify-toast-container .toast.show");

        while (await messages.CountAsync() is var count && count > 0)
        {
            await messages.First.Locator(".btn-close").ClickAsync();
            await Expect(messages).ToHaveCountAsync(count - 1);
        }
    }

    private static ILocator Row(SitePage admin, string name)
        => admin.Page.Locator(".item").Filter(new() { Has = admin.Page.GetByRole(AriaRole.Link, new() { Name = name, Exact = true }) });

    private static async Task AddAsync(SitePage admin, string kind)
    {
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await admin.Page.Locator(".dropdown-menu.show").GetByText(kind, new() { Exact = true }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // The buttons of a row are in its menu on a phone, or when the site shows them there.
    private static async Task ActAsync(SitePage admin, string name, string action)
    {
        await CloseMessagesAsync(admin);
        var button = Row(admin, name).GetByRole(AriaRole.Link, new() { Name = action, Exact = true }).First;

        if (!await button.IsVisibleAsync())
        {
            await Row(admin, name).Locator("[data-bs-toggle='dropdown']:visible").First.ClickAsync();
            button = admin.Page.Locator(".dropdown-menu.show").GetByText(action, new() { Exact = true });
        }

        await button.ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // The code editors are Monaco, which keeps a hidden text area up to date.
    private static async Task TypeAsync(SitePage admin, string text)
    {
        await Expect(admin.Page.Locator(".monaco-editor").First).ToBeVisibleAsync();
        await admin.Page.EvaluateAsync("text => window.__orchardCoreMonacoReady.then(monaco => monaco.editor.getEditors()[0].setValue(text))", text);
    }

    private static async Task SaveAsync(SitePage admin)
    {
        await admin.Page.Locator(".action-bar-bottom button[value='Save']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task ClickAsync(SitePage admin, string selector)
    {
        await admin.Page.Locator(selector).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task ConfirmAsync(SitePage admin)
    {
        await admin.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string screenshot, string[] upstream = null)
    {
        await page.ScreenshotAsync(screenshot);
        PageAssert.NoFindings(screenshot, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), upstream);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);
}
