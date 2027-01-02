using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.Theming;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// The starter designs, applied by a person in the admin and seen by a visitor of a small site: the menu opens on a phone,
/// the home page shows what the site has, whatever its content types are called, prices and dates are where they belong, the
/// fields of a form are under each other, and everything can be read.
/// </summary>
public sealed class StarterDesignJourneyTests
{
    private readonly SiteFixture _site;

    public StarterDesignJourneyTests(SiteFixture site)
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
    public async Task EveryStarterDesign_ShowsTheContentOfTheSite_OnEveryScreen(string viewportName, string theme)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);

        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. SampleSite.Features, theme, "OrchardCore.ContentFields", "OrchardCore.Flows", "OrchardCore.Forms", "OrchardCore.Html", "OrchardCore.Lists", "OrchardCore.Media", ThemeDesignerFeatures.ThemeDesigner]);
        await _site.Host.RunRecipeAsync(tenant.Name, CreateRecipe(theme));

        await using var admin = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await admin.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);

        foreach (var design in _designs)
        {
            // Act
            await ApplyAsync(admin, design, changesHeader: theme != ThemingConstants.CrestAppsThemeId);

            // Assert
            var name = $"{design}-{(theme == ThemingConstants.CrestAppsThemeId ? "default-theme" : "blog-theme")}";

            await CheckSiteAsync(visitor, viewport, name, tenant.BaseAddress.AbsolutePath);

            // A page of its own, because a browser reports the status this one is meant to have.
            await using var lost = await _site.OpenAsync(tenant.BaseAddress, viewport);
            await lost.Page.GotoAsync(new Uri(tenant.BaseAddress, "nothing-here").AbsoluteUri);
            await Expect(lost.Page.Locator("h1")).ToHaveTextAsync("Page not found");
            await lost.ScreenshotAsync($"starter-{name}-not-found");
            Assert.All(lost.Problems, problem => Assert.Contains("404", problem, StringComparison.Ordinal));
            Assert.Empty((await lost.CheckAccessibilityAsync()).Concat(await lost.CheckUxAsync()));
        }

        Assert.Empty(admin.Problems);
    }

    private static readonly string[] _designs = ["hearth", "meridian", "marquee"];

    private static async Task ApplyAsync(SitePage admin, string design, bool changesHeader)
    {
        await admin.GotoAsync($"Admin/appearance-and-styling/add-profile/{design}");

        // With one theme the header has the colors the design gives it, with the other the opposite ones.
        if (changesHeader)
        {
            var isBand = admin.Page.Locator("#Values_headerBand");
            await isBand.SetCheckedAsync(!await isBand.IsCheckedAsync());
        }

        // A picture is chosen from the media library, not typed.
        await Expect(admin.Page.Locator("#Values_logo .mf-btn-primary")).ToBeVisibleAsync();
        await FillAsync("heroEyebrow", "Roasted on Main Street since 1998");
        await FillAsync("address", "12 Main Street\nSpringfield");
        await FillAsync("hours", "Monday to Friday, 7 to 6\nSaturday, 8 to 4");
        await FillAsync("phone", "+1 (555) 010-0199");
        await FillAsync("email", "hello@example.com");
        await FillAsync("priceSign", "$");
        await FillAsync("footerText", "Small batches, fair prices & no {{ rush }}.");
        await FillAsync("closingHeading", "Planning something?");
        await FillAsync("closingText", "We cater for ten people or a hundred.");
        await FillAsync("closingLink", "~/contact");
        await FillAsync("closingLinkText", "Write to us");
        await admin.Page.Locator(".action-bar-bottom button.btn-primary").ClickAsync();
        await Expect(admin.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("Visitors don't see it until you publish it.");
        await admin.Page.GotoAsync($"{admin.Page.Url.TrimEnd('/')}/publish");
        await admin.Page.Locator(".action-bar-bottom button.btn-primary").ClickAsync();
        await Expect(admin.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("published", new() { IgnoreCase = true });

        Task FillAsync(string name, string value)
            => admin.Page.Locator($"#Values_{name}").FillAsync(value);
    }

    private static async Task CheckSiteAsync(SitePage visitor, Viewport viewport, string name, string prefix)
    {
        // The hero says what the home page says.
        await visitor.GotoAsync(string.Empty);
        await Expect(visitor.Page.Locator("h1")).ToHaveTextAsync("Coffee worth the walk");
        await Expect(visitor.Page.Locator(".sd-lead")).ToHaveTextAsync("Small batches, roasted on Main Street.");
        await Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = "See the menu" })).ToHaveAttributeAsync("href", $"{prefix}drinks");

        // A section for each list with a page: what comes next, what has a price, and the newest stories.
        await Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "Our drinks" })).ToBeVisibleAsync();
        await Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "What's on" })).ToBeVisibleAsync();
        await Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "Stories" })).ToBeVisibleAsync();
        await Expect(visitor.Page.Locator("main")).ToContainTextAsync("$4.50");
        await Expect(visitor.Page.Locator("main")).ToContainTextAsync("The back room");
        await Expect(visitor.Page.Locator("main")).Not.ToContainTextAsync("Last year's tasting");
        await Expect(visitor.Page.Locator("main")).Not.ToContainTextAsync("Subtitle");
        await Expect(visitor.Page.Locator(".sd-footer")).ToContainTextAsync("Small batches, fair prices & no {{ rush }}.");
        await CheckAsync(visitor, $"starter-{name}-home");

        // The header has a color of its own or that of the page, and its button and links can be read on either.
        var isDark = name.StartsWith("meridian", StringComparison.Ordinal) != name.EndsWith("blog-theme", StringComparison.Ordinal);
        Assert.Equal(isDark, await visitor.Page.EvaluateAsync<bool>("() => getComputedStyle(document.querySelector('.sd-header')).backgroundColor === getComputedStyle(document.querySelector('.sd-footer')).backgroundColor"));

        // The menu is closed on a phone until its button is pressed.
        var toggler = visitor.Page.GetByRole(AriaRole.Button, new() { Name = "Menu", Exact = true });
        var navigation = visitor.Page.GetByRole(AriaRole.Navigation, new() { Name = "Main" });
        var link = navigation.GetByRole(AriaRole.Link, new() { Name = "Contact", Exact = true });

        if (viewport.Width < 992)
        {
            await Expect(link).ToBeHiddenAsync();
            await toggler.ClickAsync();
            await Expect(visitor.Page.Locator("#siteMenu.collapse.show")).ToBeVisibleAsync();
            Assert.Single((await visitor.Page.Locator("#siteMenu > ul > li > a").EvaluateAllAsync<double[]>(TextStartScript)).Distinct());
            await CheckAsync(visitor, $"starter-{name}-menu-open");

            // Whatever another stylesheet makes of the header, the button and the links in it can be seen.
            var style = await visitor.Page.AddStyleTagAsync(new() { Content = ".sd-header { background: #4a2b20; } .sd-header { color: #3b2418; }" });
            Assert.All(await visitor.Page.Locator(".navbar-toggler, #siteMenu > ul > li > a, .navbar-brand").EvaluateAllAsync<double[]>(ContrastScript), contrast => Assert.True(contrast >= 4.5, $"A part of the menu has a contrast of {contrast:0.00} on a header with another color."));
            await style.EvaluateAsync("style => style.remove()");
        }
        else
        {
            await Expect(toggler).ToBeHiddenAsync();
        }

        Assert.All(await visitor.Page.Locator("#siteMenu > ul > li > a").EvaluateAllAsync<double[]>(ContrastScript), contrast => Assert.True(contrast >= 4.5, $"A link of the menu has a contrast of {contrast:0.00}."));
        await navigation.GetByText("Visit", new() { Exact = true }).ClickAsync();
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Opening hours" })).ToBeVisibleAsync();

        // Each field is under the one before it and as wide, with how to reach the business next to them.
        await link.ClickAsync();
        await visitor.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(visitor.Page.Locator("h1")).ToHaveTextAsync("Contact us");
        var fields = await visitor.Page.Locator("form input.form-control, form textarea.form-control").EvaluateAllAsync<double[][]>("fields => fields.map(field => { const box = field.getBoundingClientRect(); return [box.left, box.top, box.width]; })");
        Assert.Equal(3, fields.Length);
        Assert.All(fields.Zip(fields.Skip(1)), pair =>
        {
            Assert.Equal(pair.First[0], pair.Second[0], 1.0);
            Assert.True(pair.Second[1] > pair.First[1]);
            Assert.Equal(pair.First[2], pair.Second[2], 1.0);
        });
        await Expect(visitor.Page.Locator("aside")).ToContainTextAsync("hello@example.com");
        await CheckAsync(visitor, $"starter-{name}-contact");

        // The items start where the heading starts, and no name or price sticks out.
        await visitor.GotoAsync("drinks");
        await Expect(visitor.Page.Locator(".sd-card")).ToHaveCountAsync(6);
        Assert.Equal((await visitor.Page.Locator("h1").BoundingBoxAsync()).X, (await visitor.Page.Locator(".sd-card").First.BoundingBoxAsync()).X, 1.0);
        Assert.DoesNotContain("<p>", await visitor.Page.Locator("main").InnerTextAsync(), StringComparison.Ordinal);
        await CheckAsync(visitor, $"starter-{name}-prices");

        foreach (var width in new[] { "none", "820px", "600px" })
        {
            await visitor.Page.AddStyleTagAsync(new() { Content = $".sd-main {{ max-width: {width} !important; }}" });
            Assert.Empty(await visitor.Page.Locator(".sd-card").EvaluateAllAsync<string[]>(StickingOutScript));
        }

        // Dates, an item's own page, an article and an empty list.
        await visitor.GotoAsync("whats-on");
        await Expect(visitor.Page.GetByText("Latte art for beginners")).ToBeVisibleAsync();
        await CheckAsync(visitor, $"starter-{name}-dates");
        await visitor.GotoAsync("whats-on/latte-art");
        await Expect(visitor.Page.Locator(".sd-page-head")).ToContainTextAsync("The back room");
        await Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = "Book a seat" })).ToHaveCountAsync(1);
        await CheckAsync(visitor, $"starter-{name}-date-page");
        await visitor.GotoAsync("stories/first-roast");
        await CheckAsync(visitor, $"starter-{name}-article");
        await visitor.GotoAsync("winter-menu");
        await Expect(visitor.Page.Locator(".sd-empty")).ToBeVisibleAsync();
        await CheckAsync(visitor, $"starter-{name}-empty");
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

    // The items something sticks out of.
    private const string StickingOutScript =
        """
        cards => cards.filter(card => {
            const box = card.getBoundingClientRect();
            return [...card.querySelectorAll('*')].some(part => part.getBoundingClientRect().right > box.right + 0.5);
        }).map(card => card.innerText)
        """;

    // Where the text of each link starts, whatever the width of the link.
    private const string TextStartScript = "links => links.map(link => { const range = document.createRange(); range.selectNodeContents(link); return Math.round(range.getBoundingClientRect().left); })";

    private static JsonObject CreateRecipe(string theme)
    {
        var drinks = Item("DrinkMenu", "Our drinks", new() { ["AutoroutePart"] = new JsonObject { ["Path"] = "drinks" } });
        var gigs = Item("GigList", "What's on", new() { ["AutoroutePart"] = new JsonObject { ["Path"] = "whats-on" } });
        var stories = Item("Journal", "Stories", new() { ["AutoroutePart"] = new JsonObject { ["Path"] = "stories" } });
        var content = new JsonArray(
            Page("Coffee worth the walk", "home", "Small batches, roasted on Main Street.", null),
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
            Item("DrinkMenu", "Winter menu", new() { ["AutoroutePart"] = new JsonObject { ["Path"] = "winter-menu" } }),
            Drink("Espresso", 3m, "<p>Two shots of the house blend, short and syrupy.</p>", drinks, 0),
            Drink("Pour-over", 4.5m, "<p>One origin, one cup, about four minutes.</p>", drinks, 1),
            Drink("Hot chocolate", 5m, "<p>Made with <strong>oat milk</strong> and dark chocolate from down the road.</p>", drinks, 2),
            Drink("Chai", 4.75m, "<p>Black tea, ginger, cardamom and a little honey.</p>", drinks, 3),
            Drink("Cold brew with orange and rosemary", 5.5m, "<p>Eighteen hours in the fridge, and worth each one.</p>", drinks, 4),
            Drink("Cortado", 4m, "<p>Equal parts espresso and warm milk.</p>", drinks, 5),
            gigs,
            Gig("Last year's tasting", "last-tasting", -300, "Gone.", gigs),
            Gig("Latte art for beginners", "latte-art", 12, "Learn to pour a heart, then a leaf. We bring the milk and you keep the cup.", gigs),
            Gig("Open mic night", "open-mic", 26, "Five minutes each, songs or stories. Sign up at the counter.", gigs),
            Gig("Meet the grower", "meet-the-grower", 47, "An evening with the family behind our summer beans, with a tasting of three harvests.", gigs),
            stories,
            Story("The first roast of the year", "first-roast", "We burned the first two batches so you don't have to drink them.", stories),
            Story("Why our cups are blue", "blue-cups", "It began with a delivery that was meant for someone else.", stories),
            Story("Three ways to keep beans fresh", "fresh-beans", "None of them is the freezer.", stories),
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
                        Link("What's on", "~/whats-on"),
                        Link("Visit", "~/contact", Link("Opening hours", "~/contact#hours")),
                        Link("Contact", "~/contact")),
                },
            }));

        return new()
        {
            ["name"] = "StarterDesigns",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = theme },
                new JsonObject { ["name"] = "Settings", ["SiteName"] = "Contoso Coffee" },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        { "Name": "Page", "DisplayName": "Page", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "Page", "Name": "Page", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": { "AutoroutePartSettings": { "ShowHomepageOption": true } } },
                          { "PartName": "FlowPart", "Name": "FlowPart", "Settings": {} } ] },
                        { "Name": "DrinkMenu", "DisplayName": "Drink menu", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "ListPart", "Name": "ListPart", "Settings": { "ListPartSettings": { "PageSize": 20, "ContainedContentTypes": ["Drink"], "EnableOrdering": true } } } ] },
                        { "Name": "Drink", "DisplayName": "Drink", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "Drink", "Name": "Drink", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} } ] },
                        { "Name": "GigList", "DisplayName": "Gig list", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "ListPart", "Name": "ListPart", "Settings": { "ListPartSettings": { "PageSize": 20, "ContainedContentTypes": ["Gig"] } } } ] },
                        { "Name": "Gig", "DisplayName": "Gig", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "Gig", "Name": "Gig", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} } ] },
                        { "Name": "Journal", "DisplayName": "Journal", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "ListPart", "Name": "ListPart", "Settings": { "ListPartSettings": { "PageSize": 2, "ContainedContentTypes": ["Story"] } } } ] },
                        { "Name": "Story", "DisplayName": "Story", "Settings": { "ContentTypeSettings": { "Listable": true } }, "ContentTypePartDefinitionRecords": [
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "HtmlBodyPart", "Name": "HtmlBodyPart", "Settings": {} } ] }
                      ],
                      "ContentParts": [{ "Name": "Drink", "Settings": {}, "ContentPartFieldDefinitionRecords": [
                        { "FieldName": "NumericField", "Name": "UnitPrice", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Price" }, "NumericFieldSettings": { "Scale": 2 } } },
                        { "FieldName": "HtmlField", "Name": "Description", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Description" } } } ] },
                        { "Name": "Gig", "Settings": {}, "ContentPartFieldDefinitionRecords": [
                        { "FieldName": "DateTimeField", "Name": "Starts", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Starts" } } },
                        { "FieldName": "TextField", "Name": "Venue", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Venue" } } },
                        { "FieldName": "TextField", "Name": "Notes", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Notes" } } },
                        { "FieldName": "LinkField", "Name": "Tickets", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Tickets" } } } ] },
                        { "Name": "Page", "Settings": {}, "ContentPartFieldDefinitionRecords": [
                        { "FieldName": "TextField", "Name": "Subtitle", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Subtitle" } } },
                        { "FieldName": "LinkField", "Name": "Action", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Action" } } } ] }]
                    }
                    """),
                new JsonObject { ["name"] = "Content", ["data"] = content }),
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
            ["FlowPart"] = new JsonObject { ["Widgets"] = widget is null ? new JsonArray() : new JsonArray(widget) },
        });

    private static JsonObject Drink(string name, decimal price, string description, JsonObject list, int order)
        => Item("Drink", name, new()
        {
            ["Drink"] = new JsonObject
            {
                ["UnitPrice"] = new JsonObject { ["Value"] = price },
                ["Description"] = new JsonObject { ["Html"] = description },
            },
            ["ContainedPart"] = Contained(list, order),
        });

    private static JsonObject Gig(string name, string path, int days, string notes, JsonObject list)
        => Item("Gig", name, new()
        {
            ["AutoroutePart"] = new JsonObject { ["Path"] = $"whats-on/{path}" },
            ["Gig"] = new JsonObject
            {
                ["Starts"] = new JsonObject { ["Value"] = DateTime.UtcNow.Date.AddDays(days).AddHours(19) },
                ["Venue"] = new JsonObject { ["Text"] = "The back room" },
                ["Notes"] = new JsonObject { ["Text"] = notes },
                ["Tickets"] = new JsonObject { ["Url"] = "https://tickets.example.com/", ["Text"] = "Book a seat" },
            },
            ["ContainedPart"] = Contained(list, 0),
        });

    private static JsonObject Story(string name, string path, string lead, JsonObject list)
        => Item("Story", name, new()
        {
            ["AutoroutePart"] = new JsonObject { ["Path"] = $"stories/{path}" },
            ["HtmlBodyPart"] = new JsonObject { ["Html"] = $"<p>{lead} The roaster is older than most of us, and it has opinions about the weather.</p><h2>What we changed</h2><p>A slower start, a lower flame and more patience. You can <a href=\"/drinks\">taste it</a> in the pour-over.</p><ul><li>Twelve minutes instead of ten</li><li>A longer rest before we bag it</li></ul><blockquote>It smells like toast, in a good way.</blockquote>" },
            ["ContainedPart"] = Contained(list, 0),
        });

    private static JsonObject Contained(JsonObject list, int order)
        => new() { ["ListContentItemId"] = list["ContentItemId"].ToString(), ["ListContentType"] = list["ContentType"].ToString(), ["Order"] = order };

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
}
