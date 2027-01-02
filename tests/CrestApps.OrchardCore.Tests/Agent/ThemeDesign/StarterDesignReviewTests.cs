using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.Tests.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// A second stylesheet may add to a starter design, but not take it apart unless the person asked for that.
/// </summary>
public sealed class StarterDesignReviewTests
{
    private const string Design = """
        :root[data-bs-theme] { --sd-page: #fff; --sd-accent: #7a1f1f; --sd-radius: 1rem; }
        .sd-header { background: var(--sd-header); color: var(--sd-on-header); }
        .sd-header .navbar-toggler { color: var(--sd-on-header); }
        .sd-footer-about p + p { margin: 0; }
        .sd-footer-name { font-weight: 700; }
        .sd-prices .sd-card { border-bottom: 1px dotted; }
        """;

    [Theory]
    [InlineData(".sd-footer-about p:not(.sd-footer-name) { display: none }")]
    [InlineData("@media (max-width: 600px) { .sd-card { visibility: hidden !important; } }")]
    [InlineData(".sd-card { opacity: 0; }")]
    [InlineData(".landing .sd-card { display:none }")]
    [InlineData(".sd-header { .navbar-toggler { display: none; } }")]
    public void WhatHidesAPartOfTheDesign_IsFound(string stylesheet)
    {
        var (hidden, painted) = StarterDesignReview.Find(stylesheet, null, Design);

        Assert.Single(hidden);
        Assert.Empty(painted);
    }

    [Theory]
    [InlineData(".sd-header { background: #4a2b20; }")]
    [InlineData("/* dark */ .sd-header, .mine { background-color: #4a2b20 }")]
    [InlineData(".sd-prices .sd-card { border: 1px solid #ddd; padding: 1rem; }")]
    [InlineData(".sd-card:hover { box-shadow: 0 0 1rem #0003; }")]
    [InlineData(":is(.sd-header, .sd-card) { color: red; }")]
    [InlineData("body { background: #111; }")]
    [InlineData("h1 { color: red; }")]
    [InlineData(":root[data-bs-theme] { --sd-accent: #00f; }")]
    [InlineData(":root { --bs-body-bg: black; }")]
    public void WhatPaintsAPartOfTheDesign_IsFound(string stylesheet)
    {
        var (hidden, painted) = StarterDesignReview.Find(stylesheet, null, Design);

        Assert.Empty(hidden);
        Assert.Single(painted);
    }

    [Theory]
    [InlineData(".mine { background: #4a2b20; } .sd-card .mine { display: none } #offer p { color: red }")]
    [InlineData(".mine p { color: red; } .sd-card.mine { border: 1px solid; }")]
    [InlineData(".sd-card { padding: 2rem; border-radius: 0; border: 0; box-shadow: none; opacity: 0.9; }")]
    [InlineData(".sd-card::before { content: \"}\"; background: url(data:image/svg+xml;utf8,x); display: none; }")]
    [InlineData(":root[data-bs-theme] { --sd-radius: 0; --sd-gap: 2rem; --mine: red; }")]
    [InlineData("@keyframes fade { from { transform: none; } to { transform: scale(2); } } @font-face { font-family: X; src: url(x); }")]
    [InlineData("")]
    public void WhatAddsToTheDesign_IsFine(string stylesheet)
    {
        var (hidden, painted) = StarterDesignReview.Find(stylesheet, null, Design);

        Assert.Empty(hidden);
        Assert.Empty(painted);
    }

    // The design's own stylesheet paints its parts, and so may one the person agreed to before.
    [Fact]
    public void OnlyWhatIsNew_Counts()
    {
        Assert.Empty(StarterDesignReview.Find(Design + ".sd-card { padding: 0; }", Design, Design).Painted);
        Assert.Equal([".sd-header"], StarterDesignReview.Find(Design.Replace("var(--sd-header)", "#000", StringComparison.Ordinal), Design, Design).Painted);
    }

    [Theory]
    [InlineData("site-design-more", "Stylesheet", null, false, true)]
    [InlineData("site-design-more", "Stylesheet", null, true, false)]
    [InlineData("site-design-more", "Stylesheet", "Admin", false, false)]
    [InlineData("site-menu", "Script", null, false, false)]
    public async Task ACall_IsRefused_OnlyForAStylesheetVisitorsSee_AndNobodyAskedFor(string name, string type, string target, bool changesDesign, bool isRefused)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["name"] = name, ["type"] = type, ["content"] = ".sd-header { background: #4a2b20; }", ["changesDesign"] = changesDesign };

        if (target is not null)
        {
            arguments["target"] = target;
        }

        // Act
        var problem = await FindProblemAsync(arguments, CreateProfile());

        // Assert
        Assert.Equal(isRefused, problem is not null);

        if (isRefused)
        {
            Assert.Contains(".sd-header", problem, StringComparison.Ordinal);
            Assert.Contains("headerBand", problem, StringComparison.Ordinal);
        }
    }

    // What the AI did in a real run: it saved its own rules under the name of the design's stylesheet, and the site lost its design.
    [Theory]
    [InlineData("site-design", ".cafe { color: red; }", false, "site-design-more")]
    [InlineData("Site-Design", null, false, "site-design-more")]
    [InlineData("site-design", ".cafe { color: red; }", true, "getSiteResource")]
    [InlineData("site-design", ":root { --sd-page: #000; --sd-accent: #fff; }", true, "getSiteResource")]
    [InlineData("site-design", Design + ".sd-card { display: none; }", true, null)]
    [InlineData("site-design", null, true, null)]
    public async Task TheStylesheetOfTheDesign_IsOnlyChangedWhenAsked_AndNeverReplaced(string name, string content, bool changesDesign, string expected)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["name"] = name, ["changesDesign"] = changesDesign };

        if (content is not null)
        {
            arguments["content"] = content;
        }

        // Act
        var problem = await FindProblemAsync(arguments, CreateProfile());

        // Assert
        if (expected is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.StartsWith("Nothing was saved", problem, StringComparison.Ordinal);
            Assert.Contains(expected, problem, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Layout", "<main class='cafe'></main>", false, true)]
    [InlineData("Layout", "<main class='cafe'></main>", true, false)]
    [InlineData("Layout", "<header class=\"sd-header\"><p class=\"sd-notice\">Closed today</p></header><main class=\"sd-main\"></main>", false, false)]
    [InlineData("MenuItem", "<li></li>", false, false)]
    [InlineData("Content__Drink", "<h1>Latte</h1>", false, true)]
    [InlineData("Content__Drink", "<h1>Latte</h1>", true, false)]
    [InlineData("Content__Drink", "<article class=\"sd-page\"></article>", false, false)]
    [InlineData("Blog__ListPart", "<ul></ul>", false, true)]
    [InlineData("Widget__Quote", "<blockquote></blockquote>", false, false)]
    public void ATemplateOfTheDesign_IsChanged_AndNotReplacedUnlessAsked(string name, string content, bool changesDesign, bool isRefused)
    {
        // Arrange
        var profile = CreateProfile();

        foreach (var (template, source) in new[] { ("Layout", "<header class=\"sd-header\"></header><main class=\"sd-main\"></main><footer class=\"sd-footer\"></footer>"), ("Content", "<div class=\"sd-page\"></div>"), ("ListPart", "<div class=\"sd-list\"></div>"), ("MenuItem", "<li class=\"nav-item\"></li>") })
        {
            profile.Items.Add(new() { Name = template, Kind = ThemeProfileItemKinds.SiteTemplate, Content = source });
            profile.StarterDesign.Items[ThemeProfileContent.GetKey(ThemeProfileItemKinds.SiteTemplate, template)] = "hash";
        }

        var arguments = new AIFunctionArguments { ["changesDesign"] = changesDesign };

        // Act
        var problem = StarterDesignReview.FindTemplateProblem(arguments, profile, ThemeProfileItemKinds.SiteTemplate, name, content);

        // Assert
        Assert.Equal(isRefused, problem is not null);
        Assert.Null(StarterDesignReview.FindTemplateProblem(arguments, profile, ThemeProfileItemKinds.AdminTemplate, name, content));
        Assert.Null(StarterDesignReview.FindTemplateProblem(arguments, new ThemeProfile(), ThemeProfileItemKinds.SiteTemplate, name, content));
    }

    [Fact]
    public void APartOfTheDesign_StaysUnlessThePersonAskedForItToGo()
    {
        var profile = CreateProfile();

        Assert.StartsWith("Nothing was removed", StarterDesignReview.FindRemovalProblem([], profile, ThemeProfileItemKinds.Stylesheet, "SITE-design"), StringComparison.Ordinal);
        Assert.Null(StarterDesignReview.FindRemovalProblem(new() { ["changesDesign"] = true }, profile, ThemeProfileItemKinds.Stylesheet, "site-design"));
        Assert.Null(StarterDesignReview.FindRemovalProblem([], profile, ThemeProfileItemKinds.Stylesheet, "site-design-more"));
        Assert.Null(StarterDesignReview.FindRemovalProblem([], null, ThemeProfileItemKinds.Stylesheet, "site-design"));
    }

    [Fact]
    public async Task AProfileWithoutAStarterDesign_TakesAnyStylesheet()
    {
        var profile = CreateProfile();
        profile.StarterDesign = null;

        Assert.Null(await FindProblemAsync(new() { ["name"] = "mine", ["type"] = "Stylesheet", ["content"] = "body { background: #111; }" }, profile));
    }

    [Fact]
    public void ABackgroundWithoutATextColor_IsNamed()
    {
        const string stylesheet = ".sd-header { background: #4a2b20; } .sd-card { background: #000; color: #fff; } .mine { background: red; } .sd-footer-name { background: none; }";

        Assert.Equal([".sd-header"], StarterDesignReview.FindUnreadable(stylesheet, CreateProfile()));
        Assert.Empty(StarterDesignReview.FindUnreadable(stylesheet, new ThemeProfile()));
    }

    private static async Task<string> FindProblemAsync(AIFunctionArguments arguments, ThemeProfile profile)
    {
        var profiles = new Mock<IThemeProfileManager>();
        profiles.Setup(manager => manager.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(profile);
        var hearth = (await ShippedDesigns.ReadAsync()).Single(design => design.Name == "hearth");
        var designs = new Mock<IThemeStarterDesignManager>();
        designs.Setup(manager => manager.FindAsync("hearth", It.IsAny<CancellationToken>())).ReturnsAsync(hearth);

        return await StarterDesignReview.FindProblemAsync(arguments, profiles.Object, designs.Object);
    }

    private static ThemeProfile CreateProfile()
        => new()
        {
            Items = [new() { Name = "site-design", Kind = ThemeProfileItemKinds.Stylesheet, Resource = new() { Name = "site-design", Type = SiteResourceType.Stylesheet, Content = Design } }],
            StarterDesign = new() { Name = "hearth", Items = { [ThemeProfileContent.GetKey(ThemeProfileItemKinds.Stylesheet, "site-design")] = "hash" } },
        };
}
