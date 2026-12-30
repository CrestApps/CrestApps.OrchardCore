using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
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
        Assert.Contains("widget-input widget-align-justify widget-size-100", contactPage, StringComparison.Ordinal);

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
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services,
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "designer"),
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

    private static async Task<string> SignInAsync(TestTenant tenant)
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

    private async Task<TestTenant> CreateSiteAsync()
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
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
            ThemeDesignerConstants.Features.ThemeDesigner);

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
