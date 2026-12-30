using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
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
using OrchardCore.Environment.Shell.Scope;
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
        Assert.Contains("A list on the page is empty", drafts, StringComparison.Ordinal);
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

        // No template takes out what a widget says.
        var widget = JsonElement.Parse(check).GetProperty("site").EnumerateArray().Select(problem => problem.GetString()).Single(problem => problem.Contains(ids.Footer, StringComparison.Ordinal));
        Assert.Contains("'Your Website'", widget, StringComparison.Ordinal);
        Assert.Contains("2021", widget, StringComparison.Ordinal);
        Assert.Contains("'Twitter'", widget, StringComparison.Ordinal);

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

    private static async Task<bool> SearchAsync(HttpClient visitor, string word, string title)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if ((await visitor.GetStringAsync($"search?terms={word}", TestContext.Current.CancellationToken)).Contains(title, StringComparison.Ordinal))
            {
                return true;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }


        return false;
    }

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
        => _host.InTenantAsync(tenant.Name, async services =>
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
            ThemeDesignerConstants.Features.ThemeDesigner]);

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
