using System.Text.RegularExpressions;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using Fluid;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

public sealed class ThemeDesignGuideTemplateTests
{
    [Fact]
    public async Task Guide_RendersItsLiquidExamplesAsText()
    {
        // Arrange: prompt templates are rendered through Liquid, so the guide's own examples must come out as written.
        var path = Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI.Agent", "Templates", "Prompts", "theme-design-guide.md");
        var body = File.ReadAllText(path).Split("---", 3)[2];
        var parser = new FluidParser();

        // Act
        var parsed = parser.TryParse(body, out var template, out var error);
        var output = parsed ? await template.RenderAsync(new TemplateContext()) : null;

        // Assert
        Assert.True(parsed, error);
        Assert.Contains("{{ Model.ContentItem.DisplayText }}", output);
        Assert.Contains("{% resources type: \"FootScript\" %}", output);
        Assert.Contains("{% if Request.Path == \"/\" %}", output);
        Assert.DoesNotContain("{% raw %}", output);
    }

    [Fact]
    public void Guide_FollowsTheRulesTheToolsCheck()
    {
        // Arrange
        var guide = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI.Agent", "Templates", "Prompts", "theme-design-guide.md")).ReplaceLineEndings("\n");
        var templates = Regex.Matches(guide, @"Template `(\w+)`:\n\n```liquid\n(.*?)\n```", RegexOptions.Singleline);
        var stylesheet = Regex.Match(guide, @"```css\n(.*?)\n```", RegexOptions.Singleline).Groups[1].Value;

        // Assert
        Assert.NotEmpty(templates);
        Assert.NotEmpty(stylesheet);
        Assert.Null(ThemeTemplateReview.FindSidewaysScroll(stylesheet));
        Assert.All(templates, template =>
        {
            Assert.Null(ThemeTemplateReview.FindEscapedHtml(template.Groups[2].Value));
            Assert.Null(ThemeTemplateReview.FindMenuMistake(template.Groups[1].Value, template.Groups[2].Value));
        });
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
