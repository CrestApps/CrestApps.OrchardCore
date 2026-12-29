using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
/// overwriting a newer edit, and goes back to an earlier version and to the theme's own file.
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

    private static readonly string[] _fileFilters =
    [
        "focus-visible: button \"For the front end\":",
        "focus-visible: button \"All files\":",
        "focus-visible: button \"CrestApps Theme (active)\":",
    ];

    // Monaco draws the caret itself, on top of the text area it types in.
    private static readonly string[] _codeEditor = ["focus-visible: textarea \"{% style name:"];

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
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, ThemeDesignerConstants.Features.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        // Orchard Core's setup recipes turn its own template pages on, which the Theme Designer doesn't need.
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "WithoutTemplatePages",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "feature", ["disable"] = new JsonArray("OrchardCore.Templates") }),
        });

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: add a stylesheet from the empty list.
        await admin.GotoAsync("Admin/appearance-customizations");
        await Expect(admin.Page.GetByText("Nothing here!")).ToBeVisibleAsync();

        // Assert: the menu has one entry for templates, which stays on one line while it is selected.
        var menuItem = admin.Page.Locator("#ta-left-sidebar a[href$='/Admin/appearance-customizations']");
        await Expect(menuItem).ToContainTextAsync("Customizations");
        await Expect(admin.Page.Locator("#ta-left-sidebar a[href*='/Admin/Templates']")).ToHaveCountAsync(0);

        if (await menuItem.IsVisibleAsync())
        {
            Assert.Equal(1, await menuItem.Locator(".title").EvaluateAsync<int>(
                "title => { const range = document.createRange(); range.selectNodeContents(title); return new Set([...range.getClientRects()].map(line => Math.round(line.top))).size; }"));
        }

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
        await visitor.GotoAsync("");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveCountAsync(0);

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
        await visitor.GotoAsync("");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveTextAsync("First design");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveCSSAsync("color", "rgb(1, 2, 3)");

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
        await visitor.GotoAsync("");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveTextAsync("Second design");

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
        await visitor.GotoAsync("");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveTextAsync("First design");

        // Act: go back to the theme's own file.
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Use the theme's own file" }).ClickAsync();
        await ConfirmAsync(admin);
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Removed");
        await visitor.GotoAsync("");
        await Expect(visitor.Page.Locator("h1.designed")).ToHaveCountAsync(0);
        await Expect(visitor.Page.GetByText("Find your next trail")).ToBeVisibleAsync();
        Assert.Empty(visitor.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_StartsFromAThemesFileRenamesAndActsOnSeveral(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, [.. SampleSite.Features, ThemeDesignerConstants.Features.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: find a Liquid file of a theme that isn't active.
        await admin.GotoAsync("Admin/appearance-customizations");
        await AddAsync(admin, "From a theme or feature");
        await CheckAsync(admin, "appearance-files", _fileFilters);
        await admin.GotoAsync("Admin/appearance-customizations/files?kind=SiteTemplate&place=Theme:TheBlogTheme&show=Liquid&search=Content__Article");
        await Expect(Row(admin, "Content__Article")).ToContainTextAsync("Not in use");
        await Row(admin, "Content__Article").GetByRole(AriaRole.Link, new() { Name = "Content__Article", Exact = true }).ClickAsync();
        await Expect(admin.Page.Locator("pre code")).ToContainTextAsync("Model.ContentItem");
        await CheckAsync(admin, "appearance-file");

        // Act: start a template from it, under the shape's own name.
        await ClickAsync(admin, ".action-bar-bottom a.btn-primary");
        await Expect(admin.Page.Locator("#Name")).ToHaveValueAsync("Content__Article");
        await Expect(admin.Page.Locator("#Content")).ToHaveValueAsync(new Regex("Model.ContentItem"));
        await Expect(admin.Page.Locator(".monaco-editor").First).ToBeVisibleAsync();
        await SaveAsync(admin);
        await Expect(Row(admin, "Content__Article")).ToContainTextAsync("Added in your draft");

        // Act: give it another name, and add a second one.
        await ActAsync(admin, "Content__Article", "Edit");
        await admin.Page.Locator("#Name").FillAsync("Content__Story");
        await SaveAsync(admin);
        await Expect(Row(admin, "Content__Story")).ToContainTextAsync("Added in your draft");
        await Expect(Row(admin, "Content__Article")).ToHaveCountAsync(0);
        await AddAsync(admin, "Front-end template");
        await admin.Page.Locator("#Name").FillAsync("Content__News");
        await TypeAsync(admin, "<p>News</p>");
        await SaveAsync(admin);

        // Act: publish both together.
        await ActOnAllAsync(admin, "Publish");
        await Expect(admin.Page.Locator("main")).ToContainTextAsync("Content__Story");
        await Expect(admin.Page.Locator("main")).ToContainTextAsync("Content__News");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(Row(admin, "Content__Story")).ToContainTextAsync("Live");
        await Expect(Row(admin, "Content__News")).ToContainTextAsync("Live");

        // Act: remove both in the draft, then think again.
        await ActOnAllAsync(admin, "Remove");
        await Expect(Row(admin, "Content__Story")).ToContainTextAsync("Removed in your draft");
        await Expect(Row(admin, "Content__News")).ToContainTextAsync("Removed in your draft");
        await ActOnAllAsync(admin, "Drop from draft");

        // Assert
        await Expect(Row(admin, "Content__Story")).Not.ToContainTextAsync("Removed in your draft");
        await Expect(admin.Page.Locator("[data-appearance-draft-summary]")).ToHaveCountAsync(0);
    }

    private static async Task ActOnAllAsync(SitePage admin, string action)
    {
        await CloseMessagesAsync(admin);
        await admin.Page.Locator("#select-all").CheckAsync();
        await admin.Page.Locator("#actions [data-bs-toggle='dropdown']").ClickAsync();
        await admin.Page.Locator(".dropdown-menu.show").GetByText(action, new() { Exact = true }).ClickAsync();
        await ConfirmAsync(admin);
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

    private static Task SaveAsync(SitePage admin)
        => ClickAsync(admin, ".action-bar-bottom button[value='Save']");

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
