using System.Globalization;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The marks on the copy of a page the previewer reads say which template drew which part, and leave nothing behind
/// wherever a shape was rendered.
/// </summary>
public sealed class ThemeShapeMarkersTests
{
    private const string TraceId = "0123456789abcdef0123456789abcdef";

    private int _number;

    [Fact]
    public void Parse_TellsWhichTemplateDrewEachPart()
    {
        // Arrange
        var post = Mark("Content_Summary__BlogPost", "<article>One</article>");
        var pager = Mark("Pager", "<ul><li>2</li></ul>");
        var html = Mark("Layout", $"<!DOCTYPE html><html><head>{Mark("HeadMeta", "<meta name=\"a\">")}</head><body class=\"page\"><main>{post} {post}{pager}</main></body></html>");

        // Act
        var preview = ThemePagePreviewer.Parse(html, TraceId);

        // Assert
        Assert.Equal(["Layout", "HeadMeta", "Content_Summary__BlogPost", "Pager"], preview.RenderedTemplates.Select(template => template.Name));
        Assert.Equal([1, 2, 3, 4], preview.RenderedTemplates.Select(template => template.Id));
        Assert.Equal([ThemeRenderedPlace.Body, ThemeRenderedPlace.Head, ThemeRenderedPlace.Body, ThemeRenderedPlace.Body], preview.RenderedTemplates.Select(template => template.Place));
        Assert.Equal(
            "<!--1--><main><!--3--><article>One</article><!--/3--> <!--3--><article>One</article><!--/3--><!--4--><ul><li>2</li></ul><!--/4--></main><!--/1-->",
            preview.BodyMarkup);
    }

    [Fact]
    public void Parse_AShapeInAnAttributeATitleOrAScript_LeavesNoTrace()
    {
        // Arrange
        var html = Mark("Layout",
            $"<html><head><title>{Mark("PageTitle", "Bakery")}</title><link rel=\"stylesheet\" href=\"/{Mark("Path", "a")}.css\"></head>" +
            $"<body><a class='x' title=\"{Mark("Tip", "5 > 4")}\" href=/{Mark("Address", "about")}>Go</a><textarea>{Mark("Text", "t")}</textarea>" +
            $"<script>var a = '{Mark("Json", "b")}';</script><!-- {Mark("Hidden", "c")} --><p>{Mark("After", "d")}</p></body></html>");

        // Act
        var preview = ThemePagePreviewer.Parse(html, TraceId);

        // Assert
        Assert.Equal("Bakery", preview.Title);
        Assert.Equal(["/a.css"], preview.Stylesheets);
        Assert.Equal("<!--1--><a class='x' title=\"5 > 4\" href=/about>Go</a><textarea>t</textarea><p><!--9-->d<!--/9--></p><!--/1-->", preview.BodyMarkup);
        Assert.All(preview.RenderedTemplates.Where(template => template.Name is not ("Layout" or "After")), template => Assert.Equal(ThemeRenderedPlace.Value, template.Place));
        Assert.Equal(9, preview.RenderedTemplates.Count);
    }

    [Fact]
    public void Parse_MarksThatWereEncodedCasedOrCutOff_LeaveNoTrace()
    {
        // Arrange: filters change the text a shape gave them.
        var upper = Mark("Upper", "x").ToUpperInvariant();
        var whole = Mark("Cut", "Some text that is long");
        var html = $"<body><b>{upper}</b><i>{whole[..60]}...</i><u>{whole[..^5]}...</u></body>";

        // Act
        var preview = ThemePagePreviewer.Parse(html, TraceId);

        // Assert
        Assert.DoesNotContain(TraceId[..12], preview.BodyMarkup, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("<b><!--1-->X<!--/1--></b><i>...</i><u><!--2-->Some text that is long...</u><!--/2-->", preview.BodyMarkup);
    }

    [Fact]
    public void Parse_AMarkWithAnotherId_IsTextOfThePage()
    {
        // Arrange
        var forged = ThemeShapeMarkers.Wrap(new string('f', 32), 1, new ThemeRenderedTemplate { Name = "Forged" }, "x", []);

        // Act
        var preview = ThemePagePreviewer.Parse($"<body>{forged}\u00011\u0003<!--7--></body>", TraceId);

        // Assert
        Assert.Empty(preview.RenderedTemplates);
        Assert.Equal(forged + "1", preview.BodyMarkup);
    }

    [Fact]
    public void Parse_KeepsEveryTemplateAndEveryNameOfABigPage()
    {
        // Arrange
        var names = Enumerable.Range(0, 30).Select(i => $"Content__Alias__{i}").ToArray();
        var parts = Enumerable.Range(0, 300).Select(i => Mark($"Part{i}", new string('x', 200), names));

        // Act
        var preview = ThemePagePreviewer.Parse($"<body>{string.Concat(parts)}</body>", TraceId);

        // Assert
        Assert.Equal(300, preview.RenderedTemplates.Count);
        Assert.All(preview.RenderedTemplates, template => Assert.Equal(names, template.MoreSpecificNames));
        Assert.EndsWith("<!--/300-->", preview.BodyMarkup, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ATemplateThatDrewNothing_IsListed()
    {
        // Arrange
        var html = ThemeShapeMarkers.Wrap(TraceId, 1, new ThemeRenderedTemplate { Name = "Layout" }, "<p>x</p>", [new ThemeRenderedTemplate { Name = "Messages" }]);

        // Act
        var preview = ThemePagePreviewer.Parse($"<body>{html}</body>", TraceId);

        // Assert
        Assert.Equal(ThemeRenderedPlace.Nothing, preview.RenderedTemplates.Single(template => template.Name == "Messages").Place);
        Assert.Equal("<!--1--><p>x</p><!--/1-->", preview.BodyMarkup);
    }

    [Theory]
    [InlineData("<!<!---->--99999999999--><p>x</p>")]
    [InlineData("<!<!-- a -->--1--><p>x</p>")]
    [InlineData("<!<!---->--/1--><p>x</p>")]
    public void Parse_MarkupThatBecomesACommentWhenItIsCleaned_CannotPassForAMark(string forged)
    {
        // Act
        var preview = ThemePagePreviewer.Parse($"<body>{Mark("Layout", forged)}</body>", TraceId);

        // Assert
        Assert.StartsWith("<!--1-->&lt;!--", preview.BodyMarkup, StringComparison.Ordinal);
        Assert.EndsWith("<p>x</p><!--/1-->", preview.BodyMarkup, StringComparison.Ordinal);
        Assert.Equal(2, preview.BodyMarkup.Split("<!--").Length - 1);
    }

    [Fact]
    public void Parse_ATemplateInsideADrawing_IsWhereNothingCanMarkIt()
    {
        // Arrange
        var html = $"<body>{Mark("Layout", $"<svg>{Mark("IconPath", "<path/>")}</svg>{Mark("Icon", "<svg><path/></svg>")}")}</body>";

        // Act
        var preview = ThemePagePreviewer.Parse(html, TraceId);

        // Assert
        var icon = preview.RenderedTemplates.Single(template => template.Name == "Icon");

        Assert.Equal($"<!--1--><svg/><!--{icon.Id}--><svg/><!--/{icon.Id}--><!--/1-->", preview.BodyMarkup);
        Assert.Equal(ThemeRenderedPlace.Body, icon.Place);
        Assert.Equal(ThemeRenderedPlace.Value, preview.RenderedTemplates.Single(template => template.Name == "IconPath").Place);
    }

    private string Mark(string name, string content, params string[] moreSpecificNames)
        => ThemeShapeMarkers.Wrap(
            TraceId,
            ++_number,
            new ThemeRenderedTemplate { Name = name, Source = string.Create(CultureInfo.InvariantCulture, $"Areas/Theme/Views/{name}.liquid"), MoreSpecificNames = moreSpecificNames },
            content,
            []);
}
