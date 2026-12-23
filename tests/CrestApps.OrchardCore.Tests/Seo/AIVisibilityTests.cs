using CrestApps.OrchardCore.Seo;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.IndexNow;
using CrestApps.OrchardCore.Seo.LlmsTxt;
using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Providers;
using Microsoft.AspNetCore.Http;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Tests.Seo;

public sealed class AIVisibilityTests
{
    [Fact]
    public async Task LlmsTxtWriter_WritesTheTitleSummaryAndSections()
    {
        // Arrange
        var document = new LlmsTxtDocument
        {
            Title = "Example",
            Summary = "Tools for gardeners.",
        };

        document.GetOrAddSection("docs", "Docs").Links.Add(new LlmsTxtLink
        {
            Title = "Start",
            Url = "https://example.com/start",
            Notes = "Begin here",
        });

        // Act
        var text = await LlmsTxtWriter.WriteAsync(document, "Fallback", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("# Example", text, StringComparison.Ordinal);
        Assert.Contains("> Tools for gardeners.", text, StringComparison.Ordinal);
        Assert.Contains("## Docs", text, StringComparison.Ordinal);
        Assert.Contains("- [Start](https://example.com/start): Begin here", text, StringComparison.Ordinal);

        // The file is the same on every operating system: lines end with a line feed only.
        Assert.DoesNotContain('\r', text);
    }

    [Fact]
    public async Task LlmsTxtWriter_WhenTheDocumentHasNoTitle_UsesTheFallback()
    {
        // Act
        var text = await LlmsTxtWriter.WriteAsync(new LlmsTxtDocument(), "My site", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("# My site", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LlmsTxtWriter_WriteLink_PrefersTheMarkdownVersion()
    {
        // Act
        var item = LlmsTxtWriter.WriteLink(new LlmsTxtLink
        {
            Title = "Post",
            Url = "https://example.com/post",
            MarkdownUrl = "https://example.com/post.md",
        });

        // Assert
        Assert.Equal("- [Post](https://example.com/post.md)", item);
    }

    [Fact]
    public void LlmsTxtWriter_ParseLinks_ReadsListItemsWithAndWithoutDashes()
    {
        // Act
        var links = LlmsTxtWriter.ParseLinks("[Start](/start): Begin here\n- [Docs](/docs)\nnot a link").ToList();

        // Assert
        Assert.Equal(2, links.Count);
        Assert.Equal("/start", links[0].Url);
        Assert.Equal("Begin here", links[0].Notes);
        Assert.Equal("Docs", links[1].Title);
    }

    [Fact]
    public void LlmsTxtWriter_DemoteHeadings_KeepsCodeFencesAsTheyAre()
    {
        // Act
        var markdown = LlmsTxtWriter.DemoteHeadings("# Title\n## Part\n```\n# comment\n```");

        // Assert
        Assert.Contains("### Title", markdown, StringComparison.Ordinal);
        Assert.Contains("### Part", markdown, StringComparison.Ordinal);
        Assert.Contains("\n# comment\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void AICrawlerRobotsWriter_WhenNoPolicyIsChosen_WritesNothing()
    {
        // Act
        var text = WriteRobots(new AICrawlerSettings(), Crawlers());

        // Assert
        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void AICrawlerRobotsWriter_WritesAGroupForEachCrawlerWithAPolicy()
    {
        // Arrange
        var settings = new AICrawlerSettings
        {
            SearchPolicy = AICrawlerPolicy.Allow,
            TrainingPolicy = AICrawlerPolicy.Disallow,
        };

        // Act
        var text = WriteRobots(settings, Crawlers());

        // Assert
        Assert.Equal("User-agent: GPTBot\nDisallow: /\n\nUser-agent: OAI-SearchBot\nAllow: /\nDisallow: /admin\n", text);
    }

    [Fact]
    public void AICrawlerRobotsWriter_GetPolicy_PrefersTheCrawlersOverride()
    {
        // Arrange
        var settings = new AICrawlerSettings { TrainingPolicy = AICrawlerPolicy.Disallow };
        settings.Overrides["GPTBot"] = AICrawlerPolicy.Allow;

        // Act
        var policy = AICrawlerRobotsWriter.GetPolicy(settings, Crawlers()[0]);

        // Assert
        Assert.Equal(AICrawlerPolicy.Allow, policy);
    }

    [Theory]
    [InlineData("https://example.com/blog/post", "https://example.com/blog/post.md")]
    [InlineData("https://example.com/blog/post?page=2#top", "https://example.com/blog/post.md")]
    [InlineData("https://example.com/", "https://example.com/index.md")]
    [InlineData("/about", "/about.md")]
    [InlineData("", null)]
    public void MarkdownPageUrls_ToMarkdownUrl_AddsTheExtension(string pageUrl, string expected)
    {
        // Act
        var url = MarkdownPageUrls.ToMarkdownUrl(pageUrl);

        // Assert
        Assert.Equal(expected, url);
    }

    [Theory]
    [InlineData("/blog/post.md", true, "/blog/post")]
    [InlineData("/index.md", true, "/")]
    [InlineData("/.md", false, null)]
    [InlineData("/blog/post", false, null)]
    public void MarkdownPageUrls_TryGetPagePath_MapsBackToThePage(string markdownPath, bool expected, string expectedPath)
    {
        // Act
        var found = MarkdownPageUrls.TryGetPagePath(markdownPath, out var pagePath);

        // Assert
        Assert.Equal(expected, found);
        Assert.Equal(expectedPath, pagePath);
    }

    [Theory]
    [InlineData("text/markdown", true)]
    [InlineData("text/html, text/markdown;q=0.9", false)]
    [InlineData("text/markdown, text/html", true)]
    [InlineData("text/html", false)]
    [InlineData("*/*", false)]
    public void MarkdownPageMiddleware_AcceptsMarkdown_WhenMarkdownIsPreferred(string accept, bool expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.Accept = accept;

        // Act
        var accepted = MarkdownPageMiddleware.AcceptsMarkdown(context.Request);

        // Assert
        Assert.Equal(expected, accepted);
    }

    [Fact]
    public void Breadcrumb_GetParentPaths_ListsTheParentsShortestFirst()
    {
        // Act
        var paths = BreadcrumbStructuredDataProvider.GetParentPaths("/guides/garden/tools").ToList();

        // Assert
        Assert.Equal(["/guides", "/guides/garden"], paths);
    }

    [Fact]
    public void Breadcrumb_Build_WhenTheTrailHasOneEntry_WritesNothing()
    {
        // Act
        var node = BreadcrumbStructuredDataProvider.Build([("Home", "https://example.com/")], "https://example.com/");

        // Assert
        Assert.Null(node);
    }

    [Fact]
    public void Breadcrumb_Build_NumbersTheEntries()
    {
        // Act
        var node = BreadcrumbStructuredDataProvider.Build(
            [("Home", "https://example.com/"), ("Guides", "https://example.com/guides"), ("Tools", "https://example.com/guides/tools")],
            "https://example.com/guides/tools");

        // Assert
        Assert.NotNull(node);
        Assert.Equal("https://example.com/guides/tools#breadcrumb", JsonLd.GetString(node, "@id"));
        var items = node["itemListElement"]!.AsArray();
        Assert.Equal(3, items.Count);
        Assert.Equal(3, items[2]!["position"]!.GetValue<int>());
        Assert.Equal("Tools", items[2]!["name"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("0123456789abcdef", true)]
    [InlineData("with-dashes-1234", true)]
    [InlineData("short", false)]
    [InlineData("has space 12345", false)]
    [InlineData(null, false)]
    public void IndexNowSettings_IsValidKey_AcceptsLettersDigitsAndDashes(string key, bool expected)
    {
        // Act
        var valid = IndexNowSettings.IsValidKey(key);

        // Assert
        Assert.Equal(expected, valid);
    }

    [Fact]
    public void IndexNowSettings_NewKey_IsValid()
    {
        // Act
        var key = IndexNowSettings.NewKey();

        // Assert
        Assert.Equal(32, key.Length);
        Assert.True(IndexNowSettings.IsValidKey(key));
    }

    [Theory]
    [InlineData("https://api.indexnow.org/indexnow", true)]
    [InlineData("http://api.indexnow.org/indexnow", false)]
    [InlineData("https://example.com/indexnow?key=1", false)]
    [InlineData("not a url", false)]
    public void IndexNowSettings_IsValidEndpoint_RequiresHttps(string endpoint, bool expected)
    {
        // Act
        var valid = IndexNowSettings.IsValidEndpoint(endpoint);

        // Assert
        Assert.Equal(expected, valid);
    }

    [Fact]
    public void IndexNowClient_GetSiteUrls_KeepsTheSitesDistinctUrls()
    {
        // Act
        var urls = IndexNowClient.GetSiteUrls(
            ["https://example.com/a", "https://example.com/a", "https://other.com/b", "ftp://example.com/c", "/relative", "https://EXAMPLE.com/d"],
            "example.com");

        // Assert
        Assert.Equal(["https://example.com/a", "https://EXAMPLE.com/d"], urls);
    }

    [Theory]
    [InlineData("GET", "/0123456789abcdef.txt", "0123456789abcdef")]
    [InlineData("HEAD", "/0123456789abcdef.txt", "0123456789abcdef")]
    [InlineData("POST", "/0123456789abcdef.txt", null)]
    [InlineData("GET", "/robots.txt", null)]
    [InlineData("GET", "/folder/0123456789abcdef.txt", null)]
    [InlineData("GET", "/0123456789abcdef.md", null)]
    public void IndexNowKeyMiddleware_GetRequestedKey_ReadsRootTextFiles(string method, string path, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;

        // Act
        var key = IndexNowKeyMiddleware.GetRequestedKey(context.Request);

        // Assert
        Assert.Equal(expected, key);
    }

    [Fact]
    public void AICrawlerRobotsWriter_Combine_AddsTheSitesCrawlersAfterTheKnownOnes()
    {
        // Arrange
        List<AICrawler> custom =
        [
            new AICrawler { UserAgent = "ExampleBot", Purpose = AICrawlerPurpose.Search },
            new AICrawler { UserAgent = "gptbot", Purpose = AICrawlerPurpose.Search },
            new AICrawler { UserAgent = "Bad Bot", Purpose = AICrawlerPurpose.Search },
        ];

        // Act
        var crawlers = AICrawlerRobotsWriter.Combine(Crawlers(), custom).ToList();

        // Assert: a known user agent keeps its known entry, and one robots.txt cannot name is left out.
        Assert.Equal(["GPTBot", "OAI-SearchBot", "ExampleBot"], crawlers.Select(crawler => crawler.UserAgent));
        Assert.Equal(AICrawlerPurpose.Training, crawlers[0].Purpose);
    }

    [Fact]
    public void AICrawlerRobotsWriter_WritesTheSitesCrawlersWithTheirKind()
    {
        // Arrange
        var settings = new AICrawlerSettings
        {
            SearchPolicy = AICrawlerPolicy.Allow,
            CustomCrawlers = [new AICrawler { UserAgent = "ExampleBot", Purpose = AICrawlerPurpose.Search }],
        };

        // Act
        var text = WriteRobots(settings, AICrawlerRobotsWriter.Combine(Crawlers(), settings.CustomCrawlers));

        // Assert
        Assert.Contains("User-agent: ExampleBot", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AICrawlerRobotsWriter_CopiesTheRulesOfAllRobotsIntoTheGroupOfAnAllowedCrawler()
    {
        // Arrange
        var settings = new AICrawlerSettings { SearchPolicy = AICrawlerPolicy.Allow };
        var builder = new RobotsBuilder().Parse(string.Join('\n',
            "User-agent: *",
            "Disallow: /admin",
            "Disallow: /members",
            "Allow: /members/join",
            "Disallow:",
            "Crawl-delay: 5",
            "User-agent: Bingbot",
            "Disallow: /drafts"));

        // Act
        AICrawlerRobotsWriter.Write(builder, settings, Crawlers(), "/admin");

        // Assert: each rule once, without the empty rule and the rules of other robots.
        Assert.Equal(["Allow: /", "Disallow: /admin", "Disallow: /members", "Allow: /members/join"], Rules(builder, "OAI-SearchBot"));
        Assert.Equal(["Disallow: /admin", "Disallow: /members", "Allow: /members/join", "Disallow:", "Crawl-delay: 5"], Rules(builder, "*"));
        Assert.Equal(["Disallow: /drafts"], Rules(builder, "Bingbot"));
    }

    [Fact]
    public void AICrawlerRobotsWriter_WhenTheSiteBlocksAllRobots_StillLetsAnAllowedCrawlerIn()
    {
        // Arrange
        var settings = new AICrawlerSettings { SearchPolicy = AICrawlerPolicy.Allow };
        var builder = new RobotsBuilder().Parse("User-agent: *\nDisallow: /\nDisallow: /members");

        // Act
        AICrawlerRobotsWriter.Write(builder, settings, Crawlers(), "/admin");

        // Assert
        Assert.Equal(["Allow: /", "Disallow: /admin", "Disallow: /members"], Rules(builder, "OAI-SearchBot"));
        Assert.Equal(["Disallow: /", "Disallow: /members"], Rules(builder, "*"));
    }

    [Fact]
    public void AICrawlerRobotsWriter_AddsToTheGroupAnotherHandlerWrote()
    {
        // Arrange
        var settings = new AICrawlerSettings { SearchPolicy = AICrawlerPolicy.Allow };
        var builder = new RobotsBuilder().Parse("User-agent: oai-searchbot\nDisallow: /drafts");

        // Act
        AICrawlerRobotsWriter.Write(builder, settings, Crawlers(), "/admin");

        // Assert
        Assert.Single(builder.Groups);
        Assert.Equal(["Disallow: /drafts", "Allow: /", "Disallow: /admin"], Rules(builder, "OAI-SearchBot"));
    }

    [Fact]
    public void AICrawlerRobotsWriter_WritesTheContentSignalsForAllRobotsAndForAllowedCrawlers()
    {
        // Arrange
        var settings = new AICrawlerSettings
        {
            SearchPolicy = AICrawlerPolicy.Allow,
            TrainingPolicy = AICrawlerPolicy.Disallow,
            WriteContentSignals = true,
        };
        var builder = new RobotsBuilder();

        // Act
        AICrawlerRobotsWriter.Write(builder, settings, Crawlers(), "/admin");

        // Assert: a crawler with a group of its own does not read the group of all robots.
        Assert.Equal(["Content-Signal: ai-input=yes, ai-train=no"], Rules(builder, "*"));
        Assert.Contains("Content-Signal: ai-input=yes, ai-train=no", Rules(builder, "OAI-SearchBot"));
        Assert.Equal(["Disallow: /"], Rules(builder, "GPTBot"));
    }

    private static string WriteRobots(AICrawlerSettings settings, IEnumerable<AICrawler> crawlers)
    {
        var builder = new RobotsBuilder();

        AICrawlerRobotsWriter.Write(builder, settings, crawlers, "/admin");

        return builder.Build();
    }

    private static IEnumerable<string> Rules(RobotsBuilder builder, string userAgent)
        => builder.ForUserAgent(userAgent).Rules.Select(rule => rule.ToString());

    private static List<AICrawler> Crawlers()
        =>
        [
            new AICrawler { UserAgent = "GPTBot", Owner = "OpenAI", Purpose = AICrawlerPurpose.Training },
            new AICrawler { UserAgent = "OAI-SearchBot", Owner = "OpenAI", Purpose = AICrawlerPurpose.Search },
        ];
}
