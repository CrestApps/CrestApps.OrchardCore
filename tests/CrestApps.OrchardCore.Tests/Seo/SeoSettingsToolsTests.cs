using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using Microsoft.Extensions.AI;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Environment.Cache;
using OrchardCore.Modules.FileProviders;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The SEO Expert's settings tools read the settings when called with no arguments, change only the arguments given,
/// and change nothing when an argument is wrong.
/// </summary>
public sealed class SeoSettingsToolsTests
{
    private readonly SeoToolHarness _harness = new();

    public SeoSettingsToolsTests()
    {
        _harness.AddPageType("BlogPost").AddPageType("Page");
        _harness.AddCheck("content.title");
        _harness.AddCheck("content.keyphrase-density");
        _harness.Services.AddSingleton(Mock.Of<ISignal>());
    }

    [Fact]
    public async Task ConfigureSeoAudits_WithNoArguments_ListsTheChecks()
    {
        // Arrange
        _harness.Site.Put(new SeoAuditSettings { DisabledChecks = ["content.keyphrase-density"] });
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new ConfigureSeoAuditsTool(), services));

        // Assert
        Assert.False(json.GetProperty("saved").GetBoolean());
        var checks = json.GetProperty("checks").EnumerateArray().ToDictionary(check => check.GetProperty("id").GetString(), check => check.GetProperty("enabled").GetBoolean());
        Assert.True(checks["content.title"]);
        Assert.False(checks["content.keyphrase-density"]);
        _harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    [Fact]
    public async Task ConfigureSeoAudits_TurnsChecksOffAndOn_AndKeepsTheOtherSettings()
    {
        // Arrange
        _harness.Site.Put(new SeoAuditSettings { DisabledChecks = ["content.keyphrase-density"], ReauditDays = 14 });
        await using var services = _harness.Build();

        // Act
        await SeoToolHarness.InvokeAsync(new ConfigureSeoAuditsTool(), services, new()
        {
            ["disableChecks"] = new[] { "content.title" },
            ["enableChecks"] = new[] { "content.keyphrase-density" },
            ["contentTypes"] = new[] { "BlogPost" },
        });

        // Assert
        var settings = _harness.Site.As<SeoAuditSettings>();
        Assert.Equal(["content.title"], settings.DisabledChecks);
        Assert.Equal(["BlogPost"], settings.ContentTypes);
        Assert.Equal(14, settings.ReauditDays);
    }

    [Theory]
    [InlineData("disableChecks", "contoso.unknown", "is not a check id")]
    [InlineData("contentTypes", "Widget", "is not a content type with pages")]
    public async Task ConfigureSeoAudits_AWrongValue_ChangesNothing(string argument, string value, string expected)
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new ConfigureSeoAuditsTool(), services, new() { [argument] = new[] { value } });

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
        _harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    [Fact]
    public async Task ConfigureSeoAudits_ANumberOutOfRange_ChangesNothing()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new ConfigureSeoAuditsTool(), services, new() { ["reauditDays"] = 0 });

        // Assert
        Assert.Contains("reauditDays must be a whole number from 1 to 365", result, StringComparison.Ordinal);
        _harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    [Fact]
    public async Task ConfigureLlmsTxt_TurnsTheFilesOn()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new ConfigureLlmsTxtTool(), services, new()
        {
            ["enabled"] = true,
            ["markdownPagesEnabled"] = true,
            ["summary"] = "Contoso sells garden tools.",
            ["contentTypes"] = new[] { "BlogPost" },
            ["optionalContentTypes"] = new[] { "BlogPost", "Page" },
        }));

        // Assert
        Assert.True(json.GetProperty("saved").GetBoolean());
        var settings = _harness.Site.As<LlmsTxtSettings>();
        Assert.True(settings.Enabled);
        Assert.True(settings.MarkdownPagesEnabled);
        Assert.Equal("Contoso sells garden tools.", settings.Summary);

        // A type is listed once: the main list wins.
        Assert.Equal(["Page"], settings.OptionalContentTypes);
    }

    [Fact]
    public async Task ConfigureLlmsTxt_KeyLinksThatAreNotLinks_ChangeNothing()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new ConfigureLlmsTxtTool(), services, new() { ["enabled"] = true, ["keyLinks"] = "the pricing page" });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.False(_harness.Site.As<LlmsTxtSettings>().Enabled);
    }

    [Fact]
    public async Task ConfigureLlmsTxt_PreviewOfAFileThatIsOff_SaysItIsNotServed()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new ConfigureLlmsTxtTool(), services, new() { ["preview"] = "llms.txt" }));

        // Assert
        Assert.False(json.GetProperty("saved").GetBoolean());
        Assert.False(json.GetProperty("preview").GetProperty("served").GetBoolean());
    }

    [Fact]
    public async Task ConfigureIndexNow_TurningItOn_MakesAKey()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var raw = await SeoToolHarness.InvokeAsync(new ConfigureIndexNowTool(), services, new() { ["enabled"] = true });
        var json = AgentToolTestContext.ReadJson(raw);

        // Assert
        var settings = _harness.Site.As<IndexNowSettings>();
        Assert.True(settings.Enabled);
        Assert.True(IndexNowSettings.IsValidKey(settings.Key));
        Assert.Equal($"https://www.example.com/{settings.Key}.txt", json.GetProperty("keyFileUrl").GetString());
    }

    [Fact]
    public async Task ConfigureIndexNow_AnEndpointThatIsNotHttps_ChangesNothing()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new ConfigureIndexNowTool(), services, new() { ["enabled"] = true, ["endpoint"] = "http://www.example.com/indexnow" });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.False(_harness.Site.As<IndexNowSettings>().Enabled);
    }

    [Fact]
    public async Task ConfigureIndexNow_NewKey_ReplacesTheKey()
    {
        // Arrange
        _harness.Site.Put(new IndexNowSettings { Enabled = true, Key = "contoso-key-0001" });
        await using var services = _harness.Build();

        // Act
        await SeoToolHarness.InvokeAsync(new ConfigureIndexNowTool(), services, new() { ["newKey"] = true });

        // Assert
        Assert.NotEqual("contoso-key-0001", _harness.Site.As<IndexNowSettings>().Key);
    }

    [Fact]
    public async Task SubmitToIndexNow_WhenItIsOff_SendsNothing()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new SubmitToIndexNowTool(), services, new() { ["urls"] = new[] { "/blog/spring-sale" } });

        // Assert
        Assert.Contains("turned off", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubmitToIndexNow_ASiteWithoutAPublicAddress_SendsNothing()
    {
        // Arrange
        _harness.Site.BaseUrl = "http://localhost:5000";
        _harness.Site.Put(new IndexNowSettings { Enabled = true, Key = "contoso-key-0001" });
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new SubmitToIndexNowTool(), services, new() { ["urls"] = new[] { "/blog/spring-sale" } });

        // Assert
        Assert.Contains("no public base URL", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfigureAICrawlers_APreset_SetsEveryKindAndClearsTheRulesOfSingleCrawlers()
    {
        // Arrange
        _harness.Site.Put(new AICrawlerSettings { Overrides = new(StringComparer.OrdinalIgnoreCase) { ["CCBot"] = AICrawlerPolicy.Allow } });
        await using var services = BuildWithRobots();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeInShellAsync(new ConfigureAICrawlersTool(), services, new() { ["preset"] = "allowSearchBlockTraining" }));

        // Assert
        var settings = _harness.Site.As<AICrawlerSettings>();
        Assert.Equal(AICrawlerPolicy.Allow, settings.SearchPolicy);
        Assert.Equal(AICrawlerPolicy.Disallow, settings.TrainingPolicy);
        Assert.Empty(settings.Overrides);

        var robots = json.GetProperty("robotsTxt").GetProperty("content").GetString();
        Assert.Contains("GPTBot", robots, StringComparison.Ordinal);
        Assert.Contains("OAI-SearchBot", robots, StringComparison.Ordinal);
        var gptBot = json.GetProperty("crawlers").EnumerateArray().Single(crawler => crawler.GetProperty("userAgent").GetString() == "GPTBot");
        Assert.Equal("disallow", gptBot.GetProperty("rule").GetString());
    }

    [Fact]
    public async Task ConfigureAICrawlers_AddsACustomCrawlerAndGivesOneCrawlerItsOwnRule()
    {
        // Arrange
        await using var services = BuildWithRobots();

        // Act
        await InvokeInShellAsync(new ConfigureAICrawlersTool(), services, new()
        {
            ["addCustomCrawlers"] = new[] { new { userAgent = "ContosoBot", owner = "Contoso", purpose = "training" } },
            ["crawlerPolicies"] = new Dictionary<string, string> { ["ContosoBot"] = "disallow", ["GPTBot"] = "allow" },
        });

        // Assert
        var settings = _harness.Site.As<AICrawlerSettings>();
        var custom = Assert.Single(settings.CustomCrawlers);
        Assert.Equal("ContosoBot", custom.UserAgent);
        Assert.Equal(AICrawlerPurpose.Training, custom.Purpose);
        Assert.Equal(AICrawlerPolicy.Disallow, settings.Overrides["ContosoBot"]);
        Assert.Equal(AICrawlerPolicy.Allow, settings.Overrides["GPTBot"]);
    }

    [Theory]
    [InlineData("addCustomCrawlers", "bad agent")]
    [InlineData("addCustomCrawlers", "GPTBot")]
    [InlineData("crawlerPolicies", "UnknownBot")]
    [InlineData("removeCustomCrawlers", "GPTBot")]
    public async Task ConfigureAICrawlers_AWrongCrawler_ChangesNothing(string argument, string userAgent)
    {
        // Arrange
        await using var services = BuildWithRobots();
        object value = argument switch
        {
            "addCustomCrawlers" => new[] { new { userAgent, purpose = "training" } },
            "crawlerPolicies" => new Dictionary<string, string> { [userAgent] = "allow" },
            _ => new[] { userAgent },
        };

        // Act
        var result = await SeoToolHarness.InvokeAsync(new ConfigureAICrawlersTool(), services, new() { [argument] = value });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        _harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    // The AI crawler provider reads the other robots providers from the shell scope, as it does in a request.
    private async Task<string> InvokeInShellAsync(AIFunction tool, ServiceProvider services, Dictionary<string, object> arguments)
    {
        var shellContext = new ShellContext
        {
            Settings = _harness.ShellSettings,
            ServiceProvider = services,
            IsActivated = true,
        };

        string result = null;

        await new ShellScope(shellContext).UsingAsync(async scope => result = await SeoToolHarness.InvokeAsync(tool, scope.ServiceProvider, arguments));

        return result;
    }

    private ServiceProvider BuildWithRobots()
    {
        var missing = new Mock<IFileInfo>();
        missing.SetupGet(file => file.Exists).Returns(false);
        var staticFiles = new Mock<IStaticFileProvider>();
        staticFiles.Setup(provider => provider.GetFileInfo(It.IsAny<string>())).Returns(missing.Object);

        var crawlerOptions = new AICrawlerOptions();
        new AICrawlerCatalog().Configure(crawlerOptions);

        _harness.Services.AddSingleton(staticFiles.Object);
        _harness.Services.AddSingleton(Options.Create(crawlerOptions));
        _harness.Services.AddSingleton(Options.Create(new AdminOptions()));
        _harness.Services.AddTransient<IRobotsProvider, AICrawlerRobotsProvider>();
        _harness.Services.AddScoped<RobotsTxtReader>();

        return _harness.Build();
    }
}
