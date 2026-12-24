using System.Text.Json.Nodes;
using CrestApps.Core.AI.Memory;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.NLWeb;
using CrestApps.OrchardCore.NLWeb.Models;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Deployment;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Tests.Recipes;

/// <summary>
/// The structured data, NLWeb and AI memory settings travel between sites: each module registers a deployment step that
/// writes its settings into Orchard Core's <c>Settings</c> recipe step under the settings' name, and the written object
/// reads back into an empty site as the same settings.
/// </summary>
public sealed class SiteSettingsPortabilityTests
{
    [Fact]
    public async Task StructuredDataSettings_RoundTrip()
    {
        // Arrange
        var settings = new StructuredDataSettings
        {
            RenderOnPages = false,
            PublisherType = StructuredDataPublisherTypes.Person,
            PublisherName = "Ana Lopez",
            PublisherLogoUrl = "https://example.test/logo.png",
            SameAs = ["https://social.example.test/ana"],
            IncludeSearchAction = false,
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.Seo.DeploymentStartup(), settings);

        // Assert
        Assert.False(imported.RenderOnPages);
        Assert.Equal(StructuredDataPublisherTypes.Person, imported.PublisherType);
        Assert.Equal("Ana Lopez", imported.PublisherName);
        Assert.Equal("https://example.test/logo.png", imported.PublisherLogoUrl);
        Assert.Equal(["https://social.example.test/ana"], imported.SameAs);
        Assert.False(imported.IncludeSearchAction);
        Assert.True(imported.IncludeWebSite);
    }

    [Fact]
    public async Task LlmsTxtSettings_RoundTrip()
    {
        // Arrange
        var settings = new LlmsTxtSettings
        {
            Enabled = true,
            FullEnabled = true,
            MarkdownPagesEnabled = true,
            Title = "Example",
            Summary = "Tools for gardeners.",
            KeyLinks = "[Start](/start): Begin here",
            ContentTypes = ["Article"],
            ItemsPerType = 30,
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.Seo.DeploymentStartup(), settings);

        // Assert
        Assert.True(imported.Enabled);
        Assert.True(imported.FullEnabled);
        Assert.True(imported.MarkdownPagesEnabled);
        Assert.Equal("Example", imported.Title);
        Assert.Equal("Tools for gardeners.", imported.Summary);
        Assert.Equal("[Start](/start): Begin here", imported.KeyLinks);
        Assert.Equal(["Article"], imported.ContentTypes);
        Assert.Equal(30, imported.ItemsPerType);
    }

    [Fact]
    public async Task AICrawlerSettings_RoundTrip()
    {
        // Arrange
        var settings = new AICrawlerSettings
        {
            SearchPolicy = AICrawlerPolicy.Allow,
            TrainingPolicy = AICrawlerPolicy.Disallow,
            CustomCrawlers = [new global::CrestApps.OrchardCore.Seo.AICrawlers.AICrawler { UserAgent = "ExampleBot", Owner = "Example", Purpose = global::CrestApps.OrchardCore.Seo.AICrawlers.AICrawlerPurpose.Search }],
        };
        settings.Overrides["GPTBot"] = AICrawlerPolicy.Allow;

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.Seo.DeploymentStartup(), settings);

        // Assert
        Assert.Equal(AICrawlerPolicy.Allow, imported.SearchPolicy);
        Assert.Equal(AICrawlerPolicy.Disallow, imported.TrainingPolicy);
        Assert.Equal(AICrawlerPolicy.NoRule, imported.UserFetchPolicy);
        Assert.Equal(AICrawlerPolicy.Allow, imported.Overrides["GPTBot"]);
        var custom = Assert.Single(imported.CustomCrawlers);
        Assert.Equal("ExampleBot", custom.UserAgent);
        Assert.Equal(global::CrestApps.OrchardCore.Seo.AICrawlers.AICrawlerPurpose.Search, custom.Purpose);
    }

    [Fact]
    public async Task SeoAuditSettings_RoundTrip()
    {
        // Arrange
        var settings = new SeoAuditSettings
        {
            AuditOnPublish = false,
            ReauditDays = 14,
            ContentTypes = ["Article"],
            DisabledChecks = ["content.readability"],
            MinimumWords = 500,
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.Seo.DeploymentStartup(), settings);

        // Assert
        Assert.False(imported.AuditOnPublish);
        Assert.Equal(14, imported.ReauditDays);
        Assert.Equal(["Article"], imported.ContentTypes);
        Assert.Equal(["content.readability"], imported.DisabledChecks);
        Assert.Equal(500, imported.MinimumWords);
    }

    [Fact]
    public async Task IndexNowSettings_RoundTrip()
    {
        // Arrange
        var settings = new IndexNowSettings
        {
            Enabled = true,
            Key = "0123456789abcdef",
            Endpoint = "https://www.bing.com/indexnow",
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.Seo.DeploymentStartup(), settings);

        // Assert
        Assert.True(imported.Enabled);
        Assert.Equal("0123456789abcdef", imported.Key);
        Assert.Equal("https://www.bing.com/indexnow", imported.Endpoint);
    }

    [Fact]
    public async Task NLWebSettings_RoundTrip()
    {
        // Arrange
        var settings = new NLWebSettings
        {
            IndexProfileNames = ["Articles"],
            ContentTypes = ["Article", "BlogPost"],
            MaxResults = 25,
            DefaultMode = NLWebProtocol.Modes.Summarize,
            RankResults = true,
            AllowGenerate = false,
            DeploymentName = "gpt-4o",
            DataSourceId = "data-source-1",
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.NLWeb.DeploymentStartup(), settings);

        // Assert
        Assert.Equal(["Articles"], imported.IndexProfileNames);
        Assert.Equal(["Article", "BlogPost"], imported.ContentTypes);
        Assert.Equal(25, imported.MaxResults);
        Assert.Equal(NLWebProtocol.Modes.Summarize, imported.DefaultMode);
        Assert.True(imported.RankResults);
        Assert.False(imported.AllowGenerate);
        Assert.Equal("gpt-4o", imported.DeploymentName);
        Assert.Equal("data-source-1", imported.DataSourceId);
    }

    [Fact]
    public async Task AIMemorySettings_RoundTrip()
    {
        // Arrange
        var settings = new AIMemorySettings
        {
            IndexProfileName = "Memories",
            TopN = 8,
        };

        // Act
        var imported = await RoundTripAsync(new global::CrestApps.OrchardCore.AI.Memory.DeploymentStartup(), settings);

        // Assert
        Assert.Equal("Memories", imported.IndexProfileName);
        Assert.Equal(8, imported.TopN);
    }

    [Fact]
    public async Task ThemeBrandingSettings_RoundTrip()
    {
        // Arrange
        var settings = new global::CrestApps.OrchardCore.Theming.Models.ThemeBrandingSettings
        {
            ShowSiteName = false,
            ShowLogo = true,
            LogoPath = "site-theme/logo-1.png",
            DarkLogoPath = "site-theme/logo-2.png",
        };

        // Act
        // The feature also exports its color schemes, and that source needs their manager.
        var imported = await RoundTripAsync(
            new global::CrestApps.OrchardCore.Theming.DeploymentStartup(),
            settings,
            services => services.AddSingleton(Mock.Of<INamedCatalogManager<global::CrestApps.OrchardCore.Theming.Models.ThemeScheme>>()));

        // Assert
        Assert.False(imported.ShowSiteName);
        Assert.True(imported.ShowLogo);
        Assert.Equal("site-theme/logo-1.png", imported.LogoPath);
        Assert.Equal("site-theme/logo-2.png", imported.DarkLogoPath);
    }

    private static async Task<T> RoundTripAsync<T>(StartupBase startup, T settings, Action<IServiceCollection> configureServices = null)
        where T : class, new()
    {
        var source = new SiteSettings();

        source.Put(settings);

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(source);

        var services = new ServiceCollection();

        services.AddSingleton(siteService.Object);
        startup.ConfigureServices(services);
        configureServices?.Invoke(services);

        await using var provider = services.BuildServiceProvider();

        // The module registers the deployment source that writes its settings.
        var deploymentSource = Assert.Single(provider.GetServices<IDeploymentSource>().OfType<SiteSettingsPropertyDeploymentSource<T>>());
        var exported = await RecipeRoundTrip.ExportAsync(deploymentSource, new SiteSettingsPropertyDeploymentStep<T>());

        Assert.Equal("Settings", exported["name"].GetValue<string>());

        // Orchard Core's Settings step stores each member it doesn't know as a site property of the same name.
        var target = new SiteSettings();

        target.Properties[typeof(T).Name] = Assert.IsType<JsonObject>(exported[typeof(T).Name]).DeepClone();

        return target.As<T>();
    }
}
