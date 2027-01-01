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
/// The appearance and styling pages end to end: a designer fills a profile from the 'Add' dialog, is stopped from saving a
/// template that would break the site, publishes the profile as a whole, keeps a second one for the holidays next to
/// it, switches visitors between the two, and goes back to earlier versions of a profile and of one item. With the layers
/// feature, a designer also says what shows in the zones of the layout, and where.
/// </summary>
public sealed class AppearanceAndStylingJourneyTests
{
    private const string Profiles = "Admin/appearance-and-styling";
    private const string Layers = "Admin/design/layers";
    private const string TemplateName = "Content__Page";

    // The list's filters are Orchard Core's select picker, whose style sheet takes the focus outline away.
    private static readonly string[] _filters =
    [
        "focus-visible: button \"All types\":",
        "focus-visible: button \"Everything\":",
    ];

    private static readonly string[] _takenOutFilters =
    [
        "focus-visible: button \"All types\":",
        "focus-visible: button \"Taken out\":",
    ];

    private static readonly string[] _fileFilters =
    [
        "focus-visible: button \"For the front end\":",
        "focus-visible: button \"All files\":",
        "focus-visible: button \"CrestApps Theme (active)\":",
    ];

    // Monaco draws the caret itself, on top of the text area it types in.
    private static readonly string[] _codeEditor = ["focus-visible: textarea \"{% style name:"];
    private static readonly string[] _comparison = ["focus-visible: textarea"];
    private static readonly string[] _staleTemplateEditor = ["focus-visible: textarea \"<p>Typed here"];
    private static readonly string[] _staleStylesheetEditor = ["focus-visible: textarea \".designed {"];

    private readonly SiteFixture _site;

    public AppearanceAndStylingJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_KeepsTwoProfilesAndSwitchesBetweenThem(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, ThemeDesignerFeatures.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        // Orchard Core's setup recipes turn its own template pages on, which the Theme Designer doesn't need.
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "WithoutTemplatePages",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "feature", ["disable"] = new JsonArray("OrchardCore.Templates") }),
        });

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync(Profiles);
        await Expect(admin.Page.GetByText("Nothing here!")).ToBeVisibleAsync();

        // Assert: the menu has one entry for templates, which stays on one line while it is selected.
        var menuItem = admin.Page.Locator("#ta-left-sidebar a[href$='/Admin/appearance-and-styling']");
        await Expect(menuItem).ToContainTextAsync("Appearance and styling");
        await Expect(admin.Page.Locator("#ta-left-sidebar a[href*='/Admin/Templates']")).ToHaveCountAsync(0);

        if (await menuItem.IsVisibleAsync())
        {
            Assert.Equal(1, await menuItem.Locator(".title").EvaluateAsync<int>(
                "title => { const range = document.createRange(); range.selectNodeContents(title); return new Set([...range.getClientRects()].map(line => Math.round(line.top))).size; }"));
        }

        await CheckAsync(admin, "appearance-empty");

        // Act: add a profile, and a stylesheet from its 'Add' dialog.
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add profile", Exact = true }).ClickAsync();
        await admin.Page.Locator("#modalAddThemeProfile.show").GetByRole(AriaRole.Link, new() { Name = "Add an empty profile", Exact = true }).ClickAsync();
        await admin.Page.Locator("#Name").FillAsync("Standard");
        await CheckAsync(admin, "appearance-add-profile");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await Expect(admin.Page.Locator("#modalAddThemeProfileItem.show [data-appearance-source]")).ToHaveCountAsync(4);
        await WaitForDialogAsync(admin);
        await CheckAsync(admin, "appearance-add-dialog");
        await admin.Page.Locator("#modalAddThemeProfileItem").GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(admin.Page.Locator("#modalAddThemeProfileItem")).ToBeHiddenAsync();
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("site-colors");
        await TypeAsync(admin, ".designed { color: rgb(1, 2, 3); }");
        await SaveAsync(admin);
        await Expect(Row(admin, "site-colors")).ToContainTextAsync("Front end, every page");

        // Act: a template that asks for a stylesheet nothing defines would fail every page, so it is not saved.
        await AddAsync(admin, "Front-end template");
        await AssertKeyboardLeavesTheEditorAsync(admin);
        await admin.Page.Locator("#Name").FillAsync(TemplateName);
        await TypeAsync(admin, "{% style name: \"site-colours\" %}<h1 class=\"designed\">Standard design</h1>");
        await SaveAsync(admin);
        await Expect(admin.Page.Locator(".validation-summary-errors")).ToContainTextAsync("site-colours");
        await CheckAsync(admin, "appearance-template-refused", _codeEditor);

        // Act: with the right name it is, and the designer looks at the profile before anyone else does.
        await TypeAsync(admin, "{% style name: \"site-colors\" %}<h1 class=\"designed\">Standard design</h1>");
        await SaveAsync(admin);
        await Expect(Row(admin, TemplateName)).ToBeVisibleAsync();
        await PreviewAsync(admin, admin.Page.GetByRole(AriaRole.Button, new() { Name = "Preview", Exact = true }), "Standard");
        await Expect(Summary(admin)).ToContainTextAsync("You preview it while you browse");
        await CheckAsync(admin, "appearance-profile", _filters);
        await admin.GotoAsync("");
        await Expect(admin.Page.Locator("h1.designed")).ToHaveCSSAsync("color", "rgb(1, 2, 3)");
        await Expect(admin.Page.Locator("[data-appearance-preview-bar]")).ToContainTextAsync("Standard");
        await admin.Page.Locator("[data-appearance-preview-bar] a").FocusAsync();
        await admin.Page.Keyboard.PressAsync("Tab");
        await Expect(admin.Page.Locator("[data-appearance-preview-bar] button")).ToBeFocusedAsync();
        await Expect(admin.Page.Locator("[data-appearance-preview-bar] button")).ToHaveCSSAsync("outline-style", "solid");
        await CheckAsync(admin, "appearance-preview-bar");
        await AssertVisitorSeesAsync(admin, null);

        // Assert: nothing publishes a single item.
        await admin.GotoAsync(Profiles);
        await PreviewAsync(admin, Row(admin, "Standard").GetByRole(AriaRole.Button, new() { Name = "Preview", Exact = true }), "Standard");
        await Expect(Row(admin, "Standard")).ToContainTextAsync("You preview it");
        await OpenAsync(admin, "Standard");
        await Expect(Row(admin, TemplateName).GetByText("Publish", new() { Exact = true })).ToHaveCountAsync(0);

        // Act: publish the profile as a whole.
        await PublishAsync(admin, screenshot: "appearance-publish");
        await AssertDesignerSeesAsync(admin, "Standard design");
        await AssertVisitorSeesAsync(admin, "Standard design", async () => await Expect(admin.Page.Locator("h1.designed")).ToHaveCSSAsync("color", "rgb(1, 2, 3)"));

        // Act: keep a second look for the holidays, made from the first.
        await admin.GotoAsync(Profiles);
        await ActAsync(admin, "Standard", "Duplicate");
        await admin.Page.Locator("#Name").FillAsync("Holiday");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await ActAsync(admin, TemplateName, "Edit");
        await TypeAsync(admin, "<h1 class=\"designed\">Holiday design</h1>");
        await SaveAsync(admin);
        await AssertVisitorSeesAsync(admin, "Standard design");
        await admin.GotoAsync(Profiles);
        await Expect(Row(admin, "Standard")).ToContainTextAsync("Published");
        await Expect(Row(admin, "Holiday")).ToContainTextAsync("Not published");
        await CheckAsync(admin, "appearance-profiles");

        // Act: switch to the holidays, and back.
        await OpenAsync(admin, "Holiday");
        await PublishAsync(admin, "Holiday", "appearance-publish-other", takesDown: "Standard");
        await AssertVisitorSeesAsync(admin, "Holiday design");
        await admin.GotoAsync(Profiles);
        await PublishAsync(admin, takesDown: "Holiday");
        await AssertVisitorSeesAsync(admin, "Standard design");

        // Act: change the published profile, and roll the item back from its history.
        await ActAsync(admin, TemplateName, "Edit");
        await TypeAsync(admin, "<h1 class=\"designed\">Second design</h1>");
        await SaveAsync(admin);
        await Expect(Row(admin, TemplateName)).ToContainTextAsync("Changed since published");
        await AssertVisitorSeesAsync(admin, "Standard design");
        await ActAsync(admin, TemplateName, "Compare");
        await Expect(admin.Page.Locator("#appearance-source-diff .monaco-diff-editor")).ToContainTextAsync("Second");
        await Expect(admin.Page.Locator("#appearance-source-diff").Locator(".char-insert, .line-insert").First).ToBeVisibleAsync();
        await CheckAsync(admin, "appearance-compare", _comparison);
        await admin.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await PublishAsync(admin);
        await AssertVisitorSeesAsync(admin, "Second design");
        await ActAsync(admin, TemplateName, "History");
        await Expect(admin.Page.Locator(".item")).ToHaveCountAsync(2);
        await CheckAsync(admin, "appearance-history");
        var recordedAt = (await admin.Page.Locator(".item").Nth(1).GetByRole(AriaRole.Link).First.InnerTextAsync()).Trim();
        await admin.Page.Locator(".item").Nth(1).GetByRole(AriaRole.Link).First.ClickAsync();

        // The list and the version show the same time, in the site's time zone.
        await Expect(admin.Page.GetByText("Saved " + recordedAt)).ToBeVisibleAsync();
        await CheckAsync(admin, "appearance-item-version", _comparison);
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Rolled back");
        await AssertVisitorSeesAsync(admin, "Second design");

        // Act: go back to the first published version of the whole profile, after adding something nobody published yet.
        await admin.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("late-extras");
        await TypeAsync(admin, ".late { color: rgb(4, 5, 6); }");
        await SaveAsync(admin);
        await Expect(Row(admin, "late-extras")).ToBeVisibleAsync();
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Published versions" }).ClickAsync();
        await Expect(admin.Page.Locator(".item")).ToHaveCountAsync(3);
        await CheckAsync(admin, "appearance-versions");

        // The template was rolled back, so it is like the first version and unlike the newest.
        await admin.Page.Locator(".item").First.GetByRole(AriaRole.Link).First.ClickAsync();
        await Expect(admin.Page.Locator(".item").Filter(new() { HasText = TemplateName })).ToContainTextAsync("Different now");
        await admin.Page.GoBackAsync();
        await admin.Page.Locator(".item").Last.GetByRole(AriaRole.Link).First.ClickAsync();
        await Expect(admin.Page.Locator(".item").Filter(new() { HasText = TemplateName })).ToContainTextAsync("Same now");
        await Expect(admin.Page.Locator(".item").Filter(new() { HasText = "site-colors" })).ToContainTextAsync("Same now");
        await CheckAsync(admin, "appearance-version");
        await ClickButtonAsync(admin, "Restore the profile");
        await ConfirmAsync(admin);
        await Expect(Row(admin, TemplateName)).ToBeVisibleAsync();
        await Expect(Row(admin, "late-extras")).ToHaveCountAsync(0);
        await AssertVisitorSeesAsync(admin, "Second design");

        // Act: what the restore took out is taken back from its history, also when its name is in use again by then.
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("late-extras");
        await TypeAsync(admin, ".late { color: rgb(7, 8, 9); }");
        await SaveAsync(admin);
        await Expect(Row(admin, "late-extras")).ToBeVisibleAsync();
        await admin.Page.GotoAsync(admin.Page.Url + "?show=TakenOut");
        await Expect(Row(admin, "late-extras")).ToContainTextAsync("Taken out");
        await Expect(admin.Page.Locator("[data-list-management] input[type='checkbox']")).ToHaveCountAsync(0);
        await CheckAsync(admin, "appearance-taken-out", _takenOutFilters);
        await ActAsync(admin, "late-extras", "History");
        await Expect(admin.Page.GetByText("The profile doesn't have this item any more.")).ToContainTextAsync("The profile has another 'late-extras' now");
        await CheckAsync(admin, "appearance-taken-out-history");
        await admin.Page.Locator(".item").First.GetByRole(AriaRole.Link).First.ClickAsync();
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Rolled back");
        await admin.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await Expect(Row(admin, "late-extras")).ToHaveCountAsync(1);

        // Act: this time everyone gets the first version at once.
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Published versions" }).ClickAsync();
        await admin.Page.Locator(".item").Last.GetByRole(AriaRole.Link).First.ClickAsync();
        var restore = admin.Page.Locator(".action-bar-bottom button[name='publish']");

        // On a phone the button is in the menu of the action bar.
        if (!await restore.IsVisibleAsync())
        {
            await admin.Page.Locator(".action-bar-menu-toggle").ClickAsync();
        }

        await restore.ClickAsync();
        await ConfirmAsync(admin);
        await Expect(Row(admin, "Standard")).ToContainTextAsync("Published");
        await AssertVisitorSeesAsync(admin, "Standard design");

        // Act: show the theme as it is, also to the designer, who previews the profile until then.
        await ActAsync(admin, "Standard", "Preview");
        await Expect(Row(admin, "Standard")).ToContainTextAsync("You preview it");
        await ActAsync(admin, "Standard", "Unpublish");
        await ConfirmAsync(admin);
        await Expect(Row(admin, "Standard")).ToContainTextAsync("Not published");
        await AssertDesignerSeesAsync(admin, null);
        await AssertVisitorSeesAsync(admin, null, async () => await Expect(admin.Page.GetByText("Find your next trail")).ToBeVisibleAsync());
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_StartsWithAStarterDesign_ChangesIt_AndKeepsWhatItReplaces(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, ThemeDesignerFeatures.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());
        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: choose a design for a new profile.
        await admin.GotoAsync(Profiles);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add profile", Exact = true }).ClickAsync();
        var dialog = admin.Page.Locator("#modalAddThemeProfile.show");
        await Expect(dialog.Locator("[data-appearance-design]")).ToHaveCountAsync(4);
        await Expect(dialog.Locator("img").First).ToHaveJSPropertyAsync("complete", true);
        Assert.All(await dialog.Locator("img").EvaluateAllAsync<int[]>("images => images.map(image => image.naturalWidth)"), width => Assert.True(width > 0, "A picture of a design is missing."));
        await WaitForDialogAsync(admin);
        await CheckAsync(admin, "appearance-starter-dialog");
        await dialog.GetByRole(AriaRole.Link, new() { Name = "Add Meridian", Exact = true }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(admin, "appearance-starter-add");

        // A value that can't be used is named, and what was typed stays.
        await admin.Page.Locator("#Name").FillAsync("Standard");
        await admin.Page.Locator("#Values_heroText").FillAsync("Bookkeeping for <small> shops");
        await admin.Page.Locator("#Values_heroLink").FillAsync("javascript:alert(1)");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator(".validation-summary-errors li")).ToHaveCountAsync(1);
        await Expect(admin.Page.Locator(".validation-summary-errors li")).ToContainTextAsync("Address of the main button takes");
        var wrong = admin.Page.Locator("#Values_heroLink");
        await Expect(wrong).ToBeFocusedAsync();
        await Expect(wrong).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(admin.Page.Locator("[data-starter-design-error]")).ToHaveCountAsync(1);
        await Expect(admin.Page.Locator("#Values_heroText")).ToHaveValueAsync("Bookkeeping for <small> shops");
        await CheckAsync(admin, "appearance-starter-refused");
        await admin.Page.Locator("#Values_heroLink").FillAsync("~/about");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(Row(admin, "Content")).ToBeVisibleAsync();
        await CloseMessagesAsync(admin);
        await CheckAsync(admin, "appearance-starter-profile", _filters);

        // Act: its values are changed from the profile's own page.
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Change design", Exact = true }).ClickAsync();
        await Assertions.Expect(admin.Page).ToHaveTitleAsync(new Regex("Change the design of"));
        await Expect(admin.Page.Locator("#Values_heroLink")).ToHaveValueAsync("~/about");
        await ClickAsync(admin, ".action-bar-bottom a.cancel");

        // Act: change a template by hand, then put another design in the same profile.
        await ActAsync(admin, "HttpError__NotFound", "Edit");
        await TypeAsync(admin, "<h1>Lost and found</h1>");
        await SaveAsync(admin);
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await WaitForDialogAsync(admin);
        await Expect(admin.Page.GetByRole(AriaRole.Link, new() { Name = "Change design Meridian", Exact = true })).ToBeVisibleAsync();
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Apply Marquee", Exact = true }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(admin.Page.Locator("form:has(.action-bar-bottom)")).ToContainTextAsync("HttpError__NotFound");
        await Expect(admin.Page.Locator(".breadcrumb").GetByRole(AriaRole.Link, new() { Name = "Standard", Exact = true })).ToBeVisibleAsync();
        await Expect(admin.Page.Locator("#Values_heroText")).ToHaveValueAsync("Bookkeeping for <small> shops");
        await admin.Page.GetByLabel("Replace them", new() { Exact = true }).CheckAsync();
        await CheckAsync(admin, "appearance-starter-replace");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");

        // Assert: what was replaced is in the history of the item, and comes back.
        await ActAsync(admin, "HttpError__NotFound", "History");
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Starter design");
        await CheckAsync(admin, "appearance-starter-history");
        await admin.Page.Locator(".item").Nth(1).GetByRole(AriaRole.Link).First.ClickAsync();
        await Expect(admin.Page.Locator("#appearance-source-diff").GetByText("Lost and found")).ToBeVisibleAsync();
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator(".item").First).ToContainTextAsync("Rolled back");
        await AssertVisitorSeesAsync(admin, null);
        Assert.Empty(admin.Problems);
    }

    // The Agency site draws its home page with a template of its own: its sections, the links of its menu and its contact form.
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_OnASiteWithAHomePageTemplate_KeepsItOrHasTheDesignReplaceIt(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync("Agency", ThemeDesignerFeatures.Layers);
        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync("");
        var sections = await admin.Page.Locator("section[id]").CountAsync();
        Assert.True(sections > 3, "The Agency site has no sections on its home page.");

        // Act: the page names the template and asks, before it applies anything.
        await admin.GotoAsync($"{Profiles}/add-profile/hearth");
        await Expect(admin.Page.Locator("[data-starter-design-site-templates]")).ToContainTextAsync("Content__LandingPage");
        await CheckAsync(admin, "appearance-starter-site-templates");
        await admin.Page.Locator("#KeepSiteTemplates_true").CheckAsync();
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "are kept" })).ToContainTextAsync("Content__LandingPage");
        await CloseMessagesAsync(admin);
        await PreviewAsync(admin, admin.Page.GetByRole(AriaRole.Button, new() { Name = "Preview", Exact = true }), "Hearth");
        await CloseMessagesAsync(admin);
        var profile = admin.Page.Url;

        // Assert
        await admin.GotoAsync("");
        await Expect(admin.Page.Locator(".sd-header")).ToBeVisibleAsync();
        await Expect(admin.Page.Locator("section[id]")).ToHaveCountAsync(sections);
        await admin.ScreenshotAsync("appearance-starter-agency-kept");

        // Act
        await admin.Page.GotoAsync(profile);
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Change design", Exact = true }).ClickAsync();
        await Expect(admin.Page.Locator("#KeepSiteTemplates_true")).ToBeCheckedAsync();
        await admin.Page.Locator("#KeepSiteTemplates_false").CheckAsync();
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await CloseMessagesAsync(admin);
        await admin.Page.GotoAsync(profile + "/publish");
        await Expect(admin.Page.Locator("[data-appearance-publish-changes]")).ToContainTextAsync("added, in place of the site's own");
        await CheckAsync(admin, "appearance-publish-site-templates");

        // Assert
        await admin.GotoAsync("");
        await Expect(admin.Page.Locator("section[id]")).ToHaveCountAsync(0);
        Assert.Empty(admin.Problems);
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

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, [.. SampleSite.Features, ThemeDesignerFeatures.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());

        // The site has a template of its own, made outside the profiles.
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            await services.GetRequiredService<TemplatesManager>().UpdateTemplateAsync("Content__Imported", new Template { Content = "<p>Imported</p>" });

            return true;
        });

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync(Profiles + "/add-profile");
        await admin.Page.Locator("#Name").FillAsync("Standard");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        var profile = new Uri(admin.Page.Url).AbsolutePath.TrimStart('/');
        profile = profile[profile.IndexOf("Admin/", StringComparison.Ordinal)..];

        // Act: find a Liquid file of a theme that isn't active.
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await admin.Page.Locator("[data-appearance-source='SiteTemplate']").GetByRole(AriaRole.Link, new() { Name = "From a theme" }).ClickAsync();
        await CheckAsync(admin, "appearance-files", _fileFilters);
        await admin.GotoAsync(profile + "/files?scope=Site&place=Theme:TheBlogTheme&show=Liquid&search=Content__Article");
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
        await Expect(Row(admin, "Content__Article")).ToBeVisibleAsync();

        // Act: give it another name, and add a second one.
        await ActAsync(admin, "Content__Article", "Edit");
        await admin.Page.Locator("#Name").FillAsync("Content__Story");
        await SaveAsync(admin);
        await Expect(Row(admin, "Content__Story")).ToBeVisibleAsync();
        await Expect(Row(admin, "Content__Article")).ToHaveCountAsync(0);
        await AddAsync(admin, "Front-end template");
        await admin.Page.Locator("#Name").FillAsync("Content__News");
        await TypeAsync(admin, "<p>News</p>");
        await SaveAsync(admin);

        // Act: a template, then a stylesheet, is saved elsewhere while its page is open.
        await SaveAfterAnotherSaveAsync(admin, "Content__News", "<p>Saved elsewhere</p>", "<p>Typed here</p>", "appearance-stale-template", _staleTemplateEditor);
        await AddAsync(admin, "Stylesheet");
        await admin.Page.Locator("input[name$='Name']").First.FillAsync("site-colors");
        await TypeAsync(admin, ".designed { color: rgb(1, 2, 3); }");
        await SaveAsync(admin);
        await SaveAfterAnotherSaveAsync(admin, "site-colors", ".designed { color: rgb(4, 5, 6); }", ".designed { color: rgb(7, 8, 9); }", "appearance-stale-stylesheet", _staleStylesheetEditor);

        // Act: look at the site's own template, and bring it into the profile.
        await Expect(Row(admin, "Content__Imported")).ToContainTextAsync("The site's own");
        await ActAsync(admin, "Content__Imported", "View");
        await CheckAsync(admin, "appearance-site-item");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Copy into the profile" }).ClickAsync();
        await Expect(admin.Page.Locator("#Name")).ToHaveValueAsync("Content__Imported");
        await ClickAsync(admin, ".action-bar-bottom a.cancel");
        await Expect(Row(admin, "Content__Imported")).ToContainTextAsync("Replaces the site's own");
        await PublishAsync(admin);

        // Act: take everything out of the profile, then think again.
        await ActOnAllAsync(admin, "Take out of the profile");
        await Expect(Row(admin, "Content__Story")).ToHaveCountAsync(0);
        await Expect(Row(admin, "Content__News")).ToHaveCountAsync(0);
        await Expect(Summary(admin)).ToContainTextAsync("It has changes since");
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Undo changes" }).ClickAsync();
        await ConfirmAsync(admin);

        // Assert
        await Expect(Row(admin, "Content__Story")).ToBeVisibleAsync();
        await Expect(Row(admin, "Content__News")).ToBeVisibleAsync();
        await Expect(Summary(admin)).Not.ToContainTextAsync("It has changes since");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Designer_PutsWidgetsInTheLayersOfTheSite(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, "OrchardCore.ContentFields", ThemeDesignerFeatures.Layers]);
        await _site.Host.RunRecipeAsync(tenant.Name, SampleSite.CreateRecipe());
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "WidgetType",
            ["steps"] = new JsonArray(JsonNode.Parse("""
                {
                  "name": "ContentDefinition",
                  "ContentTypes": [{
                    "Name": "Notice", "DisplayName": "Notice", "Settings": { "ContentTypeSettings": { "Stereotype": "Widget" } },
                    "ContentTypePartDefinitionRecords": [{ "PartName": "Notice", "Name": "Notice", "Settings": {} }]
                  }],
                  "ContentParts": [{
                    "Name": "Notice", "Settings": {},
                    "ContentPartFieldDefinitionRecords": [{ "FieldName": "TextField", "Name": "Message", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Message" } } }]
                  }]
                }
                """)),
        });

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await admin.GotoAsync(Profiles + "/add-profile");
        await admin.Page.Locator("#Name").FillAsync("Holiday");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");

        // Act: a widget needs a layer, so its editor leads to one, and back.
        await StartWidgetAsync(admin);
        await CheckAsync(admin, "appearance-widget-without-layers");
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Add a layer first" }).ClickAsync();
        await AddLayerAsync(admin, "Every page", "BooleanCondition", "label:text-is('True')", "appearance-layer");
        await Expect(admin.Page.Locator("#Layer option")).ToHaveCountAsync(2);

        // Act: add one from the page of the layers.
        await admin.GotoAsync(Layers);
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Add layer", Exact = true }).ClickAsync();
        await AddLayerAsync(admin, "Home page", "HomepageCondition", "label:text-is('Is homepage')");
        await Expect(Row(admin, "Home page")).ToContainTextAsync("1 condition");
        await admin.GotoAsync(Profiles);
        await OpenAsync(admin, "Holiday");

        // Act: put a widget in the footer, first without its layer.
        await AddWidgetAsync(admin, "Footer", "Opening hours", "Closed on New Year's Day", layer: null);
        await Expect(admin.Page.Locator(".validation-summary-errors")).ToContainTextAsync("Choose the layer the widget is in.");
        await Expect(admin.Page.Locator("#Zone")).ToHaveValueAsync("Footer");
        await Expect(admin.Page.GetByText("Save draft")).ToHaveCountAsync(0);
        await admin.Page.Locator("#Layer").SelectOptionAsync("Every page");
        await CheckAsync(admin, "appearance-widget");
        await SaveAsync(admin);

        // Act: the next ones without an order go after it, and the list has them as a page shows them.
        await admin.GotoAsync(new Uri(admin.Page.Url).AbsolutePath + "?kind=Widget");
        await AddWidgetAsync(admin, "Footer", "Welcome", "Welcome", layer: "Home page");
        await AssertWidgetsAsync(admin, "Opening hours", "Welcome");
        await Expect(Row(admin, "Opening hours")).ToContainTextAsync("Footer, order 0");
        await Expect(Row(admin, "Opening hours")).ToContainTextAsync("Every page");
        await Expect(Row(admin, "Welcome")).ToContainTextAsync("Footer, order 1");
        await AssertNoticesAsync(admin, string.Empty);

        await CheckAsync(admin, "appearance-widgets");

        // Act: publish them with the profile.
        await PublishAsync(admin, "Holiday", contains: "Opening hours");
        await AssertNoticesAsync(admin, string.Empty, "Closed on New Year's Day", "Welcome");
        await AssertNoticesAsync(admin, "Login", "Closed on New Year's Day");
        await AsVisitorAsync(admin, "Login", () => admin.ScreenshotAsync("appearance-widget-visitor"));

        // Act: put the second widget before the first. The list stays as it was filtered.
        await admin.GotoAsync(new Uri(admin.Page.Url).AbsolutePath + "?kind=Widget");
        await ActAsync(admin, "Welcome", "Edit");
        await admin.Page.Locator("#Position").FillAsync("-1");
        await SaveAsync(admin);
        Assert.EndsWith("?kind=Widget", admin.Page.Url);
        await AssertWidgetsAsync(admin, "Welcome", "Opening hours");
        await Expect(Row(admin, "Welcome")).ToContainTextAsync("Changed since published");
        await Expect(Summary(admin)).ToContainTextAsync("It has changes since");
        await AssertNoticesAsync(admin, string.Empty, "Closed on New Year's Day", "Welcome");
        await PublishAsync(admin, "Holiday", contains: "Welcome");
        await AssertNoticesAsync(admin, string.Empty, "Welcome", "Closed on New Year's Day");

        // Act: a layer with widgets can't be deleted.
        await admin.GotoAsync(Layers);
        await CloseMessagesAsync(admin);
        await Expect(Row(admin, "Every page")).ToContainTextAsync("Holiday");
        await CheckAsync(admin, "appearance-layers");
        await ActAsync(admin, "Every page", "Delete");
        await ConfirmAsync(admin);
        await Expect(admin.Page.Locator(".oc-notify-toast-container")).ToContainTextAsync("widgets of these profiles are in it: Holiday.");
        await CloseMessagesAsync(admin);

        // Act: another condition of the layer applies to what visitors see, without publishing.
        await ActAsync(admin, "Every page", "Edit");
        await Expect(admin.Page.Locator("[data-theme-layer-notice]")).ToContainTextAsync("applies at once");
        await Expect(admin.Page.Locator("[data-theme-layer-uses]")).ToContainTextAsync("Visitors see it");
        await AddConditionAsync(admin, "HomepageCondition", "label:text-is('Is homepage')");
        await AssertNoticesAsync(admin, string.Empty, "Welcome", "Closed on New Year's Day");
        await AssertNoticesAsync(admin, "Login");
        await admin.GotoAsync(Layers);
        await ActAsync(admin, "Every page", "Edit");
        await admin.Page.Locator("[data-theme-layer-conditions] a[href*='conditionId']").GetByText("Delete", new() { Exact = true }).Last.ClickAsync();
        await ConfirmAsync(admin);
        await AssertNoticesAsync(admin, "Login", "Closed on New Year's Day");

        // Act: a zone with widgets has to stay on the list. The widget editor leads to it, and then offers a new zone.
        await admin.GotoAsync(Layers);
        await ActAsync(admin, "Every page", "Edit");
        await admin.Page.Locator("[data-theme-layer-uses]").GetByRole(AriaRole.Link, new() { Name = "Holiday" }).ClickAsync();
        await AssertWidgetsAsync(admin, "Welcome", "Opening hours");
        await ActAsync(admin, "Welcome", "Edit");
        var editor = admin.Page.Url;
        var zones = await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Edit zones in a new tab" }).GetAttributeAsync("href");
        await admin.GotoAsync(zones);
        await admin.Page.Locator("#Zones").FillAsync("Footer, AsideSecond");
        await CheckAsync(admin, "appearance-zones");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await admin.GotoAsync(editor);

        // The site's list has the zone now, and the layout of this profile doesn't.
        await Expect(admin.Page.Locator("[data-theme-widget-zones-not-shown]")).ToContainTextAsync("AsideSecond");
        await Expect(admin.Page.Locator("#theme-widget-zones option[value='AsideSecond']")).ToHaveCountAsync(0);
        await admin.GotoAsync(zones);
        await admin.Page.Locator("#Zones").FillAsync("AsideSecond");
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator("#Zones ~ .text-danger")).ToContainTextAsync("'Footer' has to stay");
        await admin.GotoAsync(editor);

        // Act: take a widget out from the list, and find it with its history.
        await ClickAsync(admin, ".action-bar-bottom a.cancel");
        await ActAsync(admin, "Welcome", "Take out of the profile");
        await ConfirmAsync(admin);
        await AssertWidgetsAsync(admin, "Opening hours");
        await admin.GotoAsync(new Uri(admin.Page.Url).AbsolutePath + "?kind=Widget&show=TakenOut");
        await ActAsync(admin, "Welcome", "History");
        await Expect(admin.Page.GetByText("Roll back", new() { Exact = true }).First).ToBeAttachedAsync();
    }

    private static async Task AddLayerAsync(SitePage admin, string name, string condition, string choice, string screenshot = null)
    {
        await admin.Page.Locator("#Name").FillAsync(name);
        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator("[data-theme-layer-conditions]")).ToContainTextAsync("The layer has no conditions yet");
        await CloseMessagesAsync(admin);
        await AddConditionAsync(admin, condition, choice, screenshot);
        await Expect(admin.Page.Locator("[data-theme-layer-conditions]")).ToContainTextAsync("when all of these are met");

        if (screenshot is not null)
        {
            await CheckAsync(admin, screenshot);
        }

        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
    }

    private static async Task AddConditionAsync(SitePage admin, string condition, string choice, string screenshot = null)
    {
        await admin.Page.Locator("[data-theme-layer-conditions] [data-bs-target='#modalConditions']").First.ClickAsync();
        await Expect(admin.Page.Locator("#modalConditions.show")).ToBeVisibleAsync();
        await admin.Page.Locator($"#modalConditions.show [data-target-url*='{condition}']").ClickAsync();
        await ClickAsync(admin, choice);

        if (screenshot is not null)
        {
            await CheckAsync(admin, screenshot + "-condition");
        }

        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        await Expect(admin.Page.Locator("[data-theme-layer-conditions]")).ToBeVisibleAsync();
    }

    private static async Task AddWidgetAsync(SitePage admin, string zone, string name, string message, string layer)
    {
        await StartWidgetAsync(admin);
        await admin.Page.Locator("#Zone").FillAsync(zone);
        await admin.Page.Locator("#Name").FillAsync(name);
        await admin.Page.Locator("input[name='Widget.Notice.Message.Text']").FillAsync(message);

        if (layer is not null)
        {
            await admin.Page.Locator("#Layer").SelectOptionAsync(layer);
        }

        await SaveAsync(admin);
    }

    private static async Task StartWidgetAsync(SitePage admin)
    {
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await admin.Page.Locator("#modalAddThemeProfileItem.show #theme-widget-type").SelectOptionAsync("Notice");
        await admin.Page.Locator("#modalAddThemeProfileItem.show").GetByRole(AriaRole.Button, new() { Name = "Add Widget", Exact = true }).ClickAsync();
        await Expect(admin.Page.Locator("#Zone")).ToBeVisibleAsync();
    }

    private static async Task AssertWidgetsAsync(SitePage admin, params string[] names)
    {
        await Expect(admin.Page.Locator(".item")).ToHaveCountAsync(names.Length);

        for (var i = 0; i < names.Length; i++)
        {
            await Expect(admin.Page.Locator(".item").Nth(i)).ToContainTextAsync(names[i]);
        }
    }

    private static Task AssertNoticesAsync(SitePage admin, string address, params string[] messages)
        => AsVisitorAsync(admin, address, async () =>
        {
            await Expect(admin.Page.Locator(".widget-notice")).ToHaveCountAsync(messages.Length);

            for (var i = 0; i < messages.Length; i++)
            {
                await Expect(admin.Page.Locator(".widget-notice").Nth(i)).ToContainTextAsync(messages[i]);
            }
        });

    private static ILocator Summary(SitePage admin)
        => admin.Page.Locator("[data-appearance-profile-summary]");

    private static async Task OpenAsync(SitePage admin, string profile)
    {
        await Row(admin, profile).GetByRole(AriaRole.Link, new() { Name = profile, Exact = true }).ClickAsync();
        await Expect(Summary(admin)).ToBeVisibleAsync();
    }

    private static async Task ClickButtonAsync(SitePage admin, string name)
    {
        await CloseMessagesAsync(admin);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // Publishes from the page of the profile, or from its row in the list, and opens the profile again.
    private static async Task PublishAsync(SitePage admin, string profile = "Standard", string screenshot = null, string contains = "Content__", string takesDown = null)
    {
        await CloseMessagesAsync(admin);

        if (await Summary(admin).CountAsync() > 0)
        {
            await Summary(admin).GetByRole(AriaRole.Link, new() { Name = "Publish profile" }).ClickAsync();
        }
        else
        {
            await ActAsync(admin, profile, "Publish");
        }

        await Expect(admin.Page.Locator("[data-appearance-publish-changes]")).ToContainTextAsync(contains);

        // The page says which profile goes, and nothing about it when none does.
        var unpublished = admin.Page.Locator("[data-appearance-unpublished]");
        await Expect(unpublished).ToHaveCountAsync(takesDown is null ? 0 : 1);

        if (takesDown is not null)
        {
            await Expect(unpublished).ToContainTextAsync($"'{takesDown}' is taken down.");
            await Expect(unpublished).ToContainTextAsync(contains);
        }

        if (screenshot is not null)
        {
            await CheckAsync(admin, screenshot);
        }

        await ClickAsync(admin, ".action-bar-bottom button.btn-primary");
        Assert.EndsWith("/" + Profiles, new Uri(admin.Page.Url).AbsolutePath, StringComparison.OrdinalIgnoreCase);
        await Expect(Row(admin, profile)).ToContainTextAsync("Published");
        await Expect(Row(admin, profile)).Not.ToContainTextAsync("You preview it");
        await OpenAsync(admin, profile);
        await Expect(Summary(admin)).ToContainTextAsync("Everyone sees this profile.");
    }

    // What the signed-in designer sees while browsing, without a preview, then back to where they were.
    private static async Task AssertDesignerSeesAsync(SitePage admin, string heading)
    {
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var address = admin.Page.Url;
        await admin.GotoAsync(string.Empty);
        await AssertSiteShowsAsync(admin, heading);
        await admin.GotoAsync(address);
    }

    private static async Task AssertSiteShowsAsync(SitePage admin, string heading)
    {
        if (heading is null)
        {
            await Expect(admin.Page.Locator("h1.designed")).ToHaveCountAsync(0);
        }
        else
        {
            await Expect(admin.Page.Locator("h1.designed")).ToHaveTextAsync(heading);
        }

        await Expect(admin.Page.Locator("[data-appearance-preview-bar]")).ToHaveCountAsync(0);
    }

    private static Task AssertVisitorSeesAsync(SitePage admin, string heading, Func<Task> look = null)
        => AsVisitorAsync(admin, string.Empty, async () =>
        {
            await AssertSiteShowsAsync(admin, heading);

            if (look is not null)
            {
                await look();
            }
        });

    // Opens the site as someone who is not signed in, then goes back to where the designer was. It is the designer's own
    // tab, because more of them can lock the tenant's SQLite database.
    private static async Task AsVisitorAsync(SitePage admin, string address, Func<Task> look)
    {
        // Leaving a page that still loads would cut off its requests.
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var designerAddress = admin.Page.Url;
        var cookies = await admin.Context.CookiesAsync();
        var problems = admin.Problems.Count;

        await admin.Context.ClearCookiesAsync();
        await admin.GotoAsync(address);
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
        await admin.GotoAsync(designerAddress);
    }

    // The page says that the item was changed, keeps what was typed and saves nothing. Saving again is a choice.
    private static async Task SaveAfterAnotherSaveAsync(SitePage admin, string name, string elsewhere, string here, string screenshot, string[] upstream)
    {
        await ActAsync(admin, name, "Edit");
        await SaveElsewhereAsync(admin, elsewhere);
        await TypeAsync(admin, here);
        await SaveAsync(admin);
        await Expect(admin.Page.Locator(".validation-summary-errors")).ToContainTextAsync($"changed '{name}' after you opened it.");
        await Expect(admin.Page.Locator("textarea[name$='Content']")).ToHaveValueAsync(here);
        await CheckAsync(admin, screenshot, upstream);
        await SaveAsync(admin);
        await Expect(Row(admin, name)).ToBeVisibleAsync();
    }

    // Sends the open form with another text and stays on the page, as saving it in a second tab would.
    private static async Task SaveElsewhereAsync(SitePage admin, string text)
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

        // A refused save shows the form again.
        Assert.DoesNotContain("/edit", landedOn, StringComparison.OrdinalIgnoreCase);
    }

    // Bootstrap fades the dialog in, and a half transparent text fails the contrast check. It moves the focus into the dialog
    // when that is done, and until then the Tab key goes on from the button that opened it.
    private static Task<IJSHandle> WaitForDialogAsync(SitePage admin)
        => admin.Page.WaitForFunctionAsync("() => [['.modal.show', '1'], ['.modal-backdrop', '0.5']].every(([selector, opacity]) => document.querySelector(selector) && getComputedStyle(document.querySelector(selector)).opacity === opacity) && !!document.activeElement.closest('.modal.show')");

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
        await admin.Page.Locator("#modalAddThemeProfileItem.show").GetByRole(AriaRole.Link, new() { Name = "Add " + kind, Exact = true }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // Clicks a Preview button, which opens the site in a new tab with the profile, then closes that tab and returns.
    private static async Task PreviewAsync(SitePage admin, ILocator button, string profile)
    {
        await CloseMessagesAsync(admin);
        var site = await admin.Page.RunAndWaitForPopupAsync(() => button.ClickAsync());

        await Expect(site.Locator("[data-appearance-preview-bar]")).ToContainTextAsync(profile);
        Assert.Equal("/", new Uri(site.Url).AbsolutePath[^1..]);
        Assert.DoesNotContain("/Admin", site.Url, StringComparison.OrdinalIgnoreCase);
        await site.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await site.CloseAsync();

        // A headless browser doesn't tell a page that its tab is in front again.
        await admin.Page.EvaluateAsync("() => { window.beforeReturn = true; document.dispatchEvent(new Event('visibilitychange')); }");
        await admin.Page.WaitForFunctionAsync("() => !window.beforeReturn && document.readyState === 'complete'");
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

    // Tab adds an indent in the code editor, until Esc.
    private static async Task AssertKeyboardLeavesTheEditorAsync(SitePage admin)
    {
        await Expect(admin.Page.Locator("[data-code-editor-hint]")).ToBeVisibleAsync();
        await admin.Page.Locator(".monaco-editor").First.ClickAsync();
        await admin.Page.Keyboard.PressAsync("Tab");
        Assert.True(await IsInEditorAsync(), "Tab left the editor while it is typed in.");
        await admin.Page.Keyboard.PressAsync("Escape");
        await admin.Page.Keyboard.PressAsync("Tab");
        Assert.False(await IsInEditorAsync(), "Esc and Tab don't leave the editor.");

        Task<bool> IsInEditorAsync()
            => admin.Page.EvaluateAsync<bool>("() => !!document.activeElement.closest('.monaco-editor')");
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
