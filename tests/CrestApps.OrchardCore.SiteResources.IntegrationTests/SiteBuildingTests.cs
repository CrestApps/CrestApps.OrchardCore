using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Services;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// Builds the site of a coffee shop with the AI's tools alone, as an assistant does from one prompt, and reads the pages
/// visitors get: the drinks with their prices are on the menu, and the contact form keeps what people send.
/// </summary>
public sealed class SiteBuildingTests : IClassFixture<SiteResourcesTestHost>
{
    private readonly OrchardTestHost _host;

    public SiteBuildingTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task TheTools_BuildASiteWithAMenuAndAWorkingForm()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);

        // Act: the content types and the items of them are made in one request, as in one turn of a chat.
        var ids = await InRequestAsync(tenant, cookies, async services =>
        {
            var drink = await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "Drink",
                ["displayName"] = "Drink",
                ["parts"] = Json("""["TitlePart"]"""),
                ["fields"] = Json("""[{ "name": "Price", "fieldType": "NumericField" }, { "name": "Notes", "fieldType": "TextField" }]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "DrinkMenu",
                ["displayName"] = "Drink menu",
                ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Drink"], "PageSize": 20 } } }]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "LandingPage",
                ["displayName"] = "Landing page",
                ["parts"] = Json("""["TitlePart", "AutoroutePart", "FlowPart"]"""),
            });

            Assert.Contains("Price: No Scale was given", drink, StringComparison.Ordinal);

            await SaveTemplateAsync(services, "<p>First</p>");

            var home = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Bean There" }, "AutoroutePart": { "Path": "home" } }""");
            var menu = await CreateAsync(services, """{ "ContentType": "DrinkMenu", "TitlePart": { "Title": "Our menu" }, "AutoroutePart": { "Path": "menu" } }""");
            var contact = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Contact us" } }""");
            var latte = await CreateAsync(services, """{ "ContentType": "Drink", "TitlePart": { "Title": "Latte" }, "Drink": { "Price": { "Value": 4.5 } } }""", menu);

            // The items were written in between, and the profile is still changed and not added a second time.
            await SaveTemplateAsync(services, "<p>{{ Model.ContentItem.DisplayText }}: {{ Model.ContentItem.Content.Drink.Price.Value }}</p>");

            return (Home: home, Menu: menu, Contact: contact, Latte: latte);
        });

        var wrongList = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateOrUpdateContentTool(), new()
        {
            ["contentItem"] = """{ "ContentType": "Drink", "TitlePart": { "Title": "Mocha" } }""",
            ["listContentItemId"] = ids.Contact,
        }));

        var template = await InRequestAsync(tenant, cookies, services => RunAsync(services, new GetShapeTemplateTool(), new() { ["name"] = "Content_Summary__Drink" }));

        var form = await InRequestAsync(tenant, cookies, services => RunAsync(services, new AddFormToContentItemTool(), new()
        {
            ["contentItemId"] = ids.Contact,
            ["name"] = "Contact",
            ["fields"] = Json("""[{ "label": "Your name", "name": "Name", "required": true }, { "label": "Email", "type": "email", "required": true }, { "label": "Topic", "type": "select", "options": ["Order", "Other"] }, { "label": "Message", "type": "textarea" }]"""),
            ["thankYouMessage"] = "Thanks, we'll write back <soon>.",
        }));

        // A content type that has the name of the messages by chance is left alone, and a form that can't be added leaves nothing.
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveContentTypeTool(), new()
        {
            ["name"] = "WelcomeMessage",
            ["displayName"] = "Welcome banner",
            ["fields"] = Json("""[{ "name": "Text", "fieldType": "TextField" }]"""),
        }));

        var welcome = await InRequestAsync(tenant, cookies, services => AddFormAsync(services, ids.Home, "Welcome"));
        var lost = await InRequestAsync(tenant, cookies, services => AddFormAsync(services, ids.Home, "Lost", part: "Nowhere"));
        var definitions = await _host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync()).ToArray());
        var workflows = await _host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<IWorkflowTypeStore>().ListAsync()).Select(workflow => workflow.Name).ToArray());

        Assert.Equal("WelcomeMessage2", JsonElement.Parse(welcome).GetProperty("messagesContentType").GetString());
        Assert.Equal("Welcome banner", definitions.Single(definition => definition.Name == "WelcomeMessage").DisplayName);
        Assert.StartsWith("Nothing was saved", lost, StringComparison.Ordinal);
        Assert.DoesNotContain(definitions, definition => definition.Name == "LostMessage");
        Assert.Equal(["Form: Contact", "Form: Welcome"], workflows.Order());

        var drafts = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        var draftPreview = await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["contentItemId"] = ids.Menu }));
        var draftRoute = await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = "/menu" }));

        await InRequestAsync(tenant, cookies, async services =>
        {
            foreach (var id in new[] { ids.Home, ids.Menu, ids.Contact, ids.Latte })
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                await contentManager.PublishAsync(await contentManager.GetAsync(id, VersionOptions.Latest));
            }

            return await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = ids.Home });
        });

        var published = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));

        // Assert: a draft says so, and is seen by its ID and not by its path.
        Assert.Contains("Drink.Price.Value", template, StringComparison.Ordinal);
        Assert.Contains("which has no List part", wrongList, StringComparison.Ordinal);
        Assert.Contains("\"saved\":true", form.Replace(" ", string.Empty), StringComparison.Ordinal);
        Assert.Contains("draft; visitors can", drafts, StringComparison.Ordinal);
        Assert.DoesNotContain("A list on the page is empty", drafts, StringComparison.Ordinal);
        Assert.Contains("Latte", draftPreview, StringComparison.Ordinal);
        Assert.Equal(200, JsonElement.Parse(draftPreview).GetProperty("statusCode").GetInt32());
        Assert.Contains("contentItemId", JsonElement.Parse(draftRoute).GetProperty("hint").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("A list on the page is empty", published, StringComparison.Ordinal);
        Assert.DoesNotContain("goes nowhere", published, StringComparison.Ordinal);
        Assert.Contains("There is no menu with links", published, StringComparison.Ordinal);
        Assert.Contains("'Our menu' (/menu)", published, StringComparison.Ordinal);
        Assert.DoesNotContain("draft", published, StringComparison.Ordinal);

        // Visitors read the drink and its price, as it was given.
        using var visitor = CreateVisitor(tenant, out _);
        var menuPage = await visitor.GetStringAsync("menu", TestContext.Current.CancellationToken);

        Assert.Contains("Latte", menuPage, StringComparison.Ordinal);
        Assert.Matches(@"4[.,]50?\b", menuPage);

        // An incomplete message comes back with what is missing, and what was typed.
        var contactPage = await visitor.GetStringAsync("contact-us", TestContext.Current.CancellationToken);
        // Each field is a widget, which a theme lays out by its size.
        Assert.Contains("widget-input widget-align-inherit widget-size-100", contactPage, StringComparison.Ordinal);

        var refused = await SendAsync(visitor, contactPage, name: "Ada", email: string.Empty);

        Assert.Contains("Please fill in &#x27;Email&#x27;.", refused, StringComparison.Ordinal);
        Assert.Contains("value=\"Ada\"", refused, StringComparison.Ordinal);
        Assert.Empty(await GetMessagesAsync(tenant));

        // A complete one is thanked for and kept, where visitors can't read it.
        const string Name = "Ada \"{{ 1 | plus: 1 }}\" \\ <b>";
        var thanked = await SendAsync(visitor, contactPage, Name, email: "ada@example.com");
        var message = Assert.Single(await GetMessagesAsync(tenant));

        Assert.Contains("Thanks, we&#x27;ll write back &lt;soon&gt;.", thanked, StringComparison.Ordinal);
        Assert.False(message.Published);
        Assert.Equal(Name, (string)message.Content.ContactMessage.Name.Text);
        Assert.Equal("Order", (string)message.Content.ContactMessage.Topic.Text);

        using var read = await visitor.GetAsync($"Contents/ContentItems/{message.ContentItemId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    /// <summary>
    /// The rest of the same test with a real model: a call that was repeated made the items twice, a menu item took pending
    /// links to unpublished pages live, and the search page was a page that said search is not configured.
    /// </summary>
    [Fact]
    public async Task ARepeatedCallMakesNoCopy_AMenuGoesLiveKnowingly_AndVisitorsCanSearch()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Menu", "OrchardCore.Search", "OrchardCore.Lucene");
        var cookies = await SignInAsync(tenant);

        var ids = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "TextBlock",
                ["displayName"] = "Text block",
                ["stereotype"] = "Widget",
                ["fields"] = Json("""[{ "name": "Text", "fieldType": "HtmlField" }]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "Drink",
                ["displayName"] = "Drink",
                ["parts"] = Json("""["TitlePart"]"""),
                ["fields"] = Json("""[{ "name": "Notes", "fieldType": "TextField" }]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "LandingPage",
                ["displayName"] = "Landing page",
                ["parts"] = Json("""["TitlePart", "AutoroutePart", "FlowPart"]"""),
            });

            var about = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "About us" }, "FlowPart": { "Widgets": [{ "ContentType": "TextBlock", "TextBlock": { "Text": { "Html": "<p>We roast in a lighthouse.</p>" } } }] } }""");
            var latte = await CreateAsync(services, """{ "ContentType": "Drink", "TitlePart": { "Title": "Latte" }, "Drink": { "Notes": { "Text": "With cardamom" } } }""");
            var menu = await RunAsync(services, new CreateOrUpdateContentTool(), new()
            {
                ["contentItem"] = """{ "ContentType": "Menu", "TitlePart": { "Title": "Main Menu" } }""",
                ["isDraft"] = false,
            });

            return (About: about, Latte: latte, Menu: menu.Split('\'')[1]);
        });

        // Act: the same drink again, as a model does after another call of the batch failed.
        var again = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateOrUpdateContentTool(), new()
        {
            ["contentItem"] = """{ "ContentType": "Drink", "TitlePart": { "Title": "Latte" }, "Drink": { "Notes": { "Text": "Again" } } }""",
            ["isDraft"] = true,
        }));
        var aboutLink = await InRequestAsync(tenant, cookies, services => SaveLinkAsync(services, ids.Menu, "About", "/about-us", publish: false));
        var searchLink = await InRequestAsync(tenant, cookies, services => SaveLinkAsync(services, ids.Menu, "Search", "~/search", publish: true));
        var held = await GetPublishedAsync(tenant, ids.Menu);

        // Assert
        Assert.Contains("already", again, StringComparison.Ordinal);
        Assert.Contains(ids.Latte, again, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync(tenant, "Drink"));
        Assert.Contains("'About' (/about-us)", aboutLink, StringComparison.Ordinal);
        Assert.False(JsonElement.Parse(searchLink).GetProperty("published").GetBoolean());
        Assert.Contains("added 'About'", searchLink, StringComparison.Ordinal);
        Assert.DoesNotContain("about-us", JsonSerializer.Serialize(held), StringComparison.Ordinal);

        // Act: the pages first, then the menu, which says what went live with it.
        await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = ids.About });
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = ids.Latte });

            return true;
        });

        var published = await InRequestAsync(tenant, cookies, services => RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = ids.Menu }));
        var repeated = await InRequestAsync(tenant, cookies, services => SaveLinkAsync(services, ids.Menu, "Search", "~/search", publish: true));
        var live = await GetPublishedAsync(tenant, ids.Menu);
        using var visitor = CreateVisitor(tenant, out _);
        var before = await visitor.GetStringAsync("search", TestContext.Current.CancellationToken);

        var unset = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));

        // An index the staff made to find drafts has the name already. Visitors must not get it.
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveIndexProfileTool(), new()
        {
            ["name"] = "Search",
            ["indexName"] = "search",
            ["providerName"] = "Lucene",
            ["type"] = "Content",
            ["indexedContentTypes"] = new[] { "Drink" },
            ["indexLatest"] = true,
        }));

        var search = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SetUpSiteSearchTool(), new() { ["placeholder"] = "What are you looking for?" }));
        var widgetText = await SearchAsync(visitor, "lighthouse", "About us");

        // A type without pages is added to the same index.
        var more = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SetUpSiteSearchTool(), new() { ["contentTypes"] = new[] { "Drink" } }));
        var fieldText = await SearchAsync(visitor, "cardamom", "Latte");
        var stillThere = await SearchAsync(visitor, "lighthouse", "About us");
        var nothing = await visitor.GetStringAsync("search?terms=submarine", TestContext.Current.CancellationToken);
        using var staffIndex = await visitor.GetAsync("search/Search?terms=latte", TestContext.Current.CancellationToken);

        // The indexing at the end of a request leaves the request alone: what runs after it still has its context.
        HttpContext afterIndexing = null;
        await _host.InTenantAsync(tenant.Name, async services =>
        {
            await RunAsync(services, new SynchronizeIndexProfileTool(), new() { ["indexes"] = new[] { "Search 2" } });
            ShellScope.AddDeferredTask(scope =>
            {
                afterIndexing = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext;

                return Task.CompletedTask;
            });
        });

        // Assert
        Assert.Contains("added 'About'", published, StringComparison.Ordinal);
        Assert.DoesNotContain("404", published, StringComparison.Ordinal);
        Assert.Contains("already an item with this text and link", repeated, StringComparison.Ordinal);
        Assert.Contains("about-us", JsonSerializer.Serialize(live), StringComparison.Ordinal);
        Assert.Contains("No default search index", before, StringComparison.Ordinal);
        Assert.Contains("its search is not set up", unset, StringComparison.Ordinal);
        Assert.True(JsonElement.Parse(search).GetProperty("visitorsMaySearch").GetBoolean());
        Assert.Equal(["LandingPage"], JsonElement.Parse(search).GetProperty("contentTypes").EnumerateArray().Select(type => type.GetString()));
        Assert.Equal("Search 2", JsonElement.Parse(search).GetProperty("index").GetString());
        Assert.Equal("Search 2", JsonElement.Parse(more).GetProperty("index").GetString());
        Assert.DoesNotContain("Contents/ContentItems", await staffIndex.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.NotEqual("/search/Search", staffIndex.RequestMessage.RequestUri.AbsolutePath[^14..]);
        Assert.NotNull(afterIndexing);
        Assert.True(widgetText, "A visitor doesn't find a word of a widget.");
        Assert.True(fieldText, "A visitor doesn't find a word of a text field.");
        Assert.True(stillThere, "The first content type is out of the index.");
        Assert.DoesNotContain("About us</", nothing, StringComparison.Ordinal);
    }

    /// <summary>
    /// A page that runs a SQL query needs a transaction of its own, which SQLite only gives when the chat turn holds none.
    /// </summary>
    [Fact]
    public async Task APageWithASqlQuery_IsRenderedInTheTurnThatChangedTheContent()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Queries.Sql");
        var cookies = await SignInAsync(tenant);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Drinks query",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Queries",
                ["Queries"] = new JsonArray(new JsonObject
                {
                    ["Source"] = "Sql",
                    ["Name"] = "AllDrinks",
                    ["Template"] = "select DocumentId from ContentItemIndex where Published = true and ContentType = 'Drink'",
                    ["ReturnContentItems"] = true,
                }),
            }),
        });

        var page = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "Drink",
                ["displayName"] = "Drink",
                ["parts"] = Json("""["TitlePart"]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "LandingPage",
                ["displayName"] = "Landing page",
                ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""),
            });
            await RunAsync(services, new SaveShapeTemplateTool(), new()
            {
                ["name"] = "Content__LandingPage",
                ["content"] = "{% assign drinks = Queries.AllDrinks | query %}{% for drink in drinks %}<p>We pour {{ drink.DisplayText }}</p>{% endfor %}",
            });

            var id = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Our drinks" }, "AutoroutePart": { "Path": "drinks" } }""");

            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = id });

            return id;
        });

        // Act: each turn publishes a drink and then looks at the page that lists the drinks.
        var preview = await InRequestAsync(tenant, cookies, async services =>
        {
            await PublishDrinkAsync(services, "Mocha");

            return await RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = "/drinks" });
        });
        var check = await InRequestAsync(tenant, cookies, async services =>
        {
            await PublishDrinkAsync(services, "Flat white");

            return await RunAsync(services, new CheckSitePagesTool(), new() { ["contentItemIds"] = new[] { page } });
        });

        // Assert
        Assert.Contains("We pour Mocha", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("locked", preview, StringComparison.Ordinal);
        Assert.Contains("\"statusCode\":200", check, StringComparison.Ordinal);
        Assert.DoesNotContain("too long to render", check, StringComparison.Ordinal);
        Assert.DoesNotContain("locked", check, StringComparison.Ordinal);

        static async Task PublishDrinkAsync(IServiceProvider services, string title)
        {
            var id = await CreateAsync(services, $$"""{ "ContentType": "Drink", "TitlePart": { "Title": "{{title}}" } }""");

            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = id });

            // Reading after a change sends the change to the database, which starts the transaction of the turn.
            await RunAsync(services, new SearchForContentsTool(), new() { ["term"] = title, ["contentType"] = "Drink" });
        }
    }

    // The index is filled after the call, so the page is asked again for a while.
    [Fact]
    public async Task ANewDesign_HasItsOwnAddress_ShowsTheWaitingMenu_AndNamesTheWidgetWithTheOldText()
    {
        // Arrange: a site with a published menu, a footer that came with its theme, and a design for the holidays.
        var tenant = await CreateSiteAsync("OrchardCore.Menu", "OrchardCore.Layers");
        var cookies = await SignInAsync(tenant);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Layer",
            ["steps"] = new JsonArray(
                Json("""{ "name": "Layers", "Layers": [{ "Name": "Always", "LayerRule": { "Conditions": [{ "Name": "BooleanCondition", "Value": true }] } }] }"""),
                Json("""{ "name": "Settings", "LayerSettings": { "Zones": ["Footer"] } }""")),
        });

        var ids = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "TextBlock",
                ["displayName"] = "Text block",
                ["stereotype"] = "Widget",
                ["fields"] = Json("""[{ "name": "Text", "fieldType": "HtmlField" }]"""),
            });
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "LandingPage",
                ["displayName"] = "Landing page",
                ["parts"] = Json("""["TitlePart", "AutoroutePart", "FlowPart"]"""),
            });

            var home = await PublishAsync("""{ "ContentType": "LandingPage", "TitlePart": { "Title": "Welcome" } }""");
            var menu = await PublishAsync("""{ "ContentType": "Menu", "TitlePart": { "Title": "Main Menu" }, "AliasPart": { "Alias": "main-menu" } }""");
            var footer = await PublishAsync("""{ "ContentType": "TextBlock", "DisplayText": "Footer", "LayerMetadata": { "Layer": "Always", "Zone": "Footer", "Position": 1, "RenderTitle": false }, "TextBlock": { "Text": { "Html": "<p>Copyright © Your Website 2021</p><p><a href=\"#\">Twitter</a></p>" } } }""");

            await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = home });
            await SaveLinkAsync(services, menu, "Start", "~/", publish: true);

            return (Home: home, Menu: menu, Footer: footer);

            async Task<string> PublishAsync(string contentItem)
                => (await RunAsync(services, new CreateOrUpdateContentTool(), new() { ["contentItem"] = contentItem, ["isDraft"] = false })).Split('\'')[1];
        });

        // Act: the new links wait in the draft of the menu while the site is designed.
        await InRequestAsync(tenant, cookies, services => SaveLinkAsync(services, ids.Menu, "Our drinks", "/drinks", publish: false));
        var holiday = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new CreateThemeProfileTool(), new() { ["name"] = "Holiday" });
            await RunAsync(services, new SaveShapeTemplateTool(), new() { ["name"] = "Content_Summary__Drink", ["content"] = "<p>Snow</p>" });

            return await GetReviewUrlAsync(services);
        });
        var copy = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateThemeProfileTool(), new() { ["name"] = "Holiday 2", ["copyFrom"] = "Holiday" }));
        var created = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateThemeProfileTool(), new() { ["name"] = "Copper Kettle" }));
        var kettle = await InRequestAsync(tenant, cookies, GetReviewUrlAsync);
        var preview = await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = "/" }));
        var check = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        var selected = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SelectThemeProfileTool(), new() { ["profile"] = "Holiday" }));
        using var visitor = CreateVisitor(tenant, out _);
        var live = await visitor.GetStringAsync(string.Empty, TestContext.Current.CancellationToken);

        // Assert: each answer has the address of the profile it is about.
        Assert.Contains(kettle, created, StringComparison.Ordinal);
        Assert.Equal(kettle, JsonElement.Parse(check).GetProperty("reviewUrl").GetString());
        Assert.Contains(holiday, selected, StringComparison.Ordinal);
        Assert.Contains("'Content_Summary__Drink'", copy, StringComparison.Ordinal);

        // The design is seen with the menu it will have, and visitors keep the one that is published.
        Assert.Contains("Our drinks", preview, StringComparison.Ordinal);
        Assert.Contains("Start", live, StringComparison.Ordinal);
        Assert.DoesNotContain("Our drinks", live, StringComparison.Ordinal);
        Assert.Contains("Visitors", JsonElement.Parse(check).GetProperty("site").EnumerateArray().Select(problem => problem.GetString()).Single(problem => problem.Contains(ids.Menu, StringComparison.Ordinal)), StringComparison.Ordinal);

        // The check says how the design leaves the old footer out.
        var widget = JsonElement.Parse(check).GetProperty("site").EnumerateArray().Select(problem => problem.GetString()).Single(problem => problem.Contains(ids.Footer, StringComparison.Ordinal));
        Assert.Contains("'Your Website'", widget, StringComparison.Ordinal);
        Assert.Contains("2021", widget, StringComparison.Ordinal);
        Assert.Contains("'Twitter'", widget, StringComparison.Ordinal);

        var template = widget.Split("with ")[1].Split(". Visitors")[0];
        Assert.Contains("Widget_Wrapper__Zone__Footer", widget, StringComparison.Ordinal);
        var (without, checkWithout) = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveShapeTemplateTool(), new() { ["name"] = "Widget_Wrapper__Zone__Footer", ["content"] = template });

            return (await RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = "/" }), await RunAsync(services, new CheckSitePagesTool(), []));
        });

        Assert.Contains("Your Website", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("Your Website", without, StringComparison.Ordinal);
        Assert.DoesNotContain(ids.Footer, checkWithout, StringComparison.Ordinal);
        Assert.Contains("Your Website", await visitor.GetStringAsync(string.Empty, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new RemoveShapeTemplateTool(), new() { ["name"] = "Widget_Wrapper__Zone__Footer" }));

        // A corrected footer that waits in a draft says so.
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateOrUpdateContentTool(), new()
        {
            ["contentItem"] = $$"""{ "ContentItemId": "{{ids.Footer}}", "ContentType": "TextBlock", "TextBlock": { "Text": { "Html": "<p>Copper Kettle</p>" } } }""",
            ["isDraft"] = true,
        }));

        // A menu that isn't published at all is seen in the preview only.
        await InRequestAsync(tenant, cookies, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.UnpublishAsync(await contentManager.GetAsync(ids.Menu, VersionOptions.Latest));

            return true;
        });
        var again = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        Assert.Contains("Visitors get no menu", again, StringComparison.Ordinal);
        Assert.Contains("draft", JsonElement.Parse(again).GetProperty("site").EnumerateArray().Select(problem => problem.GetString()).Single(problem => problem.Contains(ids.Footer, StringComparison.Ordinal)), StringComparison.Ordinal);

        async Task<string> GetReviewUrlAsync(IServiceProvider services)
            => $"{tenant.BaseAddress.AbsolutePath.TrimEnd('/')}/Admin/appearance-and-styling/{(await services.GetRequiredService<IThemeProfileManager>().GetCurrentAsync()).ProfileId}";
    }

    [Fact]
    public async Task AStarterDesign_DrawsTheWholeSiteWithOneCall_AndKeepsWhatItIsGiven()
    {
        // Arrange: a page, a list whose items are drafts, and a footer that came with the theme.
        var tenant = await CreateSiteAsync("OrchardCore.Menu", "OrchardCore.Layers");
        var cookies = await SignInAsync(tenant);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Layer",
            ["steps"] = new JsonArray(
                Json("""{ "name": "Layers", "Layers": [{ "Name": "Always", "LayerRule": { "Conditions": [{ "Name": "BooleanCondition", "Value": true }] } }] }"""),
                Json("""{ "name": "Settings", "LayerSettings": { "Zones": ["Footer"] } }""")),
        });

        await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "TextBlock", ["displayName"] = "Text block", ["stereotype"] = "Widget", ["fields"] = Json("""[{ "name": "Text", "fieldType": "HtmlField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "LandingPage", ["displayName"] = "Landing page", ["parts"] = Json("""["TitlePart", "AutoroutePart", "FlowPart"]"""), ["fields"] = Json("""[{ "name": "Subtitle", "fieldType": "TextField" }, { "name": "Note", "fieldType": "TextField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Bouquet", ["displayName"] = "Bouquet", ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""), ["fields"] = Json("""[{ "name": "Cost", "fieldType": "NumericField", "settings": { "NumericFieldSettings": { "Scale": 2 } } }, { "name": "Details", "fieldType": "HtmlField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "BouquetList", ["displayName"] = "Bouquet list", ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Bouquet"], "PageSize": 20 } } }]""") });

            var home = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Flowers for no reason" }, "LandingPage": { "Subtitle": { "Text": "Picked this morning.<script>alert(2)</script>" } } }""");
            var list = await CreateAsync(services, """{ "ContentType": "BouquetList", "TitlePart": { "Title": "Our bouquets" }, "AutoroutePart": { "Path": "bouquets" } }""");
            await CreateAsync(services, """{ "ContentType": "Bouquet", "TitlePart": { "Title": "Meadow" }, "Bouquet": { "Cost": { "Value": 32.5 }, "Details": { "Html": "<p>Cornflower and <em>oat</em>.</p><h2>Care</h2><p>Fresh water daily.</p>" } } }""", list);
            await CreateAsync(services, """{ "ContentType": "TextBlock", "DisplayText": "Footer", "LayerMetadata": { "Layer": "Always", "Zone": "Footer", "Position": 1, "RenderTitle": false }, "TextBlock": { "Text": { "Html": "<p>Copyright © Your Website 2021</p>" } } }""");
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = home });
            await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = home });

            return true;
        });

        // Act
        var designs = JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new ListStarterDesignsTool(), [])));
        var refused = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "hearth", ["newProfile"] = "Petals", ["values"] = Json("""{ "accent": "red; } body { display: none", "heroLink": "javascript:alert(1)", "priceSign": "", "address": "", "hours": "", "phone": "", "email": "" }""") }));
        var applied = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new()
        {
            ["design"] = "hearth",
            ["newProfile"] = "Petals",
            ["values"] = Json("""{ "background": "#ffffff", "accent": "#ffd23f", "priceSign": "$", "phone": "555 0100", "address": "", "hours": "", "email": "", "heroEyebrow": "<script>alert(1)</script>{{ 1 | plus: 1 }}" }"""),
            ["sections"] = Json("""[{ "contentType": "Bouquet", "heading": "This week" }]"""),
        }));
        var home = await PreviewAsync("/");
        var check = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        var again = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "hearth", ["newProfile"] = "Petals", ["values"] = Json("""{ "hours": "Daily, 9 to 5" }""") }));
        var homeAgain = await PreviewAsync("/");
        var profiles = await InRequestAsync(tenant, cookies, services => services.GetRequiredService<IThemeProfileManager>().ListAsync());
        using var visitor = CreateVisitor(tenant, out _);
        var live = await visitor.GetStringAsync(string.Empty, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["hearth", "marquee", "meridian"], designs.GetProperty("designs").EnumerateArray().Select(design => design.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        Assert.True(designs.GetProperty("sectionTypes").TryGetProperty("Bouquet", out _));
        Assert.StartsWith("The change was not made", refused, StringComparison.Ordinal);
        Assert.Contains("#ffd23f", applied, StringComparison.OrdinalIgnoreCase);

        // The page has the site's own content, drafts included, and what was typed is only text.
        Assert.Contains("Flowers for no reason", home, StringComparison.Ordinal);
        Assert.Contains("Picked this morning.", home, StringComparison.Ordinal);
        Assert.Contains("This week", home, StringComparison.Ordinal);
        Assert.Contains("Meadow", home, StringComparison.Ordinal);
        Assert.Contains("$32.50", home, StringComparison.Ordinal);
        Assert.Contains("Cornflower and oat.", home, StringComparison.Ordinal);
        // The bouquet has a page for the rest of its text, so the card stops before the first heading.
        Assert.DoesNotContain("Fresh water daily", home, StringComparison.Ordinal);
        Assert.DoesNotContain(">Note<", home, StringComparison.Ordinal);
        Assert.Contains("555 0100", home, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(", home, StringComparison.Ordinal);
        Assert.Contains("plus: 1", WebUtility.HtmlDecode(home), StringComparison.Ordinal);

        // The design has a footer of its own, so nothing is said about the one it leaves out, nor about drafts it links to.
        Assert.DoesNotContain("Your Website", check, StringComparison.Ordinal);
        Assert.DoesNotContain("answers 404", check, StringComparison.Ordinal);
        Assert.DoesNotContain("too little to style", check, StringComparison.Ordinal);

        // It has no menu yet, so no button for one, and nothing sends the AI off to write templates the design doesn't need.
        Assert.DoesNotContain("hidden on phones", check, StringComparison.Ordinal);
        Assert.DoesNotContain("stillDrawnByTheTheme", check, StringComparison.Ordinal);

        // The second call changes the same profile and keeps the rest.
        Assert.Single(profiles);
        var changed = JsonElement.Parse(again).GetProperty("changed").EnumerateArray().Select(name => name.GetString()).ToArray();
        Assert.Contains("Layout", changed);
        Assert.DoesNotContain("site-design", changed);
        Assert.Contains("Daily, 9 to 5", homeAgain, StringComparison.Ordinal);
        Assert.Contains("555 0100", homeAgain, StringComparison.Ordinal);
        Assert.Contains("This week", homeAgain, StringComparison.Ordinal);
        Assert.DoesNotContain("sd-", live, StringComparison.Ordinal);

        async Task<string> PreviewAsync(string path)
            => JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = path }))).GetProperty("bodyMarkup").GetString();
    }

    // What a real model did: dates as text, a stylesheet that paints over the design, and a sentence about a form to come.
    [Fact]
    public async Task AStarterDesign_ShowsDatesWrittenAsText_AndIsNotPaintedOver_AndAPageAwaitingItsFormIsNamed()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Menu", "OrchardCore.Html");
        var cookies = await SignInAsync(tenant);
        var (home, dated) = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "LandingPage", ["displayName"] = "Landing page", ["parts"] = Json("""["TitlePart", "AutoroutePart", "HtmlBodyPart"]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Event", ["displayName"] = "Event", ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""), ["fields"] = Json("""[{ "name": "DateTime", "displayName": "Date/time", "fieldType": "TextField", "keepAsText": true }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "EventList", ["displayName"] = "Event list", ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Event"], "PageSize": 20 } } }]""") });

            var home = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Bean There" } }""");
            await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Contact" }, "HtmlBodyPart": { "Html": "<p>Say hello.</p><p>The contact form will be added here.</p>" } }""");
            var list = await CreateAsync(services, """{ "ContentType": "EventList", "TitlePart": { "Title": "What's on" } }""");
            var dated = await CreateAsync(services, """{ "ContentType": "Event", "TitlePart": { "Title": "Latte art" }, "Event": { "DateTime": { "Text": "January 15 2199 at 6pm" } } }""", list);
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Special", ["displayName"] = "Special", ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""), ["fields"] = Json("""[{ "name": "Day", "fieldType": "TextField" }, { "name": "Price", "fieldType": "NumericField" }]""") });
            await CreateAsync(services, """{ "ContentType": "Special", "TitlePart": { "Title": "Soup" }, "Special": { "Day": { "Text": "Mondays" }, "Price": { "Value": 7.5 } } }""");
            await CreateAsync(services, """{ "ContentType": "Event", "TitlePart": { "Title": "Open mic" }, "Event": { "DateTime": { "Text": "Every last Friday" } } }""", list);
            await CreateAsync(services, """{ "ContentType": "Event", "TitlePart": { "Title": "Long gone" }, "Event": { "DateTime": { "Text": "January 15 2001 at 6pm" } } }""", list);
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = home });
            await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = home });

            return (home, dated);
        });

        // Act
        var applied = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "hearth", ["newProfile"] = "Beans", ["values"] = Json("""{ "address": "", "hours": "", "phone": "", "email": "", "priceSign": "" }"""), ["sections"] = Json("""[{ "contentType": "Event" }, { "contentType": "Special" }]""") }));
        var homePage = await PreviewAsync(home);
        var datedPage = await PreviewAsync(dated);
        var check = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        var painted = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveSiteResourceTool(), new()
        {
            ["name"] = "site-design-more",
            ["type"] = "Stylesheet",
            ["content"] = ".sd-header { background: #4a2b20; } .sd-footer-about p:not(.sd-footer-name) { display: none; }",
        }));

        // Assert: the next one first, then the one nobody can put in order, and none that is over.
        Assert.Contains("What's on", WebUtility.HtmlDecode(homePage), StringComparison.Ordinal);
        Assert.InRange(homePage.IndexOf("Latte art", StringComparison.Ordinal), 0, homePage.IndexOf("Open mic", StringComparison.Ordinal));
        Assert.Contains("Every last Friday", homePage, StringComparison.Ordinal);
        Assert.DoesNotContain("Long gone", homePage, StringComparison.Ordinal);
        Assert.Contains("2199-01-15T18:00", homePage, StringComparison.Ordinal);
        Assert.Contains("2199-01-15T18:00", datedPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Date/time", datedPage, StringComparison.Ordinal);
        Assert.Contains("the text field DateTime", applied, StringComparison.Ordinal);
        Assert.DoesNotContain("the text field Day", applied, StringComparison.Ordinal);
        Assert.Contains("Mondays", homePage, StringComparison.Ordinal);
        Assert.Contains("The contact form will be added here.", check, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved", painted, StringComparison.Ordinal);
        Assert.Contains("headerBand", painted, StringComparison.Ordinal);

        async Task<string> PreviewAsync(string contentItemId)
            => JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["contentItemId"] = contentItemId }))).GetProperty("bodyMarkup").GetString();
    }

    // What the top of the page can't show in full stays where it is: nothing a page says may get lost.
    // What a model did in a real run: it named the pages of the lists for the sections, gave the times as people write them,
    // left out the contact details it was told, and then saved its own stylesheet and layout over the design.
    [Fact]
    public async Task AStarterDesign_ShowsWhatTheListsHold_AtLocalTimes_AndIsNotSavedOver()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Menu");
        var cookies = await SignInAsync(tenant);

        await _host.InTenantAsync(tenant.Name, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.TimeZoneId = "America/Los_Angeles";
            await siteService.UpdateSiteSettingsAsync(site);

            return true;
        });

        var (home, gathering) = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "LandingPage", ["displayName"] = "Landing page", ["parts"] = Json("""["TitlePart", "AutoroutePart"]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Drink", ["displayName"] = "Drink", ["parts"] = Json("""["TitlePart"]"""), ["fields"] = Json("""[{ "name": "Price", "fieldType": "NumericField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Gathering", ["displayName"] = "Gathering", ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""), ["fields"] = Json("""[{ "name": "EventDate", "fieldType": "DateTimeField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "MenuPage", ["displayName"] = "Menu page", ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Drink"], "PageSize": 20 } } }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "EventsPage", ["displayName"] = "Events page", ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Gathering"], "PageSize": 20 } } }]""") });

            var home = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Bean There" } }""");
            var menu = await CreateAsync(services, """{ "ContentType": "MenuPage", "TitlePart": { "Title": "Our menu" } }""");
            var events = await CreateAsync(services, """{ "ContentType": "EventsPage", "TitlePart": { "Title": "What's on" } }""");
            await CreateAsync(services, """{ "ContentType": "Drink", "TitlePart": { "Title": "Latte" }, "Drink": { "Price": { "Value": 4.5 } } }""", menu);
            await CreateAsync(services, """{ "ContentType": "Drink", "TitlePart": { "Title": "Mocha" }, "Drink": { "Price": { "Value": 5 } } }""", menu);
            var gathering = await CreateAsync(services, """{ "ContentType": "Gathering", "TitlePart": { "Title": "Latte art" }, "Gathering": { "EventDate": { "Value": "2199-01-15T18:00:00Z" } } }""", events);
            await CreateAsync(services, """{ "ContentType": "Gathering", "TitlePart": { "Title": "Cupping" }, "Gathering": { "EventDate": { "Value": "2199-02-20T14:00" } } }""", events);
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = home });
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = gathering });
            await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = home });

            return (home, gathering);
        });
        var arguments = new Dictionary<string, object>
        {
            ["design"] = "hearth",
            ["newProfile"] = "Beans",
            ["values"] = Json("""{ "phone": "555 0100" }"""),
            ["sections"] = Json("""[{ "contentType": "MenuPage", "show": "ListOrder", "count": 1 }, { "contentType": "EventsPage", "show": "Upcoming", "count": 1 }]"""),
        };

        // Act
        var incomplete = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), arguments));
        arguments["values"] = Json("""{ "phone": "555 0100", "address": "1 Main Street", "hours": "Every day 7 to 7", "email": "", "priceSign": "$" }""");
        var applied = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), arguments));
        var homePage = await PreviewAsync(home);
        var gatheringPage = await PreviewAsync(gathering);
        var design = await GetStylesheetAsync();

        var savedOver = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveSiteResourceTool(), new() { ["name"] = "Site-Design", ["type"] = "Stylesheet", ["content"] = ".cafe-hero { padding: 4rem; }" }));
        var savedOverOnPurpose = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveSiteResourceTool(), new() { ["name"] = "site-design", ["content"] = ".cafe-hero { padding: 4rem; }", ["changesDesign"] = true }));
        var turnedOff = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveSiteResourceTool(), new() { ["name"] = "site-design", ["enabled"] = false }));
        var removed = await InRequestAsync(tenant, cookies, services => RunAsync(services, new RemoveSiteResourceTool(), new() { ["name"] = "site-design" }));
        var layout = await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveShapeTemplateTool(), new()
        {
            ["name"] = "Layout",
            ["content"] = """
                <html><head>{% resources type: "Meta" %}{% style name: "bootstrap" %}{% resources type: "HeadLink" %}{% resources type: "Stylesheet" %}{% resources type: "HeadScript" %}</head>
                <body><main class="cafe-main">{% render_body %}</main>{% script name: "bootstrap", at: "Foot" %}{% resources type: "FootScript" %}</body></html>
                """,
        }));
        var layoutRemoved = await InRequestAsync(tenant, cookies, services => RunAsync(services, new RemoveShapeTemplateTool(), new() { ["name"] = "Layout" }));
        var untouched = await GetStylesheetAsync();

        // What an earlier version let the AI do is put right by applying the design again.
        await InRequestAsync(tenant, cookies, async services =>
        {
            var profile = await services.GetRequiredService<IThemeProfileManager>().GetCurrentAsync();
            var item = profile.Items.Single(item => item.Name == "site-design");
            item.Resource.Content = ".cafe-hero { padding: 4rem; }";
            Assert.True((await services.GetRequiredService<IThemeProfileItemManager>().SaveAsync(profile.ProfileId, item, null)).Succeeded);

            return true;
        });
        var again = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "hearth" }));

        // A model reads an item, changes one thing and saves all of it: the time stays the same.
        var read = await InRequestAsync(tenant, cookies, services => RunAsync(services, new GetContentTool(), new() { ["contentItemId"] = gathering }));
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateOrUpdateContentTool(), new() { ["contentItem"] = read }));
        var stored = await _host.InTenantAsync(tenant.Name, async services => ((JsonObject)(await services.GetRequiredService<IContentManager>().GetAsync(gathering, VersionOptions.Latest)).Content)["Gathering"]["EventDate"]["Value"].ToString());

        // Assert
        Assert.StartsWith("Nothing was changed", incomplete, StringComparison.Ordinal);
        Assert.Contains("address, hours, email", incomplete, StringComparison.Ordinal);
        Assert.Contains("MenuPage", applied, StringComparison.Ordinal);
        Assert.All(["Latte", "Mocha", "Latte art", "Cupping", "1 Main Street", "Every day 7 to 7"], text => Assert.Contains(text, homePage, StringComparison.Ordinal));
        Assert.Contains("2199-01-15T18:00", homePage, StringComparison.Ordinal);
        Assert.Contains("2199-02-20T14:00", homePage, StringComparison.Ordinal);
        Assert.Contains("6:00", gatheringPage, StringComparison.Ordinal);
        Assert.DoesNotContain("10:00", gatheringPage, StringComparison.Ordinal);
        Assert.All([savedOver, savedOverOnPurpose, turnedOff], result => Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal));
        Assert.Contains("site-design-more", savedOver, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved", layout, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was removed", removed, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was removed", layoutRemoved, StringComparison.Ordinal);
        Assert.Equal(design, untouched);
        Assert.Equal(design, await GetStylesheetAsync());
        Assert.Contains("site-design", again, StringComparison.Ordinal);
        Assert.Contains("2199-01-15T18:00:00", read, StringComparison.Ordinal);
        Assert.StartsWith("2199-01-16T02:00:00", stored, StringComparison.Ordinal);

        async Task<string> PreviewAsync(string contentItemId)
            => JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["contentItemId"] = contentItemId }))).GetProperty("bodyMarkup").GetString();

        Task<string> GetStylesheetAsync()
            => InRequestAsync(tenant, cookies, async services => (await services.GetRequiredService<IThemeProfileManager>().GetCurrentAsync()).Items.Single(item => item.Name == "site-design").Resource.Content);
    }

    // The site of a real run, with nobody's words to go by: the check compares the design with what the pages say.
    [Fact]
    public async Task AStarterDesignWithoutTheAddressAndTheCurrency_IsNamedByTheCheck_AndPutRightWithTheRestKept()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Menu");
        var cookies = await SignInAsync(tenant);
        var home = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "LandingPage", ["displayName"] = "Landing page", ["parts"] = Json("""["TitlePart", "AutoroutePart", "HtmlBodyPart"]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Drink", ["displayName"] = "Drink", ["parts"] = Json("""["TitlePart"]"""), ["fields"] = Json("""[{ "name": "Price", "fieldType": "NumericField", "settings": { "NumericFieldSettings": { "Scale": 2 } } }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Talk", ["displayName"] = "Talk", ["parts"] = Json("""["TitlePart", "AutoroutePart", "HtmlBodyPart"]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "TalksPage", ["displayName"] = "Talks page", ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Talk"], "PageSize": 20 } } }]""") });

            var home = await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Bean There" } }""");
            await CreateAsync(services, """{ "ContentType": "LandingPage", "TitlePart": { "Title": "Visit us" }, "HtmlBodyPart": { "Html": "<p>We are at 214 Alder Street, Portland.</p><p>Open every day, 7am to 6pm.</p>" } }""");
            await CreateAsync(services, """{ "ContentType": "Drink", "TitlePart": { "Title": "Latte" }, "Drink": { "Price": { "Value": 4.5 } } }""");
            var talks = await CreateAsync(services, """{ "ContentType": "TalksPage", "TitlePart": { "Title": "Talks" } }""");
            await CreateAsync(services, """{ "ContentType": "Talk", "TitlePart": { "Title": "Roasting" }, "HtmlBodyPart": { "Html": "<p>Call the speaker on 503 555 0188.</p>" } }""", talks);
            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = home });
            await RunAsync(services, new SetHomepageTool(), new() { ["contentItemId"] = home });

            return home;
        });

        // Act
        var asked = await ApplyAsync("""{ "accent": "#14532d", "address": "", "hours": "", "phone": "", "email": "" }""", "Beans");
        var applied = await ApplyAsync("""{ "accent": "#14532d", "address": "", "hours": "", "phone": "", "email": "", "priceSign": "" }""", "Beans");
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new SaveSiteResourceTool(), new() { ["name"] = "site-design-more", ["type"] = "Stylesheet", ["content"] = ".mine { padding: 1rem; }" }));
        var check = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        await ApplyAsync("""{ "Address": "", "address": "214 Alder Street, Portland", "hours": "Every day, 7am to 6pm", "priceSign": "$" }""");
        var checkAgain = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        var homePage = JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["contentItemId"] = home }))).GetProperty("bodyMarkup").GetString();
        var profile = await InRequestAsync(tenant, cookies, services => services.GetRequiredService<IThemeProfileManager>().GetCurrentAsync());

        // Assert: nothing on the site says which currency it is, so it is asked for and never guessed.
        Assert.StartsWith("Nothing was changed", asked, StringComparison.Ordinal);
        Assert.Contains("priceSign", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("$", asked, StringComparison.Ordinal);
        Assert.Contains("Latte", applied, StringComparison.Ordinal);
        Assert.Contains("has the design 'Hearth'", applied, StringComparison.Ordinal);

        Assert.Contains("214 Alder Street", check, StringComparison.Ordinal);
        Assert.Contains("7am to 6pm", check, StringComparison.Ordinal);
        Assert.Contains("priceSign", check, StringComparison.Ordinal);
        Assert.DoesNotContain("503 555 0188", check, StringComparison.Ordinal);

        Assert.DoesNotContain("214 Alder Street", checkAgain, StringComparison.Ordinal);
        Assert.DoesNotContain("priceSign", checkAgain, StringComparison.Ordinal);
        Assert.Contains("$4.50", homePage, StringComparison.Ordinal);
        Assert.Contains("214 Alder Street, Portland", homePage, StringComparison.Ordinal);
        Assert.Contains("Every day, 7am to 6pm", homePage, StringComparison.Ordinal);
        Assert.Equal("#14532d", profile.StarterDesign.Settings.Values["accent"]);
        Assert.Equal("Drink", Assert.Single(profile.StarterDesign.Settings.Sections).ContentType);
        Assert.Contains(profile.Items, item => item.Name == "site-design-more" && item.Resource.Content.Contains(".mine", StringComparison.Ordinal));

        Task<string> ApplyAsync(string values, string newProfile = null)
        {
            var arguments = new Dictionary<string, object> { ["design"] = "hearth", ["values"] = Json(values) };

            if (newProfile is not null)
            {
                arguments["newProfile"] = newProfile;
                arguments["sections"] = Json("""[{ "contentType": "Drink" }]""");
            }

            return InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), arguments));
        }
    }

    [Fact]
    public async Task AStarterDesign_ShowsAllOfAnItemOnItsPage_AndLeavesAProfileItDidNotMakeAlone()
    {
        // Arrange
        var tenant = await CreateSiteAsync("OrchardCore.Menu", "OrchardCore.Media");
        var cookies = await SignInAsync(tenant);
        var words = string.Join(' ', Enumerable.Repeat("petal", 100));
        var (story, notice) = await InRequestAsync(tenant, cookies, async services =>
        {
            foreach (var type in new[] { "Story", "Notice" })
            {
                await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = type, ["displayName"] = type, ["parts"] = Json("""["TitlePart", "AutoroutePart"]"""), ["fields"] = Json("""[{ "name": "Introduction", "fieldType": "HtmlField" }, { "name": "Venue", "fieldType": "TextField" }, { "name": "Files", "fieldType": "MediaField" }, { "name": "More", "fieldType": "LinkField" }]""") });
            }

            var story = await CreateAsync(services, $$"""{ "ContentType": "Story", "TitlePart": { "Title": "A year of flowers" }, "Story": { "Introduction": { "Html": "<p>{{words}} and the <a href=\"/about\">very last word</a>.</p>" }, "Venue": { "Text": "The barn" }, "Files": { "Paths": ["first.jpg", "second.jpg"], "MediaTexts": ["", ""] } } }""");
            var notice = await CreateAsync(services, """{ "ContentType": "Notice", "TitlePart": { "Title": "Closed on Monday" }, "Notice": { "Introduction": { "Html": "<p>We are at the market.</p>" }, "Files": { "Paths": ["map.pdf"], "MediaTexts": [""] } } }""");

            return (story, notice);
        });
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateThemeProfileTool(), new() { ["name"] = "Mine" }));

        // Act
        var taken = await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "meridian", ["newProfile"] = "mine", ["existingItems"] = "replace" }));
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new ApplyStarterDesignTool(), new() { ["design"] = "meridian", ["newProfile"] = "Petals", ["values"] = Json("""{ "address": "", "hours": "", "phone": "", "email": "" }""") }));
        var storyPage = await PreviewAsync(story);
        var noticePage = await PreviewAsync(notice);

        // Assert
        Assert.Contains("There is a profile named 'Mine' already", taken, StringComparison.Ordinal);
        Assert.Contains("very last word</a>", storyPage, StringComparison.Ordinal);
        Assert.DoesNotContain("petal…", storyPage, StringComparison.Ordinal);
        Assert.Contains("The barn", storyPage, StringComparison.Ordinal);
        Assert.Contains("first.jpg", storyPage, StringComparison.Ordinal);
        Assert.Contains("second.jpg", storyPage, StringComparison.Ordinal);

        // A short introduction is shown once, on top, and a document is no picture.
        Assert.Equal(1, noticePage.Split("We are at the market.").Length - 1);
        Assert.Contains("map.pdf", noticePage, StringComparison.Ordinal);
        Assert.DoesNotContain("sd-page-image", noticePage, StringComparison.Ordinal);

        async Task<string> PreviewAsync(string contentItemId)
            => JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["contentItemId"] = contentItemId }))).GetProperty("bodyMarkup").GetString();
    }

    [Fact]
    public async Task APreviewedList_ShowsItsDrafts_AndVisitorsGetThePublishedItems()
    {
        // Arrange: two lists on pages of their own, one drawn by Orchard Core and one by a template, with one published item each.
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);
        var (menu, drafts) = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new()
            {
                ["name"] = "Drink",
                ["displayName"] = "Drink",
                ["parts"] = Json("""["TitlePart"]"""),
            });

            foreach (var type in new[] { "DrinkMenu", "DrinkCards" })
            {
                await RunAsync(services, new SaveContentTypeTool(), new()
                {
                    ["name"] = type,
                    ["displayName"] = type,
                    ["parts"] = Json("""["TitlePart", "AutoroutePart", { "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Drink"], "PageSize": 20 } } }]"""),
                });
            }

            await SaveTemplateAsync(services, "<p>[{{ Model.ContentItem.DisplayText }}]</p>");
            Assert.Contains("is saved", await RunAsync(services, new SaveShapeTemplateTool(), new()
            {
                ["name"] = "Content__DrinkCards",
                ["content"] = "<h1>Cards</h1>{{ Model.ContentItem | list_count }} drinks:{% assign items = Model.ContentItem | list_items %}{% for item in items %} ({{ item.DisplayText }}){% endfor %}",
            }), StringComparison.Ordinal);

            var lists = new List<string>();
            var waiting = new List<string>();

            foreach (var (type, publishedDrink, waitingDrink) in new[] { ("DrinkMenu", "Latte", "Mocha"), ("DrinkCards", "Chai", "Cocoa") })
            {
                var list = await CreateAsync(services, $$"""{ "ContentType": "{{type}}", "TitlePart": { "Title": "Our {{type}}" }, "AutoroutePart": { "Path": "{{type}}" } }""");
                var drink = await CreateAsync(services, $$"""{ "ContentType": "Drink", "TitlePart": { "Title": "{{publishedDrink}}" } }""", list);
                waiting.Add(await CreateAsync(services, $$"""{ "ContentType": "Drink", "TitlePart": { "Title": "{{waitingDrink}}" } }""", list));
                await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = list });
                await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = drink });
                lists.Add(list);
            }

            return (lists[0], waiting);
        });

        // Act
        var preview = await PreviewAsync("/DrinkMenu");
        var cards = await PreviewAsync("/DrinkCards");
        var check = await InRequestAsync(tenant, cookies, services => RunAsync(services, new CheckSitePagesTool(), []));
        using var visitor = CreateVisitor(tenant, out _);
        var live = await visitor.GetStringAsync("DrinkMenu", TestContext.Current.CancellationToken);
        var liveCards = await visitor.GetStringAsync("DrinkCards", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("[Latte]", preview, StringComparison.Ordinal);
        Assert.Contains("[Mocha]", preview, StringComparison.Ordinal);
        Assert.Contains("2 drinks:", cards, StringComparison.Ordinal);
        Assert.Contains("(Chai)", cards, StringComparison.Ordinal);
        Assert.Contains("(Cocoa)", cards, StringComparison.Ordinal);
        Assert.Contains("Latte", live, StringComparison.Ordinal);
        Assert.DoesNotContain("Mocha", live, StringComparison.Ordinal);
        Assert.Contains("Chai", liveCards, StringComparison.Ordinal);
        Assert.DoesNotContain("Cocoa", liveCards, StringComparison.Ordinal);
        Assert.Contains("Drink (2 of 4 are drafts, which only a preview shows)", check, StringComparison.Ordinal);

        // A published item keeps its place in the preview while a change to it waits, and shows the change.
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = drafts[0] }));
        await InRequestAsync(tenant, cookies, services => RunAsync(services, new CreateOrUpdateContentTool(), new()
        {
            ["contentItem"] = $$"""{ "ContentItemId": "{{drafts[0]}}", "ContentType": "Drink", "TitlePart": { "Title": "Iced mocha" } }""",
            ["isDraft"] = true,
        }));
        var changed = await PreviewAsync("/DrinkMenu");
        var liveChanged = await visitor.GetStringAsync("DrinkMenu", TestContext.Current.CancellationToken);
        Assert.Contains("[Iced mocha]", changed, StringComparison.Ordinal);
        Assert.DoesNotContain("[Mocha]", changed, StringComparison.Ordinal);
        Assert.Contains("Mocha", liveChanged, StringComparison.Ordinal);
        Assert.DoesNotContain("Iced mocha", liveChanged, StringComparison.Ordinal);

        // The admin's own list of the page keeps what its filter asks for.
        using var admin = new HttpRequestMessage(HttpMethod.Get, $"Admin/Contents/ContentItems/{menu}/Display?Status=Published");
        admin.Headers.Add("Cookie", cookies);
        using var bare = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = tenant.BaseAddress };
        using var answer = await bare.SendAsync(admin, TestContext.Current.CancellationToken);
        var adminList = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Latte", adminList, StringComparison.Ordinal);
        Assert.DoesNotContain("Iced mocha", adminList, StringComparison.Ordinal);

        async Task<string> PreviewAsync(string path)
            => JsonElement.Parse(await InRequestAsync(tenant, cookies, services => RunAsync(services, new PreviewThemePageTool(), new() { ["path"] = path }))).GetProperty("bodyMarkup").GetString();
    }

    [Fact]
    public async Task EachPageAndFooterPublishedInOneMessage_IsOnTheSite()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);
        using var visitor = CreateVisitor(tenant, out _);
        string[] names = ["one", "two", "three", "four"];
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Layer",
            ["steps"] = new JsonArray(
                Json("""{ "name": "Layers", "Layers": [{ "Name": "Always", "LayerRule": { "Conditions": [{ "Name": "BooleanCondition", "Value": true }] } }] }"""),
                Json("""{ "name": "Settings", "LayerSettings": { "Zones": ["Footer"] } }""")),
        });
        var footer = await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "TextBlock", ["displayName"] = "Text block", ["stereotype"] = "Widget", ["fields"] = Json("""[{ "name": "Text", "fieldType": "HtmlField" }]""") });
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Plain", ["displayName"] = "Plain", ["parts"] = Json("""["TitlePart", "AutoroutePart"]""") });
            var id = await CreateAsync(services, """{ "ContentType": "Plain", "TitlePart": { "Title": "Earlier" }, "AutoroutePart": { "Path": "earlier" } }""");

            await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = id });

            return (await RunAsync(services, new CreateOrUpdateContentTool(), new()
            {
                ["contentItem"] = """{ "ContentType": "TextBlock", "DisplayText": "Footer", "LayerMetadata": { "Layer": "Always", "Zone": "Footer", "Position": 1, "RenderTitle": false }, "TextBlock": { "Text": { "Html": "<p>Your Website</p>" } } }""",
                ["isDraft"] = false,
            })).Split('\'')[1];
        });

        // The site has read its widgets and addresses once.
        Assert.Contains("Your Website", await visitor.GetStringAsync("earlier", TestContext.Current.CancellationToken), StringComparison.Ordinal);

        // Act: the tool calls of a chat message share a scope.
        var ids = await InRequestAsync(tenant, cookies, async services =>
        {
            var created = new List<string>();

            foreach (var name in names)
            {
                created.Add(await CreateAsync(services, $$"""{ "ContentType": "Plain", "TitlePart": { "Title": "Page {{name}}" }, "AutoroutePart": { "Path": "{{name}}" } }"""));
                await RunAsync(services, new PublishContentTool(), new() { ["contentItemId"] = created[^1] });
            }

            await RunAsync(services, new UnpublishContentTool(), new() { ["contentItemId"] = created[1] });
            await RunAsync(services, new DeleteContentTool(), new() { ["contentItemId"] = created[2] });

            foreach (var text in new[] { "First edition", "Second edition" })
            {
                await RunAsync(services, new CreateOrUpdateContentTool(), new()
                {
                    ["contentItem"] = $$"""{ "ContentItemId": "{{footer}}", "ContentType": "TextBlock", "TextBlock": { "Text": { "Html": "<p>{{text}}</p>" } } }""",
                    ["isDraft"] = false,
                });
            }

            return created;
        });

        // Assert
        Assert.Equal(4, ids.Count);

        foreach (var (name, expected) in names.Zip([HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK]))
        {
            using var response = await visitor.GetAsync(name, TestContext.Current.CancellationToken);
            Assert.True(expected == response.StatusCode, $"/{name} answered {response.StatusCode}.");
        }

        var page = await visitor.GetStringAsync("four", TestContext.Current.CancellationToken);
        Assert.Contains("Second edition", page, StringComparison.Ordinal);
        Assert.DoesNotContain("First edition", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAgentAProfileWaitsFor_JoinsWhenItsFeatureIsTurnedOn()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "CrestApps.OrchardCore.AI.Agent");
        await _host.InTenantAsync(tenant.Name, async services =>
        {
            var profiles = services.GetRequiredService<IAIProfileManager>();
            var profile = await profiles.NewAsync();
            profile.Name = "builder";
            profile.Type = AIProfileType.Chat;
            profile.Put(new AgentInvocationMetadata { Names = ["site-configuration-agent"] });
            profile.Put(new LaterAgentsMetadata { Names = ["workflow-agent"] });
            await profiles.CreateAsync(profile);
        });

        // Act
        await _host.EnableFeaturesAsync(tenant.Name, "OrchardCore.ContentTypes");
        var before = await ReadAsync();
        await _host.EnableFeaturesAsync(tenant.Name, "OrchardCore.Workflows");
        var after = await ReadAsync();

        // Assert
        Assert.Equal(["site-configuration-agent"], before.Agents);
        Assert.Equal(["workflow-agent"], before.Waiting);
        Assert.Equal(["site-configuration-agent", "workflow-agent"], after.Agents);
        Assert.Empty(after.Waiting);

        Task<(string[] Agents, string[] Waiting)> ReadAsync()
            => _host.InTenantAsync(tenant.Name, async services =>
            {
                var profile = await services.GetRequiredService<IAIProfileManager>().FindByNameAsync("builder");

                return (profile.GetOrCreate<AgentInvocationMetadata>().Names, profile.GetOrCreate<LaterAgentsMetadata>().Names);
            });
    }

    [Fact]
    public async Task FeaturesTurnedOnAndOffInOneMessage_AreAllChanged_AndReadAsTheyAre()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);
        string[] features = ["OrchardCore.Sitemaps", "OrchardCore.Alias", "OrchardCore.Markdown"];

        // Act: the calls of a chat message share a scope, here with a content item in between that waits to be written.
        var states = await InRequestAsync(tenant, cookies, async services =>
        {
            var read = new List<string>();
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Plain", ["displayName"] = "Plain", ["parts"] = Json("""["TitlePart"]""") });

            foreach (var feature in features)
            {
                await services.GetRequiredService<IContentManager>().CreateAsync(await NewAsync(services, feature), VersionOptions.Draft);
                Assert.Contains("enabled successfully", await RunAsync(services, new EnableFeatureTool(), new() { ["featureIds"] = new HashSet<string> { feature } }), StringComparison.Ordinal);
                read.Add(await RunAsync(services, new GetFeatureTool(), new() { ["featureId"] = feature }));
            }

            read.Add(await RunAsync(services, new FeaturesSearchTool(), new() { ["name"] = "OrchardCore.Sitemaps" }));

            foreach (var feature in features[1..])
            {
                Assert.Contains("disabled successfully", await RunAsync(services, (AIFunction)services.GetRequiredKeyedService<AITool>("disableSiteFeature"), new() { ["featureIds"] = new HashSet<string> { feature } }), StringComparison.Ordinal);
                read.Add(await RunAsync(services, new GetFeatureTool(), new() { ["featureId"] = feature }));
            }

            return read;
        });

        // Assert
        Assert.All(states[..4], state => Assert.Contains("\"isEnabled\":true", state, StringComparison.OrdinalIgnoreCase));
        Assert.All(states[4..], state => Assert.Contains("\"isEnabled\":false", state, StringComparison.OrdinalIgnoreCase));

        var (enabled, items) = await _host.InTenantAsync(tenant.Name, async services =>
            ((await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToArray(),
            await services.GetRequiredService<YSession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Plain" && index.Latest).CountAsync(TestContext.Current.CancellationToken)));

        Assert.Equal(["OrchardCore.Sitemaps"], features.Intersect(enabled));
        Assert.Equal(3, items);

        static async Task<ContentItem> NewAsync(IServiceProvider services, string title)
        {
            var item = await services.GetRequiredService<IContentManager>().NewAsync("Plain");
            item.DisplayText = title;

            return item;
        }
    }

    [Fact]
    public async Task WhatAChatTurnSavesAfterItRestartedTheSite_TakesNoIdOfTheNewOne()
    {
        // Arrange: on SQLite, each running copy of a site counts the IDs of its documents by itself.
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);

        // Act: the turn goes on in the copy it started in, while others already use the one that has the new feature.
        await InRequestAsync(tenant, cookies, async services =>
        {
            await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = "Plain", ["displayName"] = "Plain", ["parts"] = Json("""["TitlePart"]""") });
            Assert.Contains("enabled successfully", await RunAsync(services, new EnableFeatureTool(), new() { ["featureIds"] = new HashSet<string> { "OrchardCore.Sitemaps" } }), StringComparison.Ordinal);
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            var turn = accessor.HttpContext;
            await SaveInNewCopyAsync("visitor 1");
            accessor.HttpContext = turn;
            await CreateAsync(services, """{ "ContentType": "Plain", "TitlePart": { "Title": "turn 1" } }""");
            await CreateAsync(services, """{ "ContentType": "Plain", "TitlePart": { "Title": "turn 2" } }""");
            await SaveInNewCopyAsync("visitor 2");
            accessor.HttpContext = turn;
            await CreateAsync(services, """{ "ContentType": "Plain", "TitlePart": { "Title": "turn 3" } }""");

            return true;
        });
        await SaveInNewCopyAsync("visitor 3");

        // Assert
        var titles = await _host.InTenantAsync(tenant.Name, async services =>
            (await services.GetRequiredService<YSession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Plain" && index.Latest).ListAsync(TestContext.Current.CancellationToken)).Select(item => item.DisplayText).Order().ToArray());
        Assert.Equal(["turn 1", "turn 2", "turn 3", "visitor 1", "visitor 2", "visitor 3"], titles);

        Task SaveInNewCopyAsync(string title)
            => _host.InTenantAsync(tenant.Name, async services =>
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                var item = await contentManager.NewAsync("Plain");
                item.DisplayText = title;
                await contentManager.CreateAsync(item, VersionOptions.Draft);
            });
    }

    [Fact]
    public async Task AList_GetsATypeOfItsOwn_AndIsNotPutOnEveryPage()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);
        const string List = """[{ "part": "ListPart", "settings": { "ListPartSettings": { "ContainedContentTypes": ["Event"] } } }]""";

        // Act
        var (page, pagePart, story, drinks, again, meant, listed, navigation) = await InRequestAsync(tenant, cookies, async services =>
        {
            await SaveAsync("Event", """["TitlePart"]""");
            var page = await SaveAsync("Page", """["TitlePart", "AutoroutePart", "FlowPart"]""", List);
            var pagePart = await RunAsync(services, new SaveContentTypePartTool(), new() { ["contentType"] = "Page", ["part"] = "ListPart" });
            await SaveAsync("Story", """["TitlePart"]""");
            await CreateAsync(services, """{ "ContentType": "Story", "TitlePart": { "Title": "How we started" } }""");
            await CreateAsync(services, """{ "ContentType": "Story", "TitlePart": { "Title": "Our roaster" } }""");
            var story = await SaveAsync("Story", List);
            var drinks = await SaveAsync("EventList", """["TitlePart", "AutoroutePart"]""", List);
            var list = await CreateAsync(services, """{ "ContentType": "EventList", "TitlePart": { "Title": "Events" } }""");
            var again = await SaveAsync("EventList", List);
            var meant = await SaveAsync("Story", List.Replace("\"part\"", "\"onEveryItem\": true, \"part\"", StringComparison.Ordinal));
            var pageId = await CreateAsync(services, """{ "ContentType": "Page", "TitlePart": { "Title": "Visit" } }""");
            var listed = await RunAsync(services, new CreateOrUpdateContentTool(), new() { ["contentItem"] = """{ "ContentType": "Event", "TitlePart": { "Title": "Tasting" } }""", ["isDraft"] = true, ["listContentItemId"] = pageId });

            return (page, pagePart, story, drinks, again, meant, listed, await SaveAsync("MenuItem", """["TitlePart"]"""));

            async Task<string> SaveAsync(string name, params string[] parts)
                => await RunAsync(services, new SaveContentTypeTool(), new() { ["name"] = name, ["displayName"] = name, ["parts"] = new JsonArray([.. parts.SelectMany(part => JsonNode.Parse(part).AsArray().Select(node => node.DeepClone()))]) });
        });

        // Assert
        Assert.All([page, pagePart, story], result => Assert.Contains("would put a list on every", result, StringComparison.Ordinal));
        Assert.All([drinks, again, meant], result => Assert.DoesNotContain("problems", result, StringComparison.Ordinal));
        Assert.Contains("a type of its own", listed, StringComparison.Ordinal);
        Assert.Contains("'MenuItem' is the name of a part of every page", navigation, StringComparison.Ordinal);
        var types = await _host.InTenantAsync(tenant.Name, async services =>
            (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync()).Where(type => type.Parts.Any(part => part.Name == "ListPart")).Select(type => type.Name).Order().ToArray());
        Assert.Equal(["EventList", "Story"], types);
    }

    // The index is filled at the end of the request that asked for it, so there is nothing to wait for.
    private static async Task<bool> SearchAsync(HttpClient visitor, string word, string title)
        => (await visitor.GetStringAsync($"search?terms={word}", TestContext.Current.CancellationToken)).Contains(title, StringComparison.Ordinal);

    private static Task<string> SaveLinkAsync(IServiceProvider services, string menuId, string title, string url, bool publish)
        => RunAsync(services, new SaveMenuItemTool(), new()
        {
            ["menuContentItemId"] = menuId,
            ["contentType"] = "LinkMenuItem",
            ["title"] = title,
            ["url"] = url,
            ["publish"] = publish,
        });

    private Task<ContentItem> GetPublishedAsync(TestTenant tenant, string contentItemId)
        => _host.InTenantAsync(tenant.Name, services => services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Published));

    private Task<int> CountAsync(TestTenant tenant, string contentType)
        => _host.InTenantAsync(tenant.Name, services => services.GetRequiredService<YSession>()
            .QueryIndex<ContentItemIndex>(index => index.ContentType == contentType && index.Latest)
            .CountAsync());

    private static async Task<string> SendAsync(HttpClient visitor, string page, string name, string email)
    {
        var form = page[page.IndexOf("<form", StringComparison.Ordinal)..];
        var action = WebUtility.HtmlDecode(form.Split("action=\"")[1].Split('"')[0]);
        var fields = new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Email"] = email,
            ["Topic"] = "Order",
            ["Message"] = "Do you\nopen early?",
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(form),
        };

        // The browser also sends where the form was, which the refusal and the thanks go back to.
        foreach (var hidden in form.Split("<input").Skip(1).Where(input => input.Contains("type=\"hidden\"", StringComparison.Ordinal) && input.Contains(" name=\"", StringComparison.Ordinal)))
        {
            fields.TryAdd(hidden.Split(" name=\"")[1].Split('"')[0], hidden.Contains("value=\"", StringComparison.Ordinal) ? WebUtility.HtmlDecode(hidden.Split("value=\"")[1].Split('"')[0]) : string.Empty);
        }

        using var content = new FormUrlEncodedContent(fields);
        using var response = await visitor.PostAsync(action, content, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"The form answered {(int)response.StatusCode} at {response.RequestMessage.RequestUri}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private Task<List<ContentItem>> GetMessagesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<YSession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == "ContactMessage" && index.Latest)
            .ListAsync()).ToList());

    private static async Task<string> CreateAsync(IServiceProvider services, string contentItem, string listContentItemId = null)
    {
        var arguments = new Dictionary<string, object> { ["contentItem"] = contentItem, ["isDraft"] = true };

        if (listContentItemId is not null)
        {
            arguments["listContentItemId"] = listContentItemId;
        }

        var result = await RunAsync(services, new CreateOrUpdateContentTool(), arguments);
        var id = result.Split('\'')[1];

        Assert.Contains($"/Contents/ContentItems/{id}/Preview", result, StringComparison.Ordinal);

        return id;
    }

    private static async Task<string> RunAsync(IServiceProvider services, AIFunction tool, Dictionary<string, object> arguments)
    {
        var result = (await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken))?.ToString();

        // What the AI was told, for a test that fails.
        TestContext.Current.TestOutputHelper?.WriteLine($"{tool.Name}: {result}");

        return result;
    }

    private static Task<string> AddFormAsync(IServiceProvider services, string contentItemId, string name, string part = null)
    {
        var arguments = new Dictionary<string, object>
        {
            ["contentItemId"] = contentItemId,
            ["name"] = name,
            ["fields"] = Json("""[{ "label": "Email", "type": "email" }]"""),
        };

        if (part is not null)
        {
            arguments["part"] = part;
        }

        return RunAsync(services, new AddFormToContentItemTool(), arguments);
    }

    private static async Task SaveTemplateAsync(IServiceProvider services, string content)
        => Assert.Contains("is saved in the profile", await RunAsync(services, new SaveShapeTemplateTool(), new() { ["name"] = "Content_Summary__Drink", ["content"] = content }), StringComparison.Ordinal);

    private static JsonNode Json(string json)
        => JsonNode.Parse(json);

    // The tools run in a request of the person who chats, and ask for the pages with that person's cookies.
    private Task<T> InRequestAsync<T>(TestTenant tenant, string cookies, Func<IServiceProvider, Task<T>> operation)
        => InRequestAsync(_host, tenant, cookies, operation);

    internal static Task<T> InRequestAsync<T>(OrchardTestHost host, TestTenant tenant, string cookies, Func<IServiceProvider, Task<T>> operation)
        => host.InTenantAsync(tenant.Name, async services =>
        {
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            var outer = accessor.HttpContext;

            // The same user as the cookies are of, who previews the profile the tools work on.
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services,
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, ((User)user).UserId),
                    new Claim(ClaimTypes.Name, TestSiteLogin.UserName),
                    new Claim(ClaimTypes.Role, "Administrator"),
                ], "Test")),
            };
            httpContext.Request.Scheme = tenant.BaseAddress.Scheme;
            httpContext.Request.Host = new HostString(tenant.BaseAddress.Authority);
            httpContext.Request.PathBase = tenant.BaseAddress.AbsolutePath.TrimEnd('/');
            httpContext.Request.Headers.Cookie = cookies;
            accessor.HttpContext = httpContext;

            try
            {
                return await operation(services);
            }
            finally
            {
                accessor.HttpContext = outer;
            }
        });

    private static HttpClient CreateVisitor(TestTenant tenant, out CookieContainer cookies)
    {
        cookies = new CookieContainer();

        return new HttpClient(new HttpClientHandler { CookieContainer = cookies }) { BaseAddress = tenant.BaseAddress };
    }

    internal static async Task<string> SignInAsync(TestTenant tenant)
    {
        using var http = CreateVisitor(tenant, out var cookies);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LoginForm.UserName"] = TestSiteLogin.UserName,
            ["LoginForm.Password"] = TestSiteLogin.Password,
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(await http.GetStringAsync("Login", TestContext.Current.CancellationToken)),
        });
        using var signedIn = await http.PostAsync("Login", form, TestContext.Current.CancellationToken);

        return cookies.GetCookieHeader(tenant.BaseAddress);
    }

    private async Task<TestTenant> CreateSiteAsync(params string[] otherFeatures)
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. otherFeatures,
            OrchardCoreFeatureIds.RecipesCore,
            "OrchardCore.Autoroute",
            "OrchardCore.Contents",
            "OrchardCore.ContentTypes",
            "OrchardCore.ContentFields",
            "OrchardCore.Title",
            "OrchardCore.Html",
            "OrchardCore.Flows",
            "OrchardCore.Lists",
            "OrchardCore.Forms",
            "OrchardCore.Workflows.Http",
            "OrchardCore.Widgets",
            "OrchardCore.HomeRoute",
            "OrchardCore.Themes",
            "CrestApps.OrchardCore.AI.Agent",
            ThemeDesignerFeatures.ThemeDesigner]);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Site",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray("TheBlogTheme") },
                new JsonObject { ["name"] = "themes", ["site"] = "TheBlogTheme", ["admin"] = "TheAdmin" }),
        });

        return tenant;
    }
}
