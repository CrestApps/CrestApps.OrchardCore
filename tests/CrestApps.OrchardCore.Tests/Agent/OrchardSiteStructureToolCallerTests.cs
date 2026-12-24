using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.Seo;
using CrestApps.OrchardCore.AI.Agent.Sitemaps;
using CrestApps.OrchardCore.AI.Agent.Taxonomies;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.Seo;
using OrchardCore.Settings;
using OrchardCore.Sitemaps.Cache;
using OrchardCore.Sitemaps.Services;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The tools for addresses, the home page, menus, taxonomies, robots.txt and sitemaps check no permission themselves: a tool that
/// changes a menu runs for a caller who is not signed in and holds no permission, because its rule decides before the call. Each JSON schema takes no argument it does not declare and
/// describes each argument.
/// </summary>
public sealed class OrchardSiteStructureToolCallerTests
{
    public static TheoryData<string> ToolNames =>
    [
        GetContentItemTool.TheName,
        SetHomepageTool.TheName,
        GetMenuTreeTool.TheName,
        GetTaxonomyTermsTool.TheName,
        SaveTaxonomyTermTool.TheName,
        DeleteTaxonomyTermTool.TheName,
        GetRobotsTxtTool.TheName,
        ListSitemapsTool.TheName,
        SaveSitemapTool.TheName,
        DeleteSitemapTool.TheName,
    ];

    public static TheoryData<string> MenuToolNames =>
    [
        SaveMenuItemTool.TheName,
        DeleteMenuItemTool.TheName,
    ];

    [Theory]
    [MemberData(nameof(MenuToolNames))]
    public async Task InvokeAsync_MenuToolWhenNobodyIsSignedInAndNoPermissionIsGranted_RunsWithoutAPermissionCheck(string toolName)
    {
        // Arrange
        var doubles = new Doubles();
        var services = doubles.BuildServices(signedIn: false, authorized: false);
        var (tool, arguments) = CreateTool(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert: the tool got as far as finding that the content item is not a menu.
        Assert.Contains("not a menu", result, StringComparison.Ordinal);
        doubles.VerifyNothingChanged();
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    [MemberData(nameof(MenuToolNames))]
    public void JsonSchema_ClosesTheArgumentsAndDescribesEachOne(string toolName)
    {
        // Arrange
        var (tool, _) = CreateTool(toolName);

        // Act
        var schema = tool.JsonSchema;

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal(JsonValueKind.False, schema.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(JsonValueKind.Array, schema.GetProperty("required").ValueKind);

        var properties = schema.GetProperty("properties").EnumerateObject().ToList();

        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString())));
        Assert.All(schema.GetProperty("required").EnumerateArray(), required => Assert.Contains(properties, property => property.Name == required.GetString()));
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) CreateTool(string toolName)
    {
        return toolName switch
        {
            GetContentItemTool.TheName => (new GetContentItemTool(), new() { ["handle"] = "/about-us", ["include"] = new[] { "localizations", "nested" } }),
            SetHomepageTool.TheName => (new SetHomepageTool(), new() { ["contentItemId"] = "item-1" }),
            GetTaxonomyTermsTool.TheName => (new GetTaxonomyTermsTool(), new() { ["taxonomy"] = "item-1" }),
            SaveTaxonomyTermTool.TheName => (new SaveTaxonomyTermTool(), new() { ["taxonomyContentItemId"] = "item-1", ["title"] = "News" }),
            DeleteTaxonomyTermTool.TheName => (new DeleteTaxonomyTermTool(), new() { ["taxonomyContentItemId"] = "item-1", ["termId"] = "term-1" }),
            GetMenuTreeTool.TheName => (new GetMenuTreeTool(), new() { ["menu"] = "item-1" }),
            SaveMenuItemTool.TheName => (new SaveMenuItemTool(), new() { ["menuContentItemId"] = "item-1", ["contentType"] = "LinkMenuItem", ["title"] = "Careers" }),
            DeleteMenuItemTool.TheName => (new DeleteMenuItemTool(), new() { ["menuContentItemId"] = "item-1", ["menuItemId"] = "link-1" }),
            GetRobotsTxtTool.TheName => (new GetRobotsTxtTool(), []),
            ListSitemapsTool.TheName => (new ListSitemapsTool(), []),
            SaveSitemapTool.TheName => (new SaveSitemapTool(), new() { ["name"] = "Blog" }),
            DeleteSitemapTool.TheName => (new DeleteSitemapTool(), new() { ["sitemapId"] = "sitemap-1" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The tool has no test arguments."),
        };
    }

    /// <summary>
    /// The services the tools read. Every service that changes the site is strict or verified, so a call that should
    /// have stopped early but still changed something fails the test.
    /// </summary>
    private sealed class Doubles
    {
        private readonly Mock<IContentManager> _contentManager = new();
        private readonly Mock<ISiteService> _siteService = new();
        private readonly Mock<ISitemapManager> _sitemapManager = new(MockBehavior.Strict);
        private readonly Mock<ISitemapCacheProvider> _sitemapCacheProvider = new(MockBehavior.Strict);

        public ServiceProvider BuildServices(bool signedIn, bool authorized)
        {
            var contentItem = new ContentItem
            {
                ContentItemId = "item-1",
                ContentItemVersionId = "version-1",
                ContentType = "Page",
                DisplayText = "About",
                Latest = true,
                Published = true,
            };

            var typeDefinition = new ContentTypeDefinitionBuilder()
                .WithName("Page")
                .WithPart("TitlePart")
                .Build();

            _contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>())).ReturnsAsync(contentItem);

            var contentDefinitionManager = new Mock<IContentDefinitionManager>();
            contentDefinitionManager.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync(typeDefinition);

            var handleManager = new Mock<IContentHandleManager>();
            handleManager.Setup(manager => manager.GetContentItemIdAsync(It.IsAny<string>())).ReturnsAsync("item-1");

            var robotsFileService = new Mock<IRobotsFileService>();
            robotsFileService.Setup(service => service.GetAsync()).ReturnsAsync(RobotsFile.FromContent("User-agent: *\n"));

            var services = AgentToolTestContext.CreateServices(signedIn, (_, _) => authorized);

            services.AddSingleton(_contentManager.Object);
            services.AddSingleton(contentDefinitionManager.Object);
            services.AddSingleton(handleManager.Object);
            services.AddSingleton(robotsFileService.Object);
            services.AddSingleton(_siteService.Object);
            services.AddSingleton(_sitemapManager.Object);
            services.AddSingleton(_sitemapCacheProvider.Object);

            return services.BuildServiceProvider();
        }

        public void VerifyNothingChanged()
        {
            _contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
            _contentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
            _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
            _contentManager.Verify(manager => manager.NewAsync(It.IsAny<string>()), Times.Never);
            _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
            _siteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
            _sitemapManager.VerifyNoOtherCalls();
            _sitemapCacheProvider.VerifyNoOtherCalls();
        }
    }
}
