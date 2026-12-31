using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// The tools give the AI every template of a page, with the part each one drew, however long the page is.
/// </summary>
public sealed class PageTemplateToolsTests
{
    private readonly Mock<IThemeShapeExplorer> _explorer = new();

    [Fact]
    public async Task Preview_ALongPage_ComesInPartsThatLeaveNothingOut()
    {
        // Arrange
        var inner = string.Concat(Enumerable.Range(2, 298).Select(id => $"<!--{id}--><p class=\"part\">{new string('x', 150)}</p><!--/{id}-->"));
        var page = CreatePage($"<!--1--><main>{inner}</main><!--/1-->", 300);
        page.RenderedTemplates[299].Place = ThemeRenderedPlace.Head;

        // Act
        var first = await RunAsync(new PreviewThemePageTool(), page);
        var parts = first.GetProperty("parts").GetInt32();
        var results = new List<JsonElement> { first };

        for (var part = 2; part <= parts; part++)
        {
            results.Add(await RunAsync(new PreviewThemePageTool(), page, ("part", part)));
        }

        // Assert
        Assert.True(parts > 1);
        Assert.Equal(300, first.GetProperty("templatesOnPage").GetInt32());
        Assert.Equal(page.BodyMarkup, string.Concat(results.Select(result => result.GetProperty("bodyMarkup").GetString())));
        Assert.All(results[..^1], result => Assert.Contains("Call again with part", result.GetProperty("next").GetString(), StringComparison.Ordinal));
        Assert.False(results[^1].TryGetProperty("next", out _));
        Assert.All(results.Skip(1), result => Assert.Equal(1, result.GetProperty("startsInside")[0].GetInt32()));
        Assert.Contains(Ids(first), id => id == 300);
        Assert.Equal(Enumerable.Range(1, 300), results.SelectMany(Ids).Distinct().Order());
    }

    [Fact]
    public async Task Preview_ATemplateWithoutAMark_IsListedInTheFirstPart()
    {
        // Arrange
        var page = CreatePage($"<!--1--><p>{new string('x', 15_000)}</p><p>{new string('y', 15_000)}</p><!--2--><b>z</b><!--/2--><!--/1-->", 3);

        // Act
        var first = await RunAsync(new PreviewThemePageTool(), page);
        var second = await RunAsync(new PreviewThemePageTool(), page, ("part", 2));

        // Assert
        Assert.Equal(2, first.GetProperty("parts").GetInt32());
        Assert.Equal([1, 3], Ids(first));
        Assert.Equal([1, 2], Ids(second));
    }

    [Fact]
    public async Task Find_AText_ListsTheTemplatesAroundIt_InnermostFirst()
    {
        // Arrange
        var page = CreatePage("<!--1--><main><!--2--><a class=\"more\">Read <b>more</b></a><!--/2--><!--2--><a class=\"more\">Read <b>more</b></a><!--/2--><!--3--><i>more</i><!--/3--></main><!--/1-->", 4);

        // Act
        var byText = await RunAsync(new FindPageTemplatesTool(), page, ("text", "read more"));
        var byClass = await RunAsync(new FindPageTemplatesTool(), page, ("text", "class=\"more\""));
        var both = await RunAsync(new FindPageTemplatesTool(), page, ("text", "more</"));

        // Assert
        var match = Assert.Single(byText.GetProperty("matches").EnumerateArray());
        Assert.Equal([2, 1], match.GetProperty("templatesInnermostFirst").EnumerateArray().Select(id => id.GetInt32()));
        Assert.Equal(2, match.GetProperty("times").GetInt32());
        Assert.Equal(["Template1", "Template2"], byText.GetProperty("templates").EnumerateArray().Select(template => template.GetProperty("name").GetString()));
        Assert.Single(byClass.GetProperty("matches").EnumerateArray());
        Assert.Equal(2, both.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Find_MoreMatchesThanOneCallReturns_SaysHowManyAreLeft()
    {
        // Arrange
        var page = CreatePage(string.Concat(Enumerable.Range(1, 25).Select(id => $"<!--{id}--><p>Fish &amp; chips</p><!--/{id}-->")), 25);

        // Act
        var first = await RunAsync(new FindPageTemplatesTool(), page, ("text", "Fish & chips"));
        var last = await RunAsync(new FindPageTemplatesTool(), page, ("text", "Fish & chips"), ("skip", 20));

        // Assert
        Assert.Equal(25, first.GetProperty("total").GetInt32());
        Assert.Equal(15, first.GetProperty("left").GetInt32());
        Assert.Equal([21, 22, 23, 24, 25], Ids(last, "templates"));
        Assert.Equal(0, last.GetProperty("left").GetInt32());
    }

    [Fact]
    public async Task List_SaysHowManyShapesAreLeft_AndReadsOn()
    {
        // Arrange
        _explorer
            .Setup(explorer => explorer.ListShapesAsync(ThemeDesignScope.Site, "Content", 100, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(([.. Enumerable.Range(0, 50).Select(i => new ThemeShapeInfo { ShapeType = $"Content{i}" })], 180));

        // Act
        var result = await RunAsync(new ListThemeShapesTool(), null, ("search", "Content"), ("take", 50), ("skip", 100));

        // Assert
        Assert.Equal(30, result.GetProperty("left").GetInt32());
        Assert.Contains("skip 150", result.GetProperty("next").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Source_AVeryLongTemplate_ComesInParts_AndAShorterNameIsPointedOut()
    {
        // Arrange
        var content = string.Concat(Enumerable.Range(0, 5000).Select(i => $"<p>Line {i} of a long template</p>\n"));
        _explorer
            .Setup(explorer => explorer.GetShapeSourceAsync(ThemeDesignScope.Site, "Content__Alias__home", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ThemeShapeSource { ShapeType = "Content", Language = "liquid", Content = content });

        // Act
        var first = await RunAsync(new GetThemeShapeSourceTool(), null, ("shapeType", "Content__Alias__home"));
        var read = string.Empty;

        for (var part = 1; part <= first.GetProperty("parts").GetInt32(); part++)
        {
            read += (await RunAsync(new GetThemeShapeSourceTool(), null, ("shapeType", "Content__Alias__home"), ("part", part))).GetProperty("content").GetString();
        }

        // Assert
        Assert.Equal(content, read);
        Assert.Contains("save yours as 'Content__Alias__home'", first.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    private static IEnumerable<int> Ids(JsonElement result)
        => Ids(result, "renderedTemplates");

    private static IEnumerable<int> Ids(JsonElement result, string property)
        => result.GetProperty(property).EnumerateArray().Select(template => template.GetProperty("id").GetInt32());

    private static ThemePagePreview CreatePage(string markup, int templates)
        => new()
        {
            Path = "/",
            StatusCode = 200,
            BodyMarkup = markup,
            RenderedTemplates = [.. Enumerable.Range(1, templates).Select(id => new ThemeRenderedTemplate { Id = id, Name = $"Template{id}", Source = "Areas/Theme/Views/T.liquid" })],
        };

    private async Task<JsonElement> RunAsync(ThemeDesignTool tool, ThemePagePreview page, params (string Name, object Value)[] arguments)
    {
        var previewer = new Mock<IThemePagePreviewer>();
        previewer.Setup(service => service.RenderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(page);

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(previewer.Object)
            .AddSingleton(_explorer.Object)
            .AddSingleton(Mock.Of<IThemeProfileManager>())
            .BuildServiceProvider();

        var result = await tool.InvokeAsync(
            new AIFunctionArguments(arguments.ToDictionary(argument => argument.Name, argument => argument.Value)) { Services = services },
            TestContext.Current.CancellationToken);

        return JsonElement.Parse(result.ToString());
    }
}
