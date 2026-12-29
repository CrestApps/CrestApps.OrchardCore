using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.TagHelpers;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The copy of a page the designer's previewer reads, on a real site: it names every template Orchard Core used and the part
/// each one drew, and visitors never see any of it, Dynamic Cache included.
/// </summary>
public sealed class ThemeShapeTraceTests : IClassFixture<SiteResourcesTestHost>
{
    private readonly string _traceId = Guid.NewGuid().ToString("N");
    private readonly OrchardTestHost _host;

    public ThemeShapeTraceTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task ADesignersCopy_NamesTheTemplateOfEachPart_AndVisitorsGetThePageAsItIs()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        using var admin = await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(await _host.InTenantAsync(tenant.Name, services => Task.FromResult(services.GetRequiredService<IOptions<CacheOptions>>().Value.Enabled)));

        // Act: the designer's copy is rendered first, so it would be the one to fill the cache.
        var marked = await GetAsync(admin, "about", isTraced: true);
        var visited = await GetAsync(visitor, "about", isTraced: false);
        var forged = await GetAsync(visitor, "about", isTraced: true);
        var again = await GetAsync(admin, "about", isTraced: true);
        var plain = await GetAsync(admin, "about", isTraced: false);
        var list = await GetAsync(admin, "Admin/Contents/ContentItems?pagesize=1", isTraced: true);

        // Assert
        Assert.Contains("<em>From the cache</em>", visited, StringComparison.Ordinal);
        Assert.DoesNotContain(_traceId, visited, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_traceId, forged, StringComparison.OrdinalIgnoreCase);

        // Without the marks it is the page the designer gets, to the letter.
        Assert.Equal(plain, ThemeShapeMarkers.Read(again, _traceId).Html);

        foreach (var html in new[] { marked, again })
        {
            var preview = ThemePagePreviewer.Parse(html, _traceId);
            var layout = Find(preview, "Layout");
            var page = Find(preview, "Content__Page");
            var part = Find(preview, "Notice__Part");

            Assert.DoesNotContain(_traceId[..12], preview.BodyMarkup + preview.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, layout.Id);
            Assert.EndsWith("Layout.liquid", layout.Source, StringComparison.Ordinal);
            Assert.Equal(ThemeRenderedTemplate.SiteSource, page.Source);
            Assert.Contains($"<!--{page.Id}-->", preview.BodyMarkup, StringComparison.Ordinal);
            Assert.Contains($"<!--{part.Id}--><em>From the cache</em><!--/{part.Id}-->", preview.BodyMarkup, StringComparison.Ordinal);
            Assert.Contains("title=\"about\"", preview.BodyMarkup, StringComparison.Ordinal);
            Assert.Equal(ThemeRenderedPlace.Value, Find(preview, "Title__Tip").Place);
        }

        // Orchard Core draws a pager as one shape under three names, the last of them in code.
        var listPage = ThemePagePreviewer.Parse(list, _traceId);
        var links = Find(listPage, "List");

        Assert.Contains(listPage.RenderedTemplates, template => template.Name == "Pager");
        Assert.True(links.IsDrawnByCode);
        Assert.Contains("Page", links.ModelProperties);
        Assert.Contains(listPage.RenderedTemplates, template => template.Name == "Content_SummaryAdmin" && template.MoreSpecificNames.Count > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADesignersCopy_DoesNotFillTheCacheOfRazorsTagHelpers(bool isTurnedOnByTheTemplate)
    {
        // Arrange: Razor's own cache and distributed-cache elements, which don't use Dynamic Cache.
        var tenant = await CreateSiteAsync();
        var key = Guid.NewGuid().ToString("N");

        // Act
        var results = new[]
        {
            await RenderPageAsync("marked", isMarked: true),
            await RenderPageAsync("plain", isMarked: false),
            await RenderPageAsync("later", isMarked: false),
            await RenderPageAsync("marked again", isMarked: true),
        };

        // Assert: visitors still get what was cached for them, and the designer never does.
        Assert.Equal(["marked, marked", "plain, plain", "plain, plain", "marked again, marked again"], results);

        Task<string> RenderPageAsync(string content, bool isMarked)
            => InRequestAsync(tenant, string.Empty, isMarked ? "Administrator" : "Anonymous", async httpContext =>
            {
                if (isMarked)
                {
                    // The previewer makes up a new one for each page.
                    httpContext.Request.Headers[ThemeShapeTrace.Header] = Guid.NewGuid().ToString("N");
                }

                Assert.Equal(isMarked, await httpContext.RequestServices.GetRequiredService<ThemePrivateRendering>().IsPrivateAsync());

                return $"{await RenderAsync<CacheTagHelper>(httpContext, content)}, {await RenderAsync<DistributedCacheTagHelper>(httpContext, content)}";
            });

        async Task<string> RenderAsync<TTagHelper>(HttpContext httpContext, string content)
            where TTagHelper : CacheTagHelperBase
        {
            var viewContext = new ViewContext { HttpContext = httpContext, RouteData = new RouteData(), ActionDescriptor = new ActionDescriptor() };
            var tagHelper = httpContext.RequestServices.GetRequiredService<ITagHelperFactory>().CreateTagHelper<TTagHelper>(viewContext);

            // A view sets the attributes it has after the tag helper is made.
            if (tagHelper is DistributedCacheTagHelper distributed)
            {
                distributed.Name = key;
            }

            if (isTurnedOnByTheTemplate)
            {
                tagHelper.Enabled = true;
                tagHelper.VaryBy = "language";
            }

            var output = new TagHelperOutput("cache", [], (_, _) => Task.FromResult(new DefaultTagHelperContent().SetHtmlContent(content)));
            await tagHelper.ProcessAsync(new TagHelperContext([], new Dictionary<object, object>(), key), output);
            using var writer = new StringWriter();
            output.Content.WriteTo(writer, HtmlEncoder.Default);

            return writer.ToString();
        }
    }

    [Fact]
    public async Task TheAITools_ReadTheTemplatesOfAPageOfTheSite()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var cookies = await SignInAsync(tenant);

        // Act
        var preview = await RunAsync(tenant, cookies, new PreviewThemePageTool(), new() { ["path"] = "/about" });
        var found = await RunAsync(tenant, cookies, new FindPageTemplatesTool(), new() { ["path"] = "/about", ["text"] = "from the cache" });

        // Assert
        var templates = preview.GetProperty("renderedTemplates").EnumerateArray().Select(template => template.GetProperty("name").GetString()).ToArray();
        var match = Assert.Single(found.GetProperty("matches").EnumerateArray());
        var innermost = match.GetProperty("templatesInnermostFirst")[0].GetInt32();

        Assert.Equal(200, preview.GetProperty("statusCode").GetInt32());
        Assert.Contains("Layout", templates);
        Assert.Contains("Content__Page", templates);
        Assert.Contains("<!--1-->", preview.GetProperty("bodyMarkup").GetString(), StringComparison.Ordinal);
        Assert.Equal("Notice__Part", found.GetProperty("templates").EnumerateArray().Single(template => template.GetProperty("id").GetInt32() == innermost).GetProperty("name").GetString());
    }

    // The tools run in a request of the person who chats, and ask for the page with that person's cookies.
    private Task<JsonElement> RunAsync(TestTenant tenant, string cookies, ThemeDesignTool tool, Dictionary<string, object> arguments)
        => InRequestAsync(tenant, cookies, "Administrator", async httpContext =>
        {
            var result = await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = httpContext.RequestServices }, TestContext.Current.CancellationToken);

            return JsonElement.Parse(result.ToString());
        });

    private Task<T> InRequestAsync<T>(TestTenant tenant, string cookies, string role, Func<HttpContext, Task<T>> operation)
        => _host.InTenantAsync(tenant.Name, async services =>
        {
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            var outer = accessor.HttpContext;
            accessor.HttpContext = CreateHttpContext(services, tenant, cookies, role);

            try
            {
                return await operation(accessor.HttpContext);
            }
            finally
            {
                accessor.HttpContext = outer;
            }
        });

    private static DefaultHttpContext CreateHttpContext(IServiceProvider services, TestTenant tenant, string cookies, string role)
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "designer"), new Claim(ClaimTypes.Role, role)], "Test")),
        };
        httpContext.Request.Scheme = tenant.BaseAddress.Scheme;
        httpContext.Request.Host = new HostString(tenant.BaseAddress.Authority);
        httpContext.Request.PathBase = tenant.BaseAddress.AbsolutePath.TrimEnd('/');
        httpContext.Request.Headers.Cookie = cookies;

        return httpContext;
    }

    private static async Task<string> SignInAsync(TestTenant tenant)
    {
        var cookies = new CookieContainer();
        using var handler = new HttpClientHandler { CookieContainer = cookies, AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { BaseAddress = tenant.BaseAddress };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LoginForm.UserName"] = TestSiteLogin.UserName,
            ["LoginForm.Password"] = TestSiteLogin.Password,
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(await http.GetStringAsync("Login", TestContext.Current.CancellationToken)),
        });
        using var signedIn = await http.PostAsync("Login", form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);

        return cookies.GetCookieHeader(tenant.BaseAddress);
    }

    private static ThemeRenderedTemplate Find(ThemePagePreview preview, string name)
    {
        var template = preview.RenderedTemplates.FirstOrDefault(template => template.Name == name);

        Assert.True(template is not null, $"'{name}' is not in: {string.Join(", ", preview.RenderedTemplates.Select(other => other.Name))}");

        return template;
    }

    private async Task<TestTenant> CreateSiteAsync()
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            OrchardCoreFeatureIds.RecipesCore,
            "OrchardCore.Autoroute",
            "OrchardCore.Contents",
            "OrchardCore.ContentTypes",
            "OrchardCore.DynamicCache",
            "OrchardCore.HomeRoute",
            "OrchardCore.Themes",
            ThemeDesignerConstants.Features.ThemeDesigner);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Site",
            ["steps"] = new JsonArray(
                // The cache reads its mode when the site starts, which turning a feature on makes it do.
                new JsonObject { ["name"] = "settings", ["CacheMode"] = "Enabled" },
                new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray("TheBlogTheme") },
                new JsonObject { ["name"] = "themes", ["site"] = "TheBlogTheme", ["admin"] = "TheAdmin" },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        {
                          "Name": "Page", "DisplayName": "Page", "Settings": { "ContentTypeSettings": { "Listable": true, "Creatable": true } },
                          "ContentTypePartDefinitionRecords": [{ "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} }]
                        }
                      ],
                      "ContentParts": []
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "Templates",
                    ["Templates"] = new JsonObject
                    {
                        ["Content__Page"] = new JsonObject
                        {
                            ["Content"] = """
                                {% capture tip %}{% shape "Title__Tip", text: Model.ContentItem.DisplayText %}{% endcapture %}
                                <h1 title="{{ tip | raw }}">Page</h1>
                                {% cache "notice", expires_after: "00:10:00" %}{% shape "Notice__Part" %}{% endcache %}
                                """,
                        },
                        ["Notice__Part"] = new JsonObject { ["Content"] = "<em>From the cache</em>" },
                        ["Title__Tip"] = new JsonObject { ["Content"] = "{{ Model.Text }}" },
                    },
                },
                new JsonObject { ["name"] = "Content", ["data"] = new JsonArray(CreatePage("home"), CreatePage("about"), CreatePage("contact")) }),
        });

        return tenant;
    }

    private static JsonObject CreatePage(string path)
        => new()
        {
            ["ContentItemId"] = Guid.NewGuid().ToString("N")[..26],
            ["ContentItemVersionId"] = Guid.NewGuid().ToString("N")[..26],
            ["ContentType"] = "Page",
            ["DisplayText"] = path,
            ["Latest"] = true,
            ["Published"] = true,
            ["AutoroutePart"] = new JsonObject { ["Path"] = path },
        };

    private async Task<string> GetAsync(HttpClient client, string address, bool isTraced)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);

        if (isTraced)
        {
            request.Headers.Add(ThemeShapeTrace.Header, _traceId);
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"'{address}' answered {(int)response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
