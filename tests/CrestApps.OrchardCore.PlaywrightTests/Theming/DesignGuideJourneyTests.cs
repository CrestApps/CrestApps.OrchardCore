using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.Theming;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// The ready-made parts of the design guide the AI builds a new theme from, taken out of the guide itself and published on a
/// small site: the menu opens on a phone, its links can be read, the hero says what the site is, the fields of a form are
/// under each other, and the cards of a list line up with the text above them. The AI can't see any of this.
/// </summary>
public sealed partial class DesignGuideJourneyTests
{
    private readonly SiteFixture _site;

    public DesignGuideJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    // The theme stays the active one below a new design, and each draws the widgets of a page in its own way.
    public static TheoryData<string, string> Cases
    {
        get
        {
            var cases = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                cases.Add(viewport.Name, ThemingConstants.CrestAppsThemeId);
                cases.Add(viewport.Name, "TheBlogTheme");
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ANewTheme_MadeOfTheReadyMadeParts_WorksOnEveryScreen(string viewportName, string theme)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, theme, "OrchardCore.ContentFields", "OrchardCore.Flows", "OrchardCore.Forms", "OrchardCore.Lists", ThemeDesignerConstants.Features.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, CreateRecipe(theme, await ReadPartsAsync()));

        // Act
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await visitor.GotoAsync(string.Empty);

        // Assert: the hero.
        await Expect(visitor.Page.Locator(".page-hero h1")).ToHaveTextAsync("Coffee worth the walk");
        await Expect(visitor.Page.Locator(".page-hero-text")).ToHaveTextAsync("Small batches, roasted on Main Street.");
        await Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = "See the menu" })).ToHaveAttributeAsync("href", $"{tenant.BaseAddress.AbsolutePath}drinks");
        await CheckAsync(visitor, $"design-guide-home-{theme}");

        // Assert: the menu is closed on a phone until its button is pressed, and closes again.
        var toggler = visitor.Page.GetByRole(AriaRole.Button, new() { Name = "Menu", Exact = true });
        var link = visitor.Page.GetByRole(AriaRole.Navigation, new() { Name = "Main" }).GetByRole(AriaRole.Link, new() { Name = "Contact", Exact = true });

        if (viewport.Width < 992)
        {
            await Expect(link).ToBeHiddenAsync();
            await toggler.ClickAsync();
            await Expect(visitor.Page.Locator("#navbarResponsive.collapse.show")).ToBeVisibleAsync();
            Assert.Single((await visitor.Page.Locator("#navbarResponsive > ul > li > a").EvaluateAllAsync<double[]>(TextStartScript)).Distinct());
            await CheckAsync(visitor, $"design-guide-menu-open-{theme}");
            await toggler.ClickAsync();
            await Expect(link).ToBeHiddenAsync();
            await toggler.ClickAsync();
            await Expect(visitor.Page.Locator("#navbarResponsive.collapse.show")).ToBeVisibleAsync();
        }
        else
        {
            await Expect(toggler).ToBeHiddenAsync();
        }

        await Expect(link).ToBeVisibleAsync();
        Assert.Equal(0, await visitor.Page.Locator("#navbarResponsive li:empty").CountAsync());
        Assert.True(await visitor.Page.Locator("#navbarResponsive a:visible").EvaluateAllAsync<bool>("links => links.length > 0 && links.every(link => link.parentElement.matches('li'))"));
        Assert.All(await visitor.Page.Locator("#navbarResponsive > ul > li > a").EvaluateAllAsync<double[]>(ContrastScript), contrast => Assert.True(contrast >= 4.5, $"A link of the menu has a contrast of {contrast:0.00}."));

        // Act: the items under an item, then the page with the form.
        await visitor.Page.GetByRole(AriaRole.Navigation, new() { Name = "Main" }).GetByText("Visit", new() { Exact = true }).ClickAsync();
        await Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = "Opening hours" })).ToBeVisibleAsync();
        await link.ClickAsync();
        await visitor.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert: each field is under the one before it, and as wide.
        await Expect(visitor.Page.Locator(".page-hero h1")).ToHaveTextAsync("Contact us");
        var fields = await visitor.Page.Locator("form input.form-control, form textarea.form-control").EvaluateAllAsync<double[][]>("fields => fields.map(field => { const box = field.getBoundingClientRect(); return [box.left, box.top, box.width]; })");
        Assert.Equal(3, fields.Length);
        Assert.All(fields.Zip(fields.Skip(1)), pair =>
        {
            Assert.Equal(pair.First[0], pair.Second[0], 1.0);
            Assert.True(pair.Second[1] > pair.First[1]);
            Assert.Equal(pair.First[2], pair.Second[2], 1.0);
        });
        await Expect(visitor.Page.Locator("form").GetByRole(AriaRole.Button, new() { Name = "Send" })).ToBeVisibleAsync();
        Assert.True(fields[0][2] > Math.Min(560, viewport.Width - 80) && fields[0][2] <= 640, $"The fields are {fields[0][2]} pixels wide.");
        await CheckAsync(visitor, $"design-guide-form-{theme}");

        // Assert: the cards start where the heading starts.
        await visitor.GotoAsync("drinks");
        await Expect(visitor.Page.Locator(".cards > .card")).ToHaveCountAsync(3);
        var heading = await visitor.Page.Locator("main h1").BoundingBoxAsync();
        var cards = await visitor.Page.Locator(".cards").BoundingBoxAsync();
        var card = await visitor.Page.Locator(".cards > .card").First.BoundingBoxAsync();
        Assert.Equal(heading.X, card.X, 1.0);
        Assert.Equal(heading.Width, cards.Width, 1.0);
        await CheckAsync(visitor, $"design-guide-cards-{theme}");

        // Assert: the text of an HTML field has no tags, and in a narrow column too a name stays whole and its price in the card.
        await Expect(visitor.Page.Locator(".cards > .card").Filter(new() { HasText = "Hot chocolate" }).Locator("strong")).ToHaveTextAsync("oat milk");
        Assert.DoesNotContain("<p>", await visitor.Page.Locator("main").InnerTextAsync(), StringComparison.Ordinal);

        foreach (var width in new[] { "none", "820px", "600px" })
        {
            await visitor.Page.AddStyleTagAsync(new() { Content = $"main {{ max-width: {width} !important; }}" });
            Assert.Empty(await visitor.Page.Locator(".cards > .card").EvaluateAllAsync<string[]>(BrokenCardScript));
        }

        // Assert: a part that is painted from edge to edge doesn't make the page wider.
        var added = await visitor.Page.EvaluateAsync<int[]>("() => { const part = document.createElement('section'); part.className = 'full-width'; part.textContent = 'Open daily'; document.querySelector('main').append(part); const root = document.documentElement; return [root.scrollWidth, root.clientWidth]; }");
        Assert.Equal(added[1], added[0]);
        Assert.Empty(visitor.Problems);
    }

    // The ratio of WCAG between the text and the first background behind it.
    private const string ContrastScript =
        """
        links => {
            const read = color => color.match(/[\d.]+/g).map(Number);
            const luminance = color => read(color).slice(0, 3).map(value => value / 255).map(value => value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4).reduce((sum, value, index) => sum + value * [0.2126, 0.7152, 0.0722][index], 0);
            return links.map(link => {
                let back = link;
                while (back.parentElement && (read(getComputedStyle(back).backgroundColor)[3] ?? 1) === 0) { back = back.parentElement; }
                const [dark, light] = [luminance(getComputedStyle(link).color), luminance(getComputedStyle(back).backgroundColor)].sort((a, b) => a - b);
                return (light + 0.05) / (dark + 0.05);
            });
        }
        """;

    // The cards whose name is on two lines although it fits on one, or that something sticks out of.
    private const string BrokenCardScript =
        """
        cards => cards.filter(card => {
            const name = card.querySelector('h2'), box = card.getBoundingClientRect();
            const isBroken = name.getBoundingClientRect().height > parseFloat(getComputedStyle(name).lineHeight) * 1.5;
            return isBroken || [...card.querySelectorAll('*')].some(part => part.getBoundingClientRect().right > box.right + 0.5);
        }).map(card => card.innerText)
        """;

    // Where the text of each link starts, whatever the width of the link.
    private const string TextStartScript = "links => links.map(link => { const range = document.createRange(); range.selectNodeContents(link); return Math.round(range.getBoundingClientRect().left); })";

    private static async Task<(Dictionary<string, string> Templates, string Stylesheet)> ReadPartsAsync()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "CrestApps.OrchardCore.slnx")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);

        var guide = (await File.ReadAllTextAsync(
            Path.Combine(folder.FullName, "src", "Modules", "CrestApps.OrchardCore.AI.Agent", "Templates", "Prompts", "theme-design-guide.md"),
            TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        var templates = TemplatePattern().Matches(guide).ToDictionary(part => part.Groups[1].Value, part => part.Groups[2].Value);
        Assert.Equal(8, templates.Count);

        return (templates, StylesheetPattern().Match(guide).Groups[1].Value);
    }

    private static JsonObject CreateRecipe(string theme, (Dictionary<string, string> Templates, string Stylesheet) parts)
    {
        var drinks = Item("DrinkMenu", "Our drinks", new() { ["AutoroutePart"] = new JsonObject { ["Path"] = "drinks" } });

        // This theme draws the items of the main menu with a template of its own, which the guide says to replace too.
        if (theme == ThemingConstants.CrestAppsThemeId)
        {
            parts.Templates["MenuItem__MainMenu"] = parts.Templates["MenuItem"];
        }

        var items = new JsonArray([.. parts.Templates.Select(part => (JsonNode)new JsonObject { ["Kind"] = "SiteTemplate", ["Name"] = part.Key, ["Content"] = part.Value })])
        {
            (JsonNode)new JsonObject
            {
                ["Kind"] = "Stylesheet",
                ["Name"] = "site-theme",
                ["Resource"] = new JsonObject
                {
                    ["Name"] = "site-theme",
                    ["Type"] = "Stylesheet",
                    ["Placement"] = "Global",
                    ["Target"] = "Frontend",
                    ["Content"] = parts.Stylesheet,
                },
            },
        };

        return new()
        {
            ["name"] = "DesignGuide",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = theme },
                new JsonObject { ["name"] = "Settings", ["SiteName"] = "Contoso Coffee" },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        { "Name": "Page", "DisplayName": "Page", "Settings": {}, "ContentTypePartDefinitionRecords": [
                          { "PartName": "Page", "Name": "Page", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": { "AutoroutePartSettings": { "ShowHomepageOption": true } } },
                          { "PartName": "FlowPart", "Name": "FlowPart", "Settings": {} } ] },
                        { "Name": "DrinkMenu", "DisplayName": "Drink menu", "Settings": {}, "ContentTypePartDefinitionRecords": [
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "ListPart", "Name": "ListPart", "Settings": { "ListPartSettings": { "PageSize": 20, "ContainedContentTypes": ["Drink"] } } } ] },
                        { "Name": "Drink", "DisplayName": "Drink", "Settings": {}, "ContentTypePartDefinitionRecords": [
                          { "PartName": "Drink", "Name": "Drink", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} } ] }
                      ],
                      "ContentParts": [{ "Name": "Drink", "Settings": {}, "ContentPartFieldDefinitionRecords": [
                        { "FieldName": "NumericField", "Name": "Price", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Price" }, "NumericFieldSettings": { "Scale": 2 } } },
                        { "FieldName": "HtmlField", "Name": "Description", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Description" } } } ] }, { "Name": "Page", "Settings": {}, "ContentPartFieldDefinitionRecords": [
                        { "FieldName": "TextField", "Name": "Subtitle", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Subtitle" } } },
                        { "FieldName": "LinkField", "Name": "Action", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Action" } } } ] }]
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "Content",
                    ["data"] = new JsonArray(
                        Page("Coffee worth the walk", "home", "Small batches, roasted on Main Street.", Widget("Form", new()
                        {
                            ["FormPart"] = new JsonObject { ["Action"] = "/newsletter", ["Method"] = "POST" },
                            ["FlowPart"] = new JsonObject { ["Widgets"] = new JsonArray(Field("Input", "Newsletter e-mail")) },
                        })),
                        Page("Contact us", "contact", null, Widget("Form", new()
                        {
                            ["FormPart"] = new JsonObject { ["Action"] = "/contact", ["Method"] = "POST" },
                            ["FlowPart"] = new JsonObject
                            {
                                ["Widgets"] = new JsonArray(
                                    Field("Input", "Name"),
                                    Field("Input", "Email"),
                                    Field("TextArea", "Message"),
                                    Widget("Button", new()
                                    {
                                        ["ButtonPart"] = new JsonObject { ["Text"] = "Send", ["Type"] = "submit" },
                                        ["FormInputElementPart"] = new JsonObject { ["Name"] = string.Empty },
                                        ["FormElementPart"] = new JsonObject { ["Id"] = "contact-submit" },
                                    })),
                            },
                        })),
                        drinks,
                        Drink("Hot chocolate", drinks),
                        Drink("Pour-over", drinks),
                        Drink("Chai", drinks),
                        Item("Menu", "Main menu", new()
                        {
                            ["TitlePart"] = new JsonObject { ["Title"] = "Main menu" },
                            ["AliasPart"] = new JsonObject { ["Alias"] = "main-menu" },
                            ["MenuPart"] = new JsonObject(),
                            ["MenuItemsListPart"] = new JsonObject
                            {
                                ["MenuItems"] = new JsonArray(
                                    Link("Home", "~/"),
                                    Link("Drinks", "~/drinks"),
                                    Link("Visit", "~/contact", Link("Opening hours", "~/contact#hours")),
                                    Link("Contact", "~/contact")),
                            },
                        })),
                },
                new JsonObject
                {
                    ["name"] = ThemeDesignerConstants.RecipeStepName,
                    ["Profiles"] = new JsonArray(new JsonObject { ["Name"] = "New design", ["Publish"] = true, ["Items"] = items }),
                }),
        };
    }

    private static JsonObject Page(string title, string path, string subtitle, JsonObject widget)
        => Item("Page", title, new()
        {
            ["AutoroutePart"] = new JsonObject { ["Path"] = path, ["SetHomepage"] = path == "home" },
            ["Page"] = new JsonObject
            {
                ["Subtitle"] = new JsonObject { ["Text"] = subtitle },
                ["Action"] = new JsonObject { ["Url"] = path == "home" ? "~/drinks" : null, ["Text"] = path == "home" ? "See the menu" : null },
            },
            ["FlowPart"] = new JsonObject { ["Widgets"] = new JsonArray(widget) },
        });

    private static JsonObject Drink(string name, JsonObject list)
        => Item("Drink", name, new()
        {
            ["Drink"] = new JsonObject
            {
                ["Price"] = new JsonObject { ["Value"] = 4.5 },
                ["Description"] = new JsonObject { ["Html"] = "<p>Made with <strong>oat milk</strong>, and as warm as the room.</p>" },
            },
            ["ContainedPart"] = new JsonObject { ["ListContentItemId"] = list["ContentItemId"].ToString(), ["ListContentType"] = "DrinkMenu", ["Order"] = 0 },
        });

    private static JsonObject Field(string type, string label)
        => Widget(type, new()
        {
            ["FlowMetadata"] = new JsonObject { ["Alignment"] = 3, ["Size"] = 50 },
            ["FormInputElementPart"] = new JsonObject { ["Name"] = label.Replace(" ", string.Empty, StringComparison.Ordinal) },
            ["FormElementPart"] = new JsonObject { ["Id"] = $"field-{label.Replace(" ", string.Empty, StringComparison.Ordinal)}" },
            ["FormElementLabelPart"] = new JsonObject { ["Option"] = 1, ["Label"] = label },
            ["InputPart"] = new JsonObject { ["Type"] = "text" },
            ["TextAreaPart"] = new JsonObject { ["Rows"] = 5 },
        });

    private static JsonObject Widget(string type, JsonObject item)
    {
        item["ContentItemId"] = Id();
        item["ContentType"] = type;

        return item;
    }

    private static JsonObject Item(string type, string text, JsonObject item)
    {
        Widget(type, item);
        item["ContentItemVersionId"] = Id();
        item["DisplayText"] = text;
        item["TitlePart"] ??= new JsonObject { ["Title"] = text };
        item["Latest"] = true;
        item["Published"] = true;

        return item;
    }

    private static JsonObject Link(string text, string url, params JsonNode[] children)
        => Widget("LinkMenuItem", new()
        {
            ["DisplayText"] = text,
            ["LinkMenuItemPart"] = new JsonObject { ["Url"] = url, ["Target"] = string.Empty },
            ["MenuItemsListPart"] = new JsonObject { ["MenuItems"] = new JsonArray(children) },
        });

    private static string Id()
        => Guid.NewGuid().ToString("N")[..26];

    private static async Task CheckAsync(SitePage page, string screenshot)
    {
        await page.ScreenshotAsync(screenshot);
        PageAssert.NoFindings(screenshot, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    [GeneratedRegex(@"Template `(\w+)`:\n\n```liquid\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex TemplatePattern();

    [GeneratedRegex(@"```css\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex StylesheetPattern();
}
